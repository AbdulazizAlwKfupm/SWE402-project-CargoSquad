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
    public sealed class FieldMedicReviewTests
    {
        [UnityTest]
        public IEnumerator StunDeviceAndCargoInReviewScene()
        {
            var settings=InputSystem.settings;
            var oldFocus=settings.editorInputBehaviorInPlayMode;
            var oldBackground=settings.backgroundBehavior;
            var oldKeyboard=Keyboard.current;
            var oldMouse=Mouse.current;
            int oldRate=Time.captureFramerate;
            Keyboard keyboard=null;
            Mouse mouse=null;
            Action input=null;
            NavyReviewFrameObserver observer=null;
            string folder=Environment.GetEnvironmentVariable("CARGO_MEDIC_REVIEW_CAPTURES");
            if(string.IsNullOrEmpty(folder) && File.Exists("Temp/FieldMedicReview/record"))
                folder="Temp/FieldMedicReview";
            try
            {
                Time.captureFramerate=60;
                settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/FieldMedic_Review.unity",new LoadSceneParameters());
                yield return null;
                var preview=Object.FindFirstObjectByType<ScoutReconPreview>();
                var visual=preview.Scout;
                var actor=visual.transform;
                var camera=preview.View;
                var transforms=actor.GetComponentsInChildren<Transform>();
                Transform Find(string n)=>transforms.Single(t=>t.name==n);
                Assert.AreEqual("Medic Soldier",visual.Definition.name);
                Assert.That(camera.orthographic && Mathf.Abs(camera.transform.eulerAngles.x-45)<.01f);
                var clips=visual.Animator.runtimeAnimatorController.animationClips.Distinct().ToArray();
                Assert.AreEqual(13,clips.Length);
                Assert.That(clips.All(c=>AssetDatabase.GetAssetPath(c).EndsWith("/FieldMedic_Review.fbx")));
                var device=Find("MedicStunDevice");
                Assert.IsTrue(visual.MuzzlePoint.IsChildOf(device) && device.IsChildOf(visual.WeaponPivot));
                var wrist=Find("Hand.R"); var support=Find("Hand.L");
                var grip=Find("RightHandGrip"); var foregrip=Find("LeftHandGrip");
                var pack=Find("BackWeaponSocket"); var mount=Find("MountOrigin");
                var beam=visual.MuzzlePoint.GetComponentInChildren<LineRenderer>();
                var foot=Find("Boot.R"); var leftFoot=Find("Boot.L");
                Vector3 start=default,idleFoot=default,idleLeft=default,beforeShot=default;
                float drift=0,walk=0,sprint=0,gap=0,aimError=0,excursion=0;
                bool latched=true,flash=false,carried=false;
                int frame=0;
                var phases=new List<ScoutReconVisual.LoadPhase>();
                var seen=new HashSet<string>();
                keyboard=InputSystem.AddDevice<Keyboard>();
                mouse=InputSystem.AddDevice<Mouse>();
                input=()=>{
                    if(InputState.currentUpdateType!=InputUpdateType.Dynamic)return;
                    KeyboardState keys=default;
                    if(frame>=80 && frame<170)keys=new KeyboardState(Key.S,Key.D);
                    if(frame>=175 && frame<228)keys=new KeyboardState(Key.S,Key.D,Key.LeftShift);
                    if(frame>=230 && frame<310)keys=new KeyboardState(Key.S);
                    if(frame==345 || frame==562)keys=new KeyboardState(Key.E);
                    if(frame>=504 && frame<548)keys=new KeyboardState(Key.D);
                    if(frame==740)keys=new KeyboardState(Key.H);
                    if(frame==810)keys=new KeyboardState(Key.X);
                    if(frame==905)keys=new KeyboardState(Key.R);
                    Vector3 target=actor.position+Vector3.up*1.15f+(frame>=284 && frame<=305?Vector3.zero:Vector3.right*3);
                    keyboard.MakeCurrent();mouse.MakeCurrent();
                    InputState.Change(keyboard,keys);
                    InputState.Change(mouse,new MouseState {position=camera.WorldToScreenPoint(target),
                        buttons=(ushort)(frame>=230 && frame<310 ? (frame==279?3:2):0)});
                };
                InputSystem.onAfterUpdate+=input;
                if(!string.IsNullOrEmpty(folder))Directory.CreateDirectory(folder);
                var poses=new Dictionary<int,string> {
                    {42,"Idle"},{143,"Walk"},{204,"Sprint"},{274,"Aim"},{281,"Stun shot"},{385,"Holster"},
                    {468,"Pickup"},{498,"Carry idle"},{528,"Carry walk"},{590,"Drop"},{656,"Retrieve"},
                    {752,"Hurt"},{892,"Death"}};
                observer=actor.gameObject.AddComponent<NavyReviewFrameObserver>();
                observer.Sample=()=>{
                    var state=visual.Animator.GetCurrentAnimatorStateInfo(0);
                    foreach(var clip in clips)
                        if(state.IsName(clip.name) || visual.Animator.GetLayerWeight(1)>.5f && visual.Animator.GetCurrentAnimatorStateInfo(1).IsName(clip.name))seen.Add(clip.name);
                    if(frame==20){idleFoot=foot.position;idleLeft=leftFoot.position;}
                    if(frame>=21 && frame<78)drift=Mathf.Max(drift,Vector3.Distance(foot.position,idleFoot),Vector3.Distance(leftFoot.position,idleLeft));
                    if(frame==96 || frame==186)start=actor.position;
                    if(frame==156)walk=Vector3.Distance(start,actor.position);
                    if(frame==216)sprint=2*Vector3.Distance(start,actor.position);
                    var phase=visual.Phase;
                    if(phases.Count==0 || phases.Last()!=phase)phases.Add(phase);
                    if(phase==ScoutReconVisual.LoadPhase.Holster || phase==ScoutReconVisual.LoadPhase.Unholster)
                    {
                        latched &= visual.WeaponPivot.parent==wrist;
                        gap=Mathf.Max(gap,Vector3.Distance(wrist.position,grip.position));
                    }
                    if(phase==ScoutReconVisual.LoadPhase.Carry || phase==ScoutReconVisual.LoadPhase.Pickup || phase==ScoutReconVisual.LoadPhase.Drop)
                        latched &= visual.WeaponPivot.parent==pack;
                    if(phase==ScoutReconVisual.LoadPhase.Carry)carried|=visual.CargoSocket.GetComponentsInChildren<Renderer>().Length>0;
                    if(frame>=268 && frame<299)
                    {
                        gap=Mathf.Max(gap,Vector3.Distance(grip.position,wrist.position),Vector3.Distance(foregrip.position,support.position));
                        aimError=Mathf.Max(aimError,Vector3.Angle(Vector3.ProjectOnPlane(visual.MuzzlePoint.forward,Vector3.up),Vector3.right));
                    }
                    if(frame==277)beforeShot=actor.InverseTransformPoint(visual.MuzzlePoint.position);
                    if(frame>=280 && frame<289)excursion=Mathf.Max(excursion,Vector3.Distance(beforeShot,actor.InverseTransformPoint(visual.MuzzlePoint.position)));
                    flash|=beam.enabled;
                    if(!string.IsNullOrEmpty(folder))
                    {
                        if(poses.TryGetValue(frame,out var pose))Capture(camera,folder,pose,560,560);
                        if(frame==42)
                        {
                            var heading=actor.rotation;
                            for(int i=0;i<8;i++){
                                actor.rotation=Quaternion.Euler(0,180-i*45,0);
                                Capture(camera,folder,$"turn_{i}",560,560);
                            }
                            actor.rotation=heading;
                        }
                        if(frame==143)
                        {
                            float zoom=camera.orthographicSize;
                            camera.orthographicSize=6;
                            Capture(camera,folder,"Gameplay",1920,1080);
                            camera.orthographicSize=zoom;
                        }
                    }
                    frame++;
                };
                while(frame<925)yield return null;
                observer.Sample=null;
                Debug.Log($"Field Medic walk {walk:F3}, sprint {sprint:F3} m/s, idle drift {drift:F5} m, largest grip gap {gap:F5} m, aim error {aimError:F2} deg, shot excursion {excursion:F3} m. {string.Join(" ",phases)}. Observed {seen.Count} clips.");
                Assert.That(drift,Is.LessThan(.001));Assert.That(walk,Is.EqualTo(4).Within(.03));Assert.That(sprint,Is.EqualTo(6.8f).Within(.03));
                Assert.That(gap,Is.LessThan(.012));Assert.That(aimError,Is.LessThan(6));Assert.That(excursion,Is.GreaterThan(.006));
                Assert.IsTrue(latched && carried && flash);
                Assert.AreEqual(mount,visual.WeaponPivot.parent);
                Assert.AreEqual("Ready Holster Pickup Carry Drop Unholster Ready",string.Join(" ",phases));
                CollectionAssert.AreEquivalent(clips.Select(c=>c.name),seen);
            }
            finally
            {
                if(observer){observer.Sample=null;Object.Destroy(observer);}
                if(input!=null)InputSystem.onAfterUpdate-=input;
                if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);
                if(mouse!=null && mouse.added)InputSystem.RemoveDevice(mouse);
                if(oldKeyboard!=null && oldKeyboard.added)oldKeyboard.MakeCurrent();
                if(oldMouse!=null && oldMouse.added)oldMouse.MakeCurrent();
                settings.backgroundBehavior=oldBackground;settings.editorInputBehaviorInPlayMode=oldFocus;
                Time.captureFramerate=oldRate;
            }
        }

        static void Capture(Camera camera,string folder,string name,int width,int height)
        {
            var previous=camera.targetTexture;var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(width,height,24);
            var tex=new Texture2D(width,height,TextureFormat.RGB24,false);
            try{
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,width,height),0,0);tex.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+".png"),tex.EncodeToPNG());
            }
            finally{
                camera.targetTexture=previous;RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(rt);Object.Destroy(tex);
            }
        }
    }
}
#endif
