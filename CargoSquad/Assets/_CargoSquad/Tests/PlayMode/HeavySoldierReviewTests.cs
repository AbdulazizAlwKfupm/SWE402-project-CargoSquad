#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Player;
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
    public sealed class HeavySoldierReviewTests
    {
        const string Folder = "Temp/HeavySoldierReview";

        [UnityTest]
        public IEnumerator ShotgunBashAndCargo()
        {
            var settings = InputSystem.settings;
            var oldFocus = settings.editorInputBehaviorInPlayMode;
            var oldBackground = settings.backgroundBehavior;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int oldRate = Time.captureFramerate;
            Keyboard keyboard = null;
            Mouse mouse = null;
            Mesh soleMesh = null;
            BoxCollider shotStop = null;
            Action input = null;
            NavyReviewFrameObserver observer = null;
            try
            {
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/HeavySoldier_Review.unity", new LoadSceneParameters());
                yield return null;
                var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                var visual = preview.Scout;
                var cam = preview.View;
                var actor = visual.transform;
                var body = actor.GetComponentInParent<Rigidbody>();
                var weapon = body.GetComponent<PlayerWeapon>();
                var crate = Object.FindFirstObjectByType<CargoItem>();
                var ability = body.GetComponent<CharacterAbility>();
                Assert.AreEqual("Heavy", visual.Definition.name);
                Assert.AreEqual("HeavyShotgun", weapon.Definition.name);
                Assert.IsTrue(cam.orthographic && Mathf.Abs(cam.transform.eulerAngles.x - 45) < .01f);
                var clips = visual.Animator.runtimeAnimatorController.animationClips.Distinct().ToArray();
                Assert.AreEqual(15, clips.Length);
                Assert.IsTrue(clips.All(c => AssetDatabase.GetAssetPath(c).EndsWith("/HeavySoldier_Review.fbx")));
                var transforms = actor.GetComponentsInChildren<Transform>();
                Transform Find(string n) => transforms.Single(t => t.name == n);
                var shotgun = Find("HeavyTacticalShotgun");
                var boreRear = Find("BoreRear");
                var feedbackLines = body.GetComponentInChildren<WeaponFeedback>().GetComponentsInChildren<LineRenderer>();
                var pack = Find("BackWeaponSocket");
                var wrist = Find("Hand.R");
                var support = Find("Hand.L");
                var trigger = Find("RightHandGrip");
                var pump = Find("LeftHandGrip");
                var boot = Find("Boot.R");
                var otherBoot = Find("Boot.L");
                Assert.IsTrue(visual.MuzzlePoint.IsChildOf(shotgun) && shotgun.IsChildOf(visual.WeaponPivot));
                soleMesh = new Mesh();
                var boots = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r=>r.name.StartsWith("Boot_")).ToArray();
                Assert.AreEqual(2, boots.Length);
                float groundMin = float.PositiveInfinity, highestLowerBoot = float.NegativeInfinity;
                var forwardReach = new float[2];
                var rearReach = new float[2];
                float highestWalkSole = float.NegativeInfinity, lowestWalkSole = float.PositiveInfinity;
                int walkSamples = 0;
                int frame = 0, shots = 0, shells = 0;
                bool carried = false, attached = true, flashed = false;
                int volleys = 0, pellets = 0, stopped = 0;
                float startError = 0, boreError = 0, coneExcess = 0, wallError = 0;
                float drift = 0, gap = 0, walk = 0, run = 0, excursion = 0, nearAim = 0, charge = 0;
                Vector3 foot = default, left = default, preShot = default, chargeStart = default;
                var states = new HashSet<string>();
                var phases = new List<ScoutReconVisual.LoadPhase>();
                weapon.ShotgunFired += gun => shots++;
                weapon.ReloadCuePlayed += cue => { if (cue == weapon.Definition.shellInsertClip) shells++; };
                bool record = File.Exists(Path.Combine(Folder, "record"));
                var captures = new Dictionary<int,string> {
                    {36,"Idle"},{98,"Walk"},{146,"Sprint"},{227,"Aim"},{239,"Shoot"},{343,"Reload"},{536,"Bash"},
                    {623,"Holster"},{704,"Pickup"},{760,"Carry idle"},{786,"Carry walk"},{830,"Drop"},
                    {900,"Retrieve"},{1017,"Hit"},{1124,"Death"} };
                input = () =>
                {
                    if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                    KeyboardState keys = default;
                    if (frame >= 66 && frame < 120) keys = new KeyboardState(Key.A, Key.S);
                    if (frame >= 124 && frame < 171) keys = new KeyboardState(Key.A, Key.S, Key.LeftShift);
                    if (frame >= 176 && frame < 306) keys = new KeyboardState(Key.S);
                    if (frame == 330) keys = new KeyboardState(Key.R);
                    if (frame == 530) keys = new KeyboardState(Key.Q);
                    if (frame == 568) keys = new KeyboardState(Key.T);
                    if (frame == 580 || frame == 814) keys = new KeyboardState(Key.E);
                    if (frame >= 769 && frame < 801) keys = new KeyboardState(Key.D);
                    if (frame == 1009) keys = new KeyboardState(Key.H);
                    if (frame == 1050) keys = new KeyboardState(Key.X);
                    var target = actor.position + Vector3.up*1.15f + (frame>=240 && frame<257 ? Vector3.zero : Vector3.right*3);
                    keyboard.MakeCurrent(); mouse.MakeCurrent();
                    InputState.Change(keyboard,keys);
                    bool leftDown = frame>=210 && frame<238 || frame>=292 && frame<300;
                    InputState.Change(mouse,new MouseState {position=cam.WorldToScreenPoint(target),
                        buttons=(ushort)((frame>=175 && frame<310 ? 2 : 0) + (leftDown ? 1 : 0))});
                };
                InputSystem.onAfterUpdate += input;
                observer = actor.gameObject.AddComponent<NavyReviewFrameObserver>();
                observer.Sample = () =>
                {
                    var anim = visual.Animator;
                    for (int layer=0;layer<anim.layerCount;layer++)
                    {
                        if (layer>0 && anim.GetLayerWeight(layer)<.5f) continue;
                        var state = anim.GetCurrentAnimatorStateInfo(layer);
                        foreach (var c in clips) if (state.IsName(c.name)) states.Add(c.name);
                    }
                    var phase = visual.Phase;
                    if (phases.Count==0 || phases.Last()!=phase) phases.Add(phase);
                    if (phase==ScoutReconVisual.LoadPhase.Carry)
                        carried |= crate.IsCarried && visual.CargoSocket.GetComponentsInChildren<Renderer>().Length>0;
                    if (phase==ScoutReconVisual.LoadPhase.Holster || phase==ScoutReconVisual.LoadPhase.Unholster)
                    {
                        attached &= visual.WeaponPivot.parent==wrist;
                        gap = Mathf.Max(gap,Vector3.Distance(wrist.position,trigger.position));
                    }
                    if (phase==ScoutReconVisual.LoadPhase.Carry || phase==ScoutReconVisual.LoadPhase.Pickup || phase==ScoutReconVisual.LoadPhase.Drop)
                        attached &= visual.WeaponPivot.parent==pack;
                    if (frame==15) {foot=boot.position; left=otherBoot.position;}
                    if (frame>15 && frame<65) drift=Mathf.Max(drift,Vector3.Distance(foot,boot.position),Vector3.Distance(left,otherBoot.position));
                    if (frame >= 20 && frame <= 164 && frame%3==0)
                    {
                        float lower = float.PositiveInfinity;
                        foreach (var renderer in boots)
                        {
                            renderer.BakeMesh(soleMesh);
                            foreach (var vertex in soleMesh.vertices)
                                lower = Mathf.Min(lower,renderer.transform.TransformPoint(vertex).y);
                        }
                        if (frame>=84 && frame<120)
                        {
                            // One full stride after the turn, measured in the facing frame.
                            walkSamples++;
                            highestWalkSole = Mathf.Max(highestWalkSole,lower);
                            lowestWalkSole = Mathf.Min(lowestWalkSole,lower);
                            for (int leg=0;leg<2;leg++)
                            {
                                float reach = actor.InverseTransformPoint((leg==0 ? boot : otherBoot).position).z;
                                forwardReach[leg] = Mathf.Max(forwardReach[leg],reach);
                                rearReach[leg] = Mathf.Max(rearReach[leg],-reach);
                            }
                        }
                        groundMin = Mathf.Min(groundMin,lower);
                        highestLowerBoot = Mathf.Max(highestLowerBoot,lower);
                    }
                    if (frame==98) walk=body.linearVelocity.magnitude;
                    if (frame==146) run=body.linearVelocity.magnitude;
                    if (frame==236) preShot=actor.InverseTransformPoint(visual.MuzzlePoint.position);
                    if (frame>=239 && frame<=249) excursion=Mathf.Max(excursion,Vector3.Distance(preShot,actor.InverseTransformPoint(visual.MuzzlePoint.position)));
                    if (frame>=225 && frame<=250)
                    {
                        gap=Mathf.Max(gap,Vector3.Distance(wrist.position,trigger.position),Vector3.Distance(support.position,pump.position));
                        nearAim=Mathf.Max(nearAim,Vector3.Angle(Vector3.ProjectOnPlane(visual.MuzzlePoint.forward,Vector3.up),Vector3.right));
                    }
                    if (frame==528) chargeStart=body.position;
                    if (frame==565) charge=Vector3.Distance(chargeStart,body.position);
                    if (frame==570)
                    {
                        crate.transform.position=actor.position+actor.forward*.86f+Vector3.up*.125f;
                        Physics.SyncTransforms();
                    }
                    if (frame==297)
                    {
                        shotStop = new GameObject("Review pellet backstop").AddComponent<BoxCollider>();
                        shotStop.transform.position = visual.MuzzlePoint.position + Vector3.right * 2.2f;
                        shotStop.size = new Vector3(.08f, 5f, 6f);
                        Physics.SyncTransforms();
                    }
                    if (shots > volleys)
                    {
                        volleys = shots;
                        var muzzle = visual.MuzzlePoint;
                        var axis = (muzzle.position - boreRear.position).normalized;
                        boreError = Mathf.Max(boreError, Vector3.Angle(axis, muzzle.forward));
                        foreach (var line in feedbackLines.Where(l => l.enabled && Mathf.Approximately(l.widthMultiplier, .025f)))
                        {
                            pellets++;
                            var start = line.GetPosition(0);
                            var end = line.GetPosition(1);
                            startError = Mathf.Max(startError, Vector3.Distance(muzzle.position, start));
                            coneExcess = Mathf.Max(coneExcess, Vector3.Angle(axis, end-start) - weapon.EffectiveConeAngle*.5f);
                            if (!shotStop) continue;
                            stopped++;
                            wallError = Mathf.Max(wallError, Vector3.Distance(end, shotStop.ClosestPoint(end)));
                        }
                        var flash = muzzle.GetComponentInChildren<TacticalShotgunFlash>();
                        flashed |= flash && Vector3.Distance(flash.transform.position, muzzle.position)<.001f &&
                            flash.GetComponentsInChildren<ParticleSystem>().Any(p=>p.particleCount>0);
                        if (record && volleys==1) Capture(cam,"Firing detail",1100,1100);
                        if (shotStop) Object.Destroy(shotStop.gameObject);
                    }
                    if (record && frame>=83 && frame<119 && (frame-83)%3==0)
                        Capture(cam,"stride"+((frame-83)/3).ToString("D2"),432,432);
                    if (record && captures.TryGetValue(frame,out var pose)) Capture(cam,pose,608,608);
                    if (record && frame==36)
                    {
                        var heading=actor.rotation;
                        actor.rotation=Quaternion.Euler(0,145,0);
                        Capture(cam,"Kit detail",1100,1100);
                        for(int i=0;i<8;i++) {actor.rotation=Quaternion.Euler(0,180-i*45,0); Capture(cam,"turn"+i,608,608);}
                        actor.rotation=heading;
                    }
                    if (record && frame==98)
                    {
                        float zoom=cam.orthographicSize; cam.orthographicSize=6; Capture(cam,"gameplay",1920,1080); cam.orthographicSize=zoom;
                    }
                    frame++;
                };
                while (frame < 1140) yield return null;
                observer.Sample = null;
                Debug.Log($"Heavy walk {walk:F2}, sprint {run:F2} m/s, idle drift {drift:F4} m, grip gap {gap:F4} m, aim error {nearAim:F2} deg, recoil {excursion:F3} m, shots {shots}, shells {shells}, bash {charge:F2} m. Lower boot range {groundMin:F3} to {highestLowerBoot:F3} m. States {string.Join(" ",states)}. Cargo {string.Join(" ",phases)}, attached {attached}, carried {carried}, flash {flashed}.");
                Debug.Log($"Heavy walk soles {lowestWalkSole:F3} to {highestWalkSole:F3} m, {walkSamples} samples. Ankle reach front R/L {forwardReach[0]:F3}/{forwardReach[1]:F3} m, rear {rearReach[0]:F3}/{rearReach[1]:F3} m.");
                Assert.That(walkSamples,Is.GreaterThanOrEqualTo(12));
                Assert.That(lowestWalkSole,Is.GreaterThan(-.012f));
                Assert.That(highestWalkSole,Is.LessThan(.025f));
                for (int leg=0;leg<2;leg++)
                {
                    Assert.Greater(forwardReach[leg],.30f);
                    Assert.Greater(rearReach[leg],.30f);
                }
                Assert.AreEqual(2,shots); Assert.AreEqual(2,shells); Assert.AreEqual(5,weapon.Magazine);
                Assert.That(walk,Is.EqualTo(2.8f).Within(.05f)); Assert.That(run,Is.EqualTo(4.8f).Within(.05f));
                Assert.That(charge,Is.EqualTo(ability.ChargeDistance).Within(.15f));
                Assert.Less(drift,.002f); Assert.Less(gap,.015f); Assert.Less(nearAim,6f); Assert.Greater(excursion,.006f);
                Debug.Log($"Heavy muzzle: {volleys} volleys, {pellets} pellets, max origin error {startError:F5} m, bore angle {boreError:F3} deg, excess spread {coneExcess:F3} deg, {stopped} backstop hits, max surface error {wallError:F5} m.");
                Assert.AreEqual(weapon.Definition.pelletCount*2, pellets);
                Assert.AreEqual(weapon.Definition.pelletCount, stopped);
                Assert.Less(startError,.001f); Assert.Less(wallError,.001f);
                Assert.Less(boreError,.1f); Assert.Less(coneExcess,.1f);
                Assert.IsTrue(flashed && attached && carried);
                Assert.AreEqual("Ready Holster Pickup Carry Drop Unholster Ready",string.Join(" ",phases));
                CollectionAssert.AreEquivalent(clips.Select(c=>c.name),states);
            }
            finally
            {
                if (soleMesh) Object.Destroy(soleMesh);
                if (shotStop) Object.Destroy(shotStop.gameObject);
                if (observer) {observer.Sample=null; Object.Destroy(observer);}
                if (input!=null) InputSystem.onAfterUpdate-=input;
                if (keyboard!=null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                if (mouse!=null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (oldKeyboard!=null && oldKeyboard.added) oldKeyboard.MakeCurrent();
                if (oldMouse!=null && oldMouse.added) oldMouse.MakeCurrent();
                settings.backgroundBehavior=oldBackground; settings.editorInputBehaviorInPlayMode=oldFocus;
                Time.captureFramerate=oldRate;
            }
        }

        static void Capture(Camera cam,string name,int width,int height)
        {
            var before=cam.targetTexture; var active=RenderTexture.active;
            var target=RenderTexture.GetTemporary(width,height,24);
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=target; cam.Render(); RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,height),0,0); image.Apply();
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture=before; RenderTexture.active=active; RenderTexture.ReleaseTemporary(target); Object.Destroy(image);
            }
        }
    }
}
#endif
