#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoSquad.Visuals;
using CargoSquad.Cargo;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CargoSquad.Tests
{
    public sealed class ScoutReviewMotionTests
    {
        const string Folder = "Temp/ScoutWalkApproval";
        Keyboard keyboard;
        Mouse mouse;
        KeyboardState keys;
        MouseState pointer;

        void DriveInput()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            keyboard.MakeCurrent();
            mouse.MakeCurrent();
            InputState.Change(keyboard, keys);
            InputState.Change(mouse, pointer);
        }

        [UnityTest]
        public IEnumerator RestoredWalkAndHandToPackTransfer()
        {
            var input = InputSystem.settings;
            var oldFocus = input.editorInputBehaviorInPlayMode;
            var oldBackground = input.backgroundBehavior;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int oldRate = Time.captureFramerate;
            bool record = File.Exists(Folder+"/record");
            try
            {
                input.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                input.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Time.captureFramerate = 60;
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/Scout_Recon_Review.unity", new LoadSceneParameters());
                EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
                yield return null;
                var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                var scout = preview.Scout;
                var root = scout.transform;
                var rig = root.GetComponentsInChildren<Transform>().ToDictionary(t => t, t => t.name);
                Transform Bone(string n) => rig.First(pair => pair.Value==n).Key;
                var wrist = Bone("Hand.R");
                var grip = Bone("RightHandGrip");
                var pack = Bone("BackWeaponSocket");
                var boot = Bone("Boot.R");
                Assert.That(preview.View.orthographic, Is.True);
                Assert.That(Vector3.Angle(preview.View.transform.forward, Vector3.down), Is.EqualTo(45).Within(.1f));
                float idleAnkleHeight = boot.position.y - root.position.y;
                var states = new List<ScoutReconVisual.LoadPhase>();
                bool alwaysHand = true, alwaysPack = true, walked = false, ran = false, shot = false;
                float wristGap=0, stanceSlip=0, swingLift=0, front=-1, rear=1;
                float walkSpeed=0, runSpeed=0, yawError=0;
                Vector3 start=Vector3.zero, previousAnchor=Vector3.zero;
                bool previouslyPlanted=false;
                int contactSamples=0;
                keyboard=InputSystem.AddDevice<Keyboard>();
                mouse=InputSystem.AddDevice<Mouse>();
                InputSystem.onAfterUpdate+=DriveInput;
                var endFrame=new WaitForEndOfFrame();
                for(int frame=0;frame<552;frame++)
                {
                    keys = new KeyboardState();
                    if(frame>=12 && frame<98) keys=new KeyboardState(Key.S,Key.D);
                    else if(frame>=98 && frame<135) keys=new KeyboardState(Key.S);
                    else if(frame>=135 && frame<166) keys=new KeyboardState(Key.A,Key.S);
                    else if(frame>=166 && frame<206) keys=new KeyboardState(Key.S,Key.D,Key.LeftShift);
                    Vector3 aimPosition=root.position+Vector3.up*1.15f+Vector3.right*3;
                    pointer=new MouseState {position=preview.View.WorldToScreenPoint(aimPosition),
                        buttons=(ushort)(frame>=98 && frame<166 ? (frame==145 ? 3 : 2) : 0)};
                    if(frame==230)preview.Hold(true);
                    if(frame==393)preview.Hold(false);
                    yield return null;
                    yield return endFrame;
                    var state=scout.Animator.GetCurrentAnimatorStateInfo(0);
                    if(frame==32 || frame==179)start=root.position;
                    if(frame==92)walkSpeed=Vector3.Distance(root.position,start);
                    if(frame==197)runSpeed=Vector3.Distance(root.position,start)*60/18;
                    if(frame==129)yawError=Vector3.Angle(Vector3.ProjectOnPlane(scout.MuzzlePoint.forward,Vector3.up),Vector3.right);
                    walked |= state.IsName("Walk"); ran |= state.IsName("Run");
                    shot |= frame>=145 && frame<166 && (Vector3)typeof(ScoutReconVisual).GetField("appliedRecoilOffset", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(scout) != Vector3.zero;
                    if(frame>=36 && frame<95)
                    {
                        Vector3 ankle=root.InverseTransformPoint(boot.position);
                        front=Mathf.Max(front,ankle.z);rear=Mathf.Min(rear,ankle.z);
                        swingLift=Mathf.Max(swingLift, ankle.y-idleAnkleHeight);
                        float phase=Mathf.Repeat(state.normalizedTime,1);
                        bool planted=phase>.01f && phase<.31f;
                        if(planted && previouslyPlanted)
                        {
                            stanceSlip=Mathf.Max(stanceSlip,Vector3.Distance(boot.position,previousAnchor));
                            contactSamples++;
                        }
                        previouslyPlanted=planted;
                        previousAnchor=boot.position;
                    }
                    var phaseNow=scout.Phase;
                    if(states.Count==0 || states[states.Count-1]!=phaseNow) states.Add(phaseNow);
                    if(phaseNow==ScoutReconVisual.LoadPhase.Holster || phaseNow==ScoutReconVisual.LoadPhase.Unholster)
                    {
                        alwaysHand &= scout.WeaponPivot.parent==wrist;
                        wristGap=Mathf.Max(wristGap,Vector3.Distance(wrist.position,grip.position));
                    }
                    if(phaseNow==ScoutReconVisual.LoadPhase.Pickup || phaseNow==ScoutReconVisual.LoadPhase.Carry || phaseNow==ScoutReconVisual.LoadPhase.Drop)
                        alwaysPack &= scout.WeaponPivot.parent==pack;
                    if(record && frame>=12 && frame%3==0) Capture(preview.View,frame);
                }
                string sequence=string.Join(" ",states);
                Debug.Log($"Scout walk {walkSpeed:F3}, sprint {runSpeed:F3} m/s; ankle z [{rear:F3}, {front:F3}] m; swing lift {swingLift:F3} m; stance slip {stanceSlip:F4} m/frame; wrist gap {wristGap:F5} m; strafe yaw error {yawError:F2} deg. {sequence}");
                Assert.That(walkSpeed,Is.EqualTo(4).Within(.03f));
                Assert.That(runSpeed,Is.EqualTo(8).Within(.03f));
                Assert.That(walked && ran && shot,Is.True);
                Assert.That(yawError,Is.LessThan(6));
                Assert.That(front,Is.GreaterThan(.2f)); Assert.That(rear,Is.LessThan(-.2f));
                Assert.That(swingLift,Is.GreaterThan(.05f)); Assert.That(contactSamples,Is.GreaterThan(5));
                Assert.That(stanceSlip,Is.LessThan(.01f)); Assert.That(wristGap,Is.LessThan(.005f));
                Assert.That(alwaysHand && alwaysPack,Is.True);
                Assert.That(sequence,Is.EqualTo("Ready Holster Pickup Carry Drop Unholster Ready"));
            }
            finally
            {
                InputSystem.onAfterUpdate-=DriveInput;
                if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);
                if(mouse!=null && mouse.added)InputSystem.RemoveDevice(mouse);
                if(oldKeyboard!=null && oldKeyboard.added)oldKeyboard.MakeCurrent();
                if(oldMouse!=null && oldMouse.added)oldMouse.MakeCurrent();
                input.editorInputBehaviorInPlayMode=oldFocus;
                input.backgroundBehavior=oldBackground;
                Time.captureFramerate=oldRate;
            }
        }

        [UnityTest]
        public IEnumerator ScannerLocatesIdentifiesAndCleansUp()
        {
            var settings = InputSystem.settings;
            var focus = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int rate = Time.captureFramerate;
            bool record = File.Exists("Temp/ScoutScanner/record");
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                keys = default;
                InputSystem.onAfterUpdate += DriveInput;
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/Scout_Recon_Review.unity", new LoadSceneParameters());
                yield return null;
                var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                preview.View.orthographicSize = 6;
                if (record) preview.View.aspect = 1;
                var scanner = preview.GetComponent<ScoutCargoScanner>();
                var items = Object.FindObjectsByType<CargoItem>(FindObjectsSortMode.None).OrderBy(item=>item.ResourceCategory).ToArray();
                CollectionAssert.AreEqual(new[] {CargoResourceCategory.Heal,CargoResourceCategory.Ammo,CargoResourceCategory.Armor}, items.Select(i=>i.ResourceCategory));
                var root = preview.Scout.transform;
                var wall = new GameObject("Scan occluder").AddComponent<BoxCollider>();
                wall.transform.position = items[1].transform.position * .5f + Vector3.up;
                wall.size = new Vector3(.3f, 2.5f, 3f);
                keys = new KeyboardState(Key.Q);
                yield return new WaitForSeconds(.08f);
                Assert.IsTrue(scanner.Active);
                Assert.AreSame(items[1], scanner.DirectionTarget);
                Vector3 flat = items[1].transform.position - root.position;
                flat.y = 0;
                Vector2 expected = new Vector2(Vector3.Dot(flat,preview.View.transform.right),
                    Vector3.Dot(flat,preview.View.transform.up)).normalized;
                Assert.That(Vector2.Angle(expected,scanner.HudDirection),Is.LessThan(.1f));
                Assert.AreEqual("HEAL", scanner.VisibleIcon(0).name);
                Assert.IsNull(scanner.VisibleIcon(1));
                Assert.IsNull(scanner.VisibleIcon(2));
                float start = Time.time - .08f;
                if (record)
                {
                    preview.View.orthographicSize = 6;
                    yield return null;
                    Capture(preview.View, 0, "Temp/ScoutScanner/Scout_scan.png", 1000);
                }
                keys = default;
                for (int i = 0; i < items.Length; i++)
                {
                    root.position = new Vector3(items[i].transform.position.x, 0, items[i].transform.position.z) + Vector3.forward;
                    yield return new WaitForSeconds(.05f);
                    Assert.AreEqual(items[i].ResourceCategory.ToString().ToUpperInvariant(),scanner.VisibleIcon(i).name);
                    if (i>0) Assert.IsNull(scanner.VisibleIcon(i-1));
                }
                if (record)
                {
                    preview.View.orthographicSize = 1.5f;
                    yield return null;
                    Capture(preview.View, 0, "Temp/ScoutScanner/Scout_identification.png", 880);
                }
                keys = new KeyboardState(Key.Q);
                yield return new WaitForSeconds(.08f);
                keys = default;
                while (scanner.Active && Time.time - start < 5.15f) yield return null;
                yield return null;
                Assert.That(Time.time-start,Is.EqualTo(5f).Within(.16f));
                Assert.IsFalse(scanner.Active);
                Assert.IsNull(scanner.DirectionTarget);
                for (int i = 0; i < items.Length; i++) Assert.IsNull(scanner.VisibleIcon(i));
                keys = new KeyboardState(Key.Q);
                yield return new WaitForSeconds(.08f);
                Assert.IsFalse(scanner.Active);
                keys = new KeyboardState(Key.C);
                yield return new WaitForSeconds(3.4f);
                Assert.AreEqual(ScoutReconVisual.LoadPhase.Carry, preview.Scout.Phase);
                Assert.IsNull(scanner.VisibleIcon(2));
                keys = default;
                yield return null;
                keys = new KeyboardState(Key.C);
                yield return new WaitForSeconds(3.4f);
                Assert.AreEqual(ScoutReconVisual.LoadPhase.Ready, preview.Scout.Phase);
                yield return new WaitForSeconds(4f);
                keys = new KeyboardState(Key.Q);
                yield return new WaitForSeconds(.08f);
                Assert.IsTrue(scanner.Active);
                keys = new KeyboardState(Key.X);
                yield return new WaitForSeconds(.08f);
                Assert.IsFalse(scanner.Active);
                Assert.IsNull(scanner.DirectionTarget);
                Assert.IsNull(scanner.VisibleIcon(2));
                keys = new KeyboardState(Key.R);
                yield return new WaitForSeconds(.08f);
                Assert.IsFalse(scanner.Active);
                Assert.IsNull(scanner.VisibleIcon(0));
            }
            finally
            {
                InputSystem.onAfterUpdate -= DriveInput;
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
                if (oldMouse != null && oldMouse.added) oldMouse.MakeCurrent();
                settings.editorInputBehaviorInPlayMode = focus;
                settings.backgroundBehavior = background;
                Time.captureFramerate = rate;
            }
        }

        [UnityTest]
        public IEnumerator SuppressedBurstMuzzleConeAndReload()
        {
            const string assets = "Assets/_CargoSquad/";
            var production = AssetDatabase.LoadAssetAtPath<CargoSquad.Player.CharacterDefinition>(
                assets + "Characters/Survivors/Scout/ScriptableObjects/Scout.asset");
            var review = AssetDatabase.LoadAssetAtPath<CargoSquad.Player.CharacterDefinition>(
                assets + "Characters/Survivors/Scout/ScriptableObjects/ScoutReview.asset");
            Assert.That(production.WalkSpeed, Is.EqualTo(4.5f));
            Assert.That(review.WalkSpeed, Is.EqualTo(4f));
            Assert.That(review.RunSpeed, Is.EqualTo(8f));
            foreach (string name in new[] {"Scout_Recon", "NavySoldier", "FieldMedic", "HeavySoldier"})
            {
                string path = $"{assets}Characters/Survivors/{(name == "Scout_Recon" ? "Scout" : name == "FieldMedic" ? "Medic" : name == "HeavySoldier" ? "Heavy" : "NavySoldier")}/Prefabs/{name}_Review.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                var visual = prefab.GetComponentInChildren<ScoutReconVisual>(true);
                Assert.IsTrue(visual && visual.Definition && visual.Animator && visual.Animator.runtimeAnimatorController &&
                    visual.MuzzlePoint && visual.WeaponPivot && visual.CargoSocket, path);
                Assert.IsTrue(visual.Animator.runtimeAnimatorController.animationClips.All(clip => clip), path);
                foreach (var component in prefab.GetComponentsInChildren<Component>(true))
                    Assert.IsNotNull(component, path);
                if (name == "Scout_Recon") Assert.AreSame(review, visual.Definition);
            }
            var settings = InputSystem.settings;
            var oldFocus = settings.editorInputBehaviorInPlayMode;
            var oldBackground = settings.backgroundBehavior;
            var oldKeyboard = Keyboard.current;
            var oldMouse = Mouse.current;
            int oldRate = Time.captureFramerate;
            NavyReviewFrameObserver observer = null;
            try
            {
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                Time.captureFramerate = 60;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                keys = default;
                pointer = default;
                InputSystem.onAfterUpdate += DriveInput;
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Preview/Survivors/Scout_Recon_Review.unity", new LoadSceneParameters());
                yield return null;
                var preview = Object.FindFirstObjectByType<ScoutReconPreview>();
                var gun = preview.GetComponent<ScoutReviewBurstWeapon>();
                Assert.AreSame(review, preview.Scout.Definition);
                var root = preview.Scout.transform;
                var camera = preview.View;
                camera.aspect = 1;
                camera.orthographicSize = 4.5f;
                int initialMagazine = gun.Magazine;
                int initialReserve = gun.Reserve;
                var target = new GameObject("Burst test backstop").AddComponent<BoxCollider>();
                target.transform.position = Vector3.right * 4 + Vector3.up;
                target.size = new Vector3(.15f, 6, 12);
                var health = target.gameObject.AddComponent<CargoSquad.Combat.Health>();
                health.ResetMaximum(500);
                int hits = 0;
                health.Damaged += (_, _) => hits++;
                Physics.SyncTransforms();
                float originError = 0, spread = 0, centerError = 0, span = 0;
                float coneOriginError = 0, coneHeadingError = 0;
                var aimedStates = new HashSet<string>();
                var times = new List<float>();
                var muzzlePositions = new List<Vector3>();
                observer = root.gameObject.AddComponent<NavyReviewFrameObserver>();
                observer.Sample = () =>
                {
                    if (gun.Cone.Visible)
                    {
                        coneOriginError = Mathf.Max(coneOriginError,
                            Vector3.Distance(gun.Cone.transform.position, preview.Scout.MuzzlePoint.position));
                        coneHeadingError = Mathf.Max(coneHeadingError, Vector3.Angle(gun.Cone.transform.forward, Vector3.right));
                        var state = preview.Scout.Animator.GetCurrentAnimatorStateInfo(0);
                        foreach (string name in new[] {"Idle", "Walk", "Run"})
                            if (state.IsName(name)) aimedStates.Add(name);
                    }
                    if (times.Count == gun.Shots) return;
                    times.Add(Time.time);
                    originError = Mathf.Max(originError, Vector3.Distance(gun.LastOrigin, preview.Scout.MuzzlePoint.position));
                    spread = Mathf.Max(spread,Vector3.Angle(gun.LastDirection,gun.Cone.transform.forward));
                    centerError = Mathf.Max(centerError,Vector3.Angle(gun.Cone.transform.forward,Vector3.right));
                    var vertices = gun.Cone.GetComponent<MeshFilter>().sharedMesh.vertices;
                    span = Vector3.Angle(vertices[1],vertices[vertices.Length-1]);
                    muzzlePositions.Add(root.InverseTransformPoint(gun.LastOrigin));
                    if (times.Count == 2 && File.Exists("Temp/ScoutBurst/record"))
                        Capture(camera,0,"Temp/ScoutBurst/Scout_burst_gameplay.png",1000);
                };
                for (int frame = 0; frame < 135; frame++)
                {
                    keys = frame == 0 ? new KeyboardState(Key.Q) : frame < 25 ? default :
                        frame < 80 ? new KeyboardState(Key.S) : new KeyboardState(Key.S, Key.LeftShift);
                    pointer = new MouseState
                    {
                        position = camera.WorldToScreenPoint(root.position + Vector3.up * 1.15f + Vector3.right * 5),
                        buttons = (ushort)(frame >= 40 && frame < 43 ? 3 : 2)
                    };
                    yield return null;
                }
                Assert.IsTrue(preview.GetComponent<ScoutCargoScanner>().Active);
                Assert.AreEqual(3,gun.Shots);
                Assert.AreEqual(3,hits);
                Assert.AreEqual(initialMagazine-3,gun.Magazine);
                Assert.That(times[1]-times[0],Is.EqualTo(.1f).Within(.024f));
                Assert.That(times[2]-times[1],Is.EqualTo(.1f).Within(.024f));
                Assert.That(span,Is.EqualTo(20).Within(.05f));
                Assert.That(coneOriginError, Is.LessThan(.001f));
                Assert.That(coneHeadingError, Is.LessThan(2f));
                CollectionAssert.AreEquivalent(new[] {"Idle", "Walk", "Run"}, aimedStates);
                var coneVertices = gun.Cone.GetComponent<MeshFilter>().sharedMesh.vertices;
                Assert.That(coneVertices[1].magnitude, Is.EqualTo(8f).Within(.001f));
                Assert.Less(centerError,1.1f);
                Assert.LessOrEqual(spread,10.01f);
                Assert.Less(originError,.001f);
                Assert.Greater(root.position.magnitude,2.5f);
                Assert.Greater(Vector3.Distance(muzzlePositions[0],muzzlePositions[2]),.004f);
                keys = new KeyboardState(Key.F);
                yield return new WaitForSeconds(1.55f);
                Assert.AreEqual(initialMagazine,gun.Magazine);
                Assert.AreEqual(initialReserve-3,gun.Reserve);
                Debug.Log($"Scout burst: {hits} separate hits, {span:F2}° cone, {centerError:F2}° aim error, {originError:F5} m muzzle error, magazine reloaded to {gun.Magazine}.");
            }
            finally
            {
                if (observer) { observer.Sample = null; Object.Destroy(observer); }
                InputSystem.onAfterUpdate -= DriveInput;
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
                if (oldMouse != null && oldMouse.added) oldMouse.MakeCurrent();
                settings.editorInputBehaviorInPlayMode = oldFocus;
                settings.backgroundBehavior = oldBackground;
                Time.captureFramerate = oldRate;
            }
        }

        static void Capture(Camera camera,int frame,string file=null,int size=400)
        {
            var oldTarget=camera.targetTexture;
            var oldActive=RenderTexture.active;
            var target=RenderTexture.GetTemporary(size,size,24);
            var image=new Texture2D(size,size,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,size,size),0,0);
                image.Apply();
                File.WriteAllBytes(file ?? $"{Folder}/frame_{frame:D3}.png",image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=oldTarget;
                RenderTexture.active=oldActive;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
