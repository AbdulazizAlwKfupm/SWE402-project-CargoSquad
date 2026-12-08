#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Phase = CargoSquad.Visuals.ScoutReconVisual.LoadPhase;

namespace CargoSquad.Tests
{
    public sealed class ProductionRecoilSmokeTests
    {
        [UnityTest]
        public IEnumerator ConfirmedShotsDriveFourSurvivorsWithoutRapidClipRestarts()
        {
            string oldSave = BunkerRepository.FilePathOverride;
            int oldRate = Time.captureFramerate;
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Recoil-" + Guid.NewGuid() + ".json");
                foreach (SurvivorKind kind in Enum.GetValues(typeof(SurvivorKind)))
                {
                    DeploymentSeeds.ResetSession();
                    DeploymentSeeds.ReplayNextForDebug(101);
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    yield return null;
                    var selection = Object.FindFirstObjectByType<CharacterSelection>();
                    selection.SelectCharacter((int)kind);
                    selection.StartSelectedCharacter();
                    yield return null;
                    yield return null;
                    Assert.IsTrue(selection.HasStarted);
                    Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                    var rig = selection.ActiveVisual.GetComponent<ScoutReconVisual>();
                    var player = rig.GetComponentInParent<PlayerController>();
                    var body = player.GetComponent<Rigidbody>();
                    var gun = player.GetComponent<PlayerWeapon>();
                    body.position = new Vector3(0f, 1f, -7f);
                    body.transform.position = body.position;
                    Physics.SyncTransforms();
                    yield return new WaitForSeconds(.45f);
                    var camera = Camera.main;
                    var cursor = (Vector2)camera.WorldToScreenPoint(body.position + Vector3.forward * 5f);
                    bool rapid = kind == SurvivorKind.Scout || kind == SurvivorKind.Navy;
                    int before = gun.Magazine;
                    int shots = 0, pulses = 0;
                    int previousCursor = Field<int>(rig, "recoilCursor");
                    bool sawKick = false, sawClip = false, movingShot = false, playedAudio = false;
                    Assert.IsTrue(gun.Definition.fireClip);
                    var voice = Field<AudioSource>(gun, "audioSource");
                    bool record = rapid && File.Exists("Temp/CharacterArt/rapid-recoil-record");
                    var rightHand = Field<Transform>(rig, "rightHand");
                    var leftHand = Field<Transform>(rig, "leftHand");
                    var rightGrip = Field<Transform>(rig, "rightGrip");
                    var leftGrip = Field<Transform>(rig, "leftGrip");
                    gun.Fired += () =>
                    {
                        shots++;
                        movingShot |= Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude > .15f;
                        int next = Field<int>(rig, "recoilCursor");
                        if (rapid)
                        {
                            Assert.AreNotEqual(previousCursor, next, "A real shot must enqueue exactly one pulse.");
                            var times = Field<float[]>(rig, "recoilTimes");
                            Assert.AreEqual((previousCursor + 1) % times.Length, next);
                            Assert.AreEqual(Time.time, times[previousCursor], .0001f);
                            previousCursor = next;
                            pulses++;
                        }
                        Assert.AreEqual(rig.MuzzlePoint.position, gun.ShotOrigin);
                    };

                    SetMouse(false);
                    yield return null;
                    if (rapid)
                    {
                        keyboard.MakeCurrent();
                        var keys = kind == SurvivorKind.Navy ? new KeyboardState(Key.D, Key.LeftShift) : new KeyboardState(Key.D);
                        InputSystem.QueueStateEvent(keyboard, keys);
                        yield return new WaitForSeconds(.08f);
                    }

                    int clicks = kind == SurvivorKind.Medic ? 2 : 1;
                    for (int click = 0; click < clicks; click++)
                    {
                        int beforeClick = shots;
                        SetMouse(true);
                        int heldFrames = kind == SurvivorKind.Navy ? 33 : 18;
                        for (int frame = 0; frame < heldFrames; frame++)
                        {
                            yield return new WaitForEndOfFrame();
                            var state = rig.Animator.GetCurrentAnimatorStateInfo(1);
                            var flash = rig.MuzzlePoint.GetComponentInChildren<TacticalShotgunFlash>();
                            playedAudio |= voice.isPlaying;
                            if (shots > beforeClick)
                            {
                                Assert.IsTrue(flash && flash.transform.parent == rig.MuzzlePoint);
                                Assert.AreEqual(1, rig.MuzzlePoint.GetComponentsInChildren<TacticalShotgunFlash>().Length);
                                Assert.That(Vector3.Distance(flash.transform.position, rig.MuzzlePoint.position), Is.LessThan(.001f));
                                // A two-bone arm may saturate at the extreme of its aiming envelope.
                                Assert.That(Vector3.Distance(rightHand.position, rightGrip.position), Is.LessThan(.075f), kind + " right grip");
                                Assert.That(Vector3.Distance(leftHand.position, leftGrip.position), Is.LessThan(.075f), kind + " left grip");
                            }

                            if (rapid)
                            {
                                Assert.IsFalse(state.IsName("Shoot"), kind.ToString());
                                sawKick |= Field<Vector3>(rig, "appliedRecoilOffset").sqrMagnitude > .000025f;
                                if (record && frame < 24 && frame % 4 == 1) Capture(rig, kind, frame / 4);
                            }
                            else sawClip |= state.IsName("Shoot") && rig.Animator.GetLayerWeight(1) > .5f;
                        }
                        SetMouse(false);
                        yield return null;
                        if (kind == SurvivorKind.Medic) Assert.AreEqual(beforeClick + 1, shots);
                        if (click + 1 < clicks) yield return new WaitForSeconds(1f / gun.Definition.shotsPerSecond + .10f);
                    }

                    if (kind == SurvivorKind.Navy) Assert.GreaterOrEqual(shots, 4);
                    else Assert.AreEqual(kind == SurvivorKind.Scout ? 3 : clicks, shots, kind.ToString());
                    Assert.AreEqual(before - shots, gun.Magazine);
                    Assert.IsTrue(playedAudio, kind + " firing voice");
                    if (rapid)
                    {
                        Assert.IsTrue(sawKick && movingShot, kind.ToString());
                        Assert.AreEqual(shots, pulses);
                    }
                    else Assert.IsTrue(sawClip, kind.ToString());
                    InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
                    yield return new WaitForSeconds(.5f);
                    yield return new WaitForEndOfFrame();
                    Assert.That(Field<Vector3>(rig, "appliedRecoilOffset").sqrMagnitude, Is.LessThan(.000001f));
                    int settled = shots;
                    gun.RestoreAmmo(0, 0);
                    SetMouse(true);
                    yield return new WaitForSeconds(.06f);
                    SetMouse(false);
                    yield return null;
                    Assert.AreEqual(settled, shots, kind + " empty trigger");
                    Assert.That(Field<Vector3>(rig, "appliedRecoilOffset").sqrMagnitude, Is.LessThan(.000001f));

                    if (kind == SurvivorKind.Navy)
                    {
                        yield return new WaitForSeconds(.3f);
                        gun.RestoreAmmo(10, 0);
                        var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                        var carrier = player.GetComponent<CargoInteractor>();
                        body.position = new Vector3(0f, 1f, -7f);
                        body.transform.position = body.position;
                        body.linearVelocity = Vector3.zero;
                        crate.transform.position = body.position + rig.transform.forward * 1.1f - Vector3.up * .75f;
                        Physics.SyncTransforms();
                        yield return new WaitForFixedUpdate();
                        Assert.IsTrue(gun.TryFire());
                        Assert.Greater(Field<int>(rig, "recoilCount"), 0);
                        keyboard.MakeCurrent();
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                        yield return null;
                        InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
                        Assert.AreSame(crate, carrier.CarriedCargo);
                        float deadline = Time.realtimeSinceStartup + 6f;
                        while (rig.Phase == Phase.Ready && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.AreEqual(Phase.Holster, rig.Phase);
                        Assert.AreEqual(0, Field<int>(rig, "recoilCount"));
                        Assert.IsFalse(gun.TryFire());
                        while (rig.Phase != Phase.Carry && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.AreEqual(Phase.Carry, rig.Phase);
                        Assert.AreSame(rig.CargoSocket.transform, crate.transform.parent);
                        Assert.That(Field<Vector3>(rig, "appliedRecoilOffset").sqrMagnitude, Is.LessThan(.000001f));
                    }
                    Debug.Log($"{kind}: {settled} shots before empty-trigger check. {(rapid ? "One additive pulse per real shot, no Shoot restart." : "Authored single-shot recoil retained.")}");

                    void SetMouse(bool down)
                    {
                        mouse.MakeCurrent();
                        var state = new MouseState { position = cursor };
                        InputSystem.QueueStateEvent(mouse, down ? state.WithButton(MouseButton.Left) : state);
                    }
                }
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                BunkerRepository.FilePathOverride = oldSave;
                Time.captureFramerate = oldRate;
                Time.timeScale = 1f;
            }
        }

        static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);

        static void Capture(ScoutReconVisual rig, SurvivorKind kind, int frame)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(640, 360, 24);
            var pixels = new Texture2D(640, 360, TextureFormat.RGB24, false);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var oldPosition = camera.transform.position;
            var oldRotation = camera.transform.rotation;
            float oldSize = camera.orthographicSize;
            try
            {
                camera.transform.rotation = Quaternion.Euler(45f, 125f, 0f);
                camera.transform.position = rig.transform.position + Vector3.up * .9f - camera.transform.forward * 30f;
                camera.orthographicSize = 1.55f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/Survivors/RecoilReview");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, $"{kind}_{frame + 1}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                camera.orthographicSize = oldSize;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
#endif
