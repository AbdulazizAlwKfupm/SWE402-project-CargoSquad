#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    // Sample after the animator and the shared visual driver's hand/foot corrections.
    [DefaultExecutionOrder(500)]
    public sealed class NavyReviewFrameObserver : MonoBehaviour
    {
        public Action Sample;
        void LateUpdate() => Sample?.Invoke();
    }

    public sealed class NavySoldierReviewTests
    {
        [UnityTest]
        public IEnumerator NavyReviewMovementRifleAndCargo()
        {
            var settings = InputSystem.settings;
            var oldBackground = settings.backgroundBehavior;
            var oldFocus = settings.editorInputBehaviorInPlayMode;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int oldRate = Time.captureFramerate;
            Keyboard keyboard = null;
            Mouse mouse = null;
            NavyReviewFrameObserver observer = null;
            Action input = null;
            // Only the art review invocation requests on-disk captures.
            string folder = Environment.GetEnvironmentVariable("CARGO_NAVY_REVIEW_CAPTURES");
            if (string.IsNullOrEmpty(folder) && File.Exists("Temp/NavyMeshFit/record"))
                folder = "Temp/NavyMeshFit";
            Mesh bakedLegs = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                Time.captureFramerate = 60;
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/NavySoldier_Review.unity", new LoadSceneParameters());
                yield return null;
                var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                var visual = preview.Scout;
                var rifle = preview.GetComponent<NavySoldierReviewInput>();
                var actor = visual.transform;
                var camera = preview.View;
                Assert.AreEqual("Navy Soldier",visual.Definition.name);
                Assert.IsTrue(camera.orthographic);
                Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.EqualTo(45).Within(.1));
                var clips = visual.Animator.runtimeAnimatorController.animationClips.Distinct().ToArray();
                Assert.AreEqual(13,clips.Length);
                Assert.IsTrue(clips.All(c => AssetDatabase.GetAssetPath(c).EndsWith("/NavySoldier_Review.fbx")));
                Assert.IsTrue(visual.GetComponent<SurvivorVisual>().Weapon.IsChildOf(visual.WeaponPivot));

                var bones = actor.GetComponentsInChildren<Transform>();
                Transform Bone(string name) => bones.Single(t => t.name == name);
                var rightFoot = Bone("Boot.R");
                var leftFoot = Bone("Boot.L");
                var rightHand = Bone("Hand.R");
                var leftHand = Bone("Hand.L");
                var rightGrip = Bone("RightHandGrip");
                var leftGrip = Bone("LeftHandGrip");
                var stow = Bone("BackWeaponSocket");
                var mount = Bone("MountOrigin");
                var boreRear = Bone("BoreRear");
                var legs = Bone("Trousers and deck boots").GetComponent<SkinnedMeshRenderer>();
                bakedLegs = new Mesh();
                var soleVertices = new List<Vector3>();
                float lowestSole = float.PositiveInfinity, idleSole = 0;
                int frame=0, seenShots=0, burst=0, heldMagazine=0, abilityShots=0;
                float activated=0, elapsed=0, originError=0, directionError=0;
                bool stopped=true, ammoHeld=true, resumed=false, reloaded=false;
                float idleDrift=0, walkSpeed=0, runSpeed=0, transferGap=0, aimGap=0, yawError=0;
                float closeYaw=0, recoilTravel=0, muzzleError=0, maxZ=-1, minZ=1;
                Vector3 start=Vector3.zero, idleR=Vector3.zero, idleL=Vector3.zero, beforeShot=Vector3.zero;
                bool attached=true, keptAim=false, hit=false, death=false, recovered=false, cancelled=false;
                var sequence = new List<ScoutReconVisual.LoadPhase>();
                var animations = new HashSet<string>();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                input = () =>
                {
                    if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                    KeyboardState keys = default;
                    if (frame>=100 && frame<178) keys = new KeyboardState(Key.D,Key.S);
                    if (frame>=180 && frame<220) keys = new KeyboardState(Key.D,Key.S,Key.LeftShift);
                    if (frame>=220 && frame<298) keys = new KeyboardState(Key.S);
                    if (frame>=480 && frame<510) keys = new KeyboardState(Key.D);
                    if (frame==326 || frame==525 || frame==690 || frame==707 || frame==910) keys = new KeyboardState(Key.E);
                    if (frame==884) keys = new KeyboardState(Key.H);
                    if (frame==930) keys = new KeyboardState(Key.X);
                    if (frame==980) keys = new KeyboardState(Key.Backspace);
                    if (frame==1010 || frame==1030) keys = new KeyboardState(Key.Q);
                    if (frame==1330) keys = new KeyboardState(Key.R);
                    bool close = frame>=265 && frame<298;
                    Vector3 target = actor.position+Vector3.up*1.15f+(close ? Vector3.zero : Vector3.right*3);
                    var pointer = new MouseState {position=camera.WorldToScreenPoint(target),
                        buttons=(ushort)(frame>=220 && frame<298 ? (frame>=224 && frame<246 || frame==274 || frame==275 ? 3 : 2) : frame>=1011 && frame<1328 ? 3 : 0)};
                    keyboard.MakeCurrent();
                    mouse.MakeCurrent();
                    InputState.Change(keyboard,keys);
                    InputState.Change(mouse,pointer);
                };
                InputSystem.onAfterUpdate += input;
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                observer = actor.gameObject.AddComponent<NavyReviewFrameObserver>();
                observer.Sample = () =>
                {
                    if (frame==1009) heldMagazine=rifle.Magazine;
                    if (frame==1010 && rifle.Unlimited) activated=Time.time;
                    if (frame>1010 && rifle.Unlimited) ammoHeld &= rifle.Magazine==heldMagazine;
                    if (activated>0 && !rifle.Unlimited && elapsed==0) elapsed=Time.time-activated;
                    if (frame==1327) resumed=rifle.Magazine<heldMagazine;
                    if (frame==1450) reloaded=rifle.Magazine==24 && rifle.Reserve<96;
                    if (rifle.Shots>seenShots)
                    {
                        seenShots=rifle.Shots;
                        if (frame>=224 && frame<246) burst++;
                        if (frame>=246 && frame<274) stopped=false;
                        if (rifle.Unlimited) abilityShots++;
                        originError=Mathf.Max(originError,Vector3.Distance(rifle.LastShotOrigin,visual.MuzzlePoint.position));
                        directionError=Mathf.Max(directionError,Vector3.Angle(rifle.LastShotDirection,rifle.AimLine.GetPosition(1)-rifle.AimLine.GetPosition(0)));
                        if (seenShots==1 && File.Exists("Temp/NavyRifleReview/record"))
                            Capture(camera,"Temp/NavyRifleReview/Navy_rifle_gameplay.png",1280,900);
                    }
                    var state = visual.Animator.GetCurrentAnimatorStateInfo(0);
                    foreach (var c in clips)
                        if (state.IsName(c.name) || visual.Animator.GetLayerWeight(1)>.5f && visual.Animator.GetCurrentAnimatorStateInfo(1).IsName(c.name))
                            animations.Add(c.name);
                    if (frame==22) { idleR=rightFoot.position; idleL=leftFoot.position; }
                    if (frame>=23 && frame<90) idleDrift=Mathf.Max(idleDrift,Vector3.Distance(rightFoot.position,idleR),Vector3.Distance(leftFoot.position,idleL));
                    if (frame==112 || frame==189) start=actor.position;
                    if (frame==172) walkSpeed=Vector3.Distance(start,actor.position);
                    if (frame==213) runSpeed=Vector3.Distance(start,actor.position)*60/24;
                    if (frame>=116 && frame<174)
                    {
                        float z=actor.InverseTransformPoint(rightFoot.position).z;
                        maxZ=Mathf.Max(maxZ,z);
                        minZ=Mathf.Min(minZ,z);
                    }
                    if (frame==50 || frame>=118 && frame<216)
                    {
                        legs.BakeMesh(bakedLegs);
                        bakedLegs.GetVertices(soleVertices);
                        float low=float.PositiveInfinity;
                        foreach(var v in soleVertices)
                            low=Mathf.Min(low,legs.transform.TransformPoint(v).y-actor.position.y);
                        if (frame==50) idleSole=low;
                        lowestSole=Mathf.Min(lowestSole,low);
                    }
                    Vector3 heading=Vector3.ProjectOnPlane(visual.MuzzlePoint.forward,Vector3.up);
                    if (frame==260) yawError=Vector3.Angle(heading,Vector3.right);
                    if (frame==271)
                    {
                        closeYaw=Vector3.Angle(heading,Vector3.right);
                        keptAim=preview.CursorDirection(camera.WorldToScreenPoint(actor.position+Vector3.up)).sqrMagnitude==0;
                        beforeShot=actor.InverseTransformPoint(visual.MuzzlePoint.position);
                    }
                    if (frame>=276 && frame<=286)
                        recoilTravel=Mathf.Max(recoilTravel,Vector3.Distance(beforeShot,actor.InverseTransformPoint(visual.MuzzlePoint.position)));
                    if (frame>=258 && frame<295)
                        aimGap=Mathf.Max(aimGap,Vector3.Distance(rightGrip.position,rightHand.position),Vector3.Distance(leftGrip.position,leftHand.position));
                    muzzleError=Mathf.Max(muzzleError,Vector3.Angle(visual.MuzzlePoint.forward,visual.MuzzlePoint.position-boreRear.position));
                    var phase=visual.Phase;
                    if (frame<685 && (sequence.Count==0 || sequence.Last()!=phase)) sequence.Add(phase);
                    if (frame<685 && (phase==ScoutReconVisual.LoadPhase.Holster || phase==ScoutReconVisual.LoadPhase.Unholster))
                    {
                        attached &= visual.WeaponPivot.parent==rightHand;
                        transferGap=Mathf.Max(transferGap,Vector3.Distance(rightGrip.position,rightHand.position));
                    }
                    if (frame<685 && (phase==ScoutReconVisual.LoadPhase.Carry || phase==ScoutReconVisual.LoadPhase.Pickup || phase==ScoutReconVisual.LoadPhase.Drop))
                        attached &= visual.WeaponPivot.parent==stow;
                    if (frame==875) cancelled=phase==ScoutReconVisual.LoadPhase.Ready && visual.WeaponPivot.parent==mount;
                    if (frame==898) hit=state.IsName("Hit");
                    if (frame==970) death=state.IsName("Death") && visual.WeaponPivot.parent==Bone("Chest");
                    if (frame==1000) recovered=state.IsName("Idle") && visual.WeaponPivot.parent==mount;
                    if (!string.IsNullOrEmpty(folder))
                    {
                        if (frame==56 || frame==126 || frame==201 || frame==262 || frame==478)
                            Capture(camera,Path.Combine(folder,$"fit_{frame}.png"),640,640);
                        if (frame==52)
                        {
                            Quaternion original=actor.rotation;
                            for (int i=0;i<8;i++)
                            {
                                actor.rotation=Quaternion.Euler(0,180-i*45,0);
                                Capture(camera,Path.Combine(folder,$"view_{i}.png"),460,460);
                            }
                            actor.rotation=original;
                        }
                        if (frame==140)
                        {
                            float zoom=camera.orthographicSize;
                            camera.orthographicSize=6;
                            Capture(camera,Path.Combine(folder,"game.png"),1280,720);
                            camera.orthographicSize=zoom;
                        }
                        if (frame>=318 && frame<=675 && frame%3==0)
                            Capture(camera,Path.Combine(folder,$"motion_{frame}_{phase}.png"),400,400);
                    }
                    frame++;
                };
                while (frame<=1450) yield return null;
                observer.Sample=null;
                string phases=string.Join(" ",sequence);
                Debug.Log($"Navy walk {walkSpeed:F3}, sprint {runSpeed:F3} m/s. Ankle z [{minZ:F3},{maxZ:F3}] m. Idle drift {idleDrift:F5} m. Grip gap aimed {aimGap:F5}, transfer {transferGap:F5} m. Far/near yaw {yawError:F2}/{closeYaw:F2} deg. Recoil excursion {recoilTravel:F3} m. Muzzle error {muzzleError:F3} deg. Cancellation {cancelled}, hit {hit}, death {death}, reset {recovered}. {phases}. Clips {string.Join(", ",animations)}");
                Debug.Log($"Navy sole relative to floor: idle {idleSole:F4} m, lowest across idle/walk/sprint {lowestSole:F4} m.");
                Assert.That(Mathf.Abs(idleSole),Is.LessThan(.006));
                Assert.That(lowestSole,Is.GreaterThan(-.006));
                Assert.That(walkSpeed,Is.EqualTo(4).Within(.03));
                Assert.That(runSpeed,Is.EqualTo(7).Within(.03));
                Assert.That(idleDrift,Is.LessThan(.001));
                Assert.That(minZ,Is.LessThan(-.2)); Assert.That(maxZ,Is.GreaterThan(.2));
                Assert.IsTrue(keptAim); Assert.That(Mathf.Max(yawError,closeYaw),Is.LessThan(5));
                Assert.That(recoilTravel,Is.GreaterThan(.006)); Assert.That(muzzleError,Is.LessThan(.2));
                Assert.That(aimGap,Is.LessThan(.012)); Assert.That(transferGap,Is.LessThan(.005));
                Assert.IsTrue(attached && cancelled && hit && death && recovered);
                Assert.AreEqual("Ready Holster Pickup Carry Drop Unholster Ready",phases);
                Debug.Log($"Navy rifle burst {burst}, released {stopped}, muzzle error {originError:F5} m, sight error {directionError:F3} deg. Ability {elapsed:F3}s, free shots {abilityShots}, magazine held {ammoHeld}, resumed {resumed}, reloaded {reloaded}.");
                Assert.GreaterOrEqual(burst, 3);
                Assert.IsTrue(stopped && ammoHeld && resumed && reloaded);
                Assert.That(elapsed, Is.EqualTo(5).Within(.035));
                Assert.GreaterOrEqual(abilityShots, 30);
                Assert.Less(originError,.001f);
                Assert.Less(directionError,.1f);
                CollectionAssert.AreEquivalent(clips.Select(c=>c.name),animations);
            }
            finally
            {
                if (bakedLegs) Object.Destroy(bakedLegs);
                if (observer) { observer.Sample=null; Object.Destroy(observer); }
                if (input!=null) InputSystem.onAfterUpdate-=input;
                if (keyboard!=null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                if (mouse!=null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (oldKeyboard!=null && oldKeyboard.added) oldKeyboard.MakeCurrent();
                if (oldMouse!=null && oldMouse.added) oldMouse.MakeCurrent();
                settings.backgroundBehavior=oldBackground;
                settings.editorInputBehaviorInPlayMode=oldFocus;
                Time.captureFramerate=oldRate;
            }
        }

        static void Capture(Camera camera,string path,int width,int height)
        {
            var original=camera.targetTexture;
            var active=RenderTexture.active;
            var target=RenderTexture.GetTemporary(width,height,24);
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply();
                File.WriteAllBytes(path,image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=original;
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif

