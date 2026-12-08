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

namespace CargoSquad.Tests
{
    /// Animation Task 5B: production Scout SMG reload and Cargo Scanner gestures.
    public sealed class ScoutHandlingSmokeTests
    {
        [UnityTest]
        public IEnumerator ScoutReloadAndScannerGestures()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool record = File.Exists("Temp/CharacterArt/scout-record");
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Scout-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Scout);
                selection.StartSelectedCharacter();
                yield return null;
                yield return null;
                Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                var rig = selection.ActiveVisual.GetComponent<ScoutReconVisual>();
                var actor = rig.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>();
                var weapon = actor.GetComponent<PlayerWeapon>();
                var ability = actor.GetComponent<CharacterAbility>();
                var audio = actor.GetComponentInChildren<PlayerAudio>();
                var effects = (ReviewAbilityEffects)typeof(CharacterAbility)
                    .GetField("visualEffects", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(ability);
                Assert.IsNotNull(effects, "production ability effects");
                var health = actor.GetComponent<Health>();
                var carrier = actor.GetComponent<CargoInteractor>();
                var camera = Camera.main;
                Assert.AreEqual(SurvivorKind.Scout, ability.Kind);
                Assert.AreEqual(3, weapon.Definition.burstCount, "burst unchanged");
                Assert.AreEqual(16, weapon.Definition.magazineCapacity, "magazine unchanged");
                Assert.AreEqual(1.3f, weapon.Definition.reloadDuration, 1e-4f, "reload duration unchanged");
                Transform Field(string name) =>
                    (Transform)typeof(ScoutReconVisual).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);
                Transform rightHand = Field("rightHand"), rightGrip = Field("rightGrip");
                Transform leftHand = Field("leftHand"), leftGrip = Field("leftGrip");
                Transform pivot = rig.WeaponPivot;

                void Keys(params Key[] keys) { keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
                void Cursor(float yaw, bool held = false)
                {
                    var point = body.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 4f;
                    var state = new MouseState { position = (Vector2)camera.WorldToScreenPoint(point) };
                    mouse.MakeCurrent();
                    InputSystem.QueueStateEvent(mouse, held ? state.WithButton(MouseButton.Left) : state);
                }
                void Place()
                {
                    body.position = new Vector3(0f, 1f, -7f);
                    body.transform.position = body.position;
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                }
                void Hands(string label, bool support = true)
                {
                    Assert.That(Vector3.Distance(rightHand.position, rightGrip.position), Is.LessThan(.03f), label + " right grip");
                    if (support) Assert.That(Vector3.Distance(leftHand.position, leftGrip.position), Is.LessThan(.03f), label + " left grip");
                }
                IEnumerator Frames(float seconds, Action each = null)
                {
                    float until = Time.time + seconds;
                    while (Time.time < until) { yield return new WaitForEndOfFrame(); each?.Invoke(); }
                }
                IEnumerator Press(params Key[] keys) { Keys(keys); yield return null; Keys(); }

                Place();
                Cursor(0f);
                yield return Frames(.6f);
                var restPivot = pivot.localPosition;
                Hands("rest");

                // ---- One click: the unchanged three-round burst.
                int fired = 0;
                weapon.Fired += () => fired++;
                int magazine = weapon.Magazine;
                Cursor(0f, true);
                yield return Frames(.5f, () => Hands("burst"));
                Cursor(0f);
                yield return Frames(.4f);
                Assert.AreEqual(3, fired, "three-round burst");
                Assert.AreEqual(magazine - 3, weapon.Magazine);

                // ---- Reload: one gesture, ammo updated once, hands and pivot restored.
                magazine = weapon.Magazine;
                int reserve = weapon.Reserve, ammoChanges = 0, lastMagazine = magazine, gestures = rig.ReloadGestures;
                weapon.Changed += () => { if (weapon.Magazine != lastMagazine) { ammoChanges++; lastMagazine = weapon.Magazine; } };
                yield return Press(Key.R);
                Assert.IsTrue(weapon.Reloading);
                float support = 0f;
                Action reloadFrame = () =>
                {
                    if (!rig.ReloadGestureActive) return;
                    Hands("reload", false);
                    support = Mathf.Max(support, Vector3.Distance(leftHand.position, leftGrip.position));
                };
                if (record) yield return Record(rig, "Scout_Reload", 86, reloadFrame);
                yield return Frames(weapon.Definition.reloadDuration + .35f, reloadFrame);
                Assert.IsFalse(weapon.Reloading);
                Assert.AreEqual(gestures + 1, rig.ReloadGestures, "one reload gesture");
                Assert.AreEqual(1, ammoChanges, "ammo updated once");
                Assert.AreEqual(16, weapon.Magazine);
                Assert.AreEqual(reserve - (16 - magazine), weapon.Reserve);
                Assert.Greater(support, .1f, "support hand changes the magazine");
                Assert.IsFalse(rig.ReloadGestureActive);
                Hands("after reload");
                Assert.That(Vector3.Distance(restPivot, pivot.localPosition), Is.LessThan(.002f), "pivot restored");

                // ---- Damage never activates the scanner.
                int qGestures = rig.RestoreGestures, cues = audio.AbilityCuesPlayed;
                health.ApplyDamageFrom(4f, Vector3.right, false);
                yield return Frames(.7f);
                Assert.IsFalse(ability.ScanActive, "damage does not scan");
                Assert.AreEqual(qGestures, rig.RestoreGestures, "damage does not gesture");

                // ---- Q while walking: one gesture, the approved pulse and audio, movement continues.
                Keys(Key.W);
                yield return Frames(.3f);
                Keys(Key.W, Key.Q);
                yield return null;
                Keys(Key.W);
                Assert.IsTrue(ability.ScanActive, "scan active");
                Assert.AreEqual(qGestures + 1, rig.RestoreGestures, "one scan gesture");
                Assert.AreEqual("Scan", typeof(ReviewAbilityEffects).GetField("cue", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(effects).ToString(), "approved golden pulse cue");
                Assert.AreEqual(ability.CooldownDuration, ability.CooldownRemaining, .05f, "cooldown");
                float reach = 0f, slowest = float.MaxValue;
                Action scanFrame = () =>
                {
                    if (!rig.RestoreGestureActive) return;
                    Hands("scan", false);
                    reach = Mathf.Max(reach, Vector3.Distance(leftHand.position, leftGrip.position));
                    slowest = Mathf.Min(slowest, Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude);
                };
                if (record) yield return Record(rig, "Scout_Scan", 36, scanFrame);
                yield return Frames(ScoutReconVisual.ScanGestureDuration + .15f, scanFrame);
                Keys();
                Assert.AreEqual(cues + 1, audio.AbilityCuesPlayed, "scanner audio once");
                Assert.IsFalse(rig.RestoreGestureActive);
                Assert.That(ScoutReconVisual.ScanGestureDuration, Is.InRange(.4f, .6f));
                Assert.Greater(reach, .15f, "support hand reaches the headset");
                Assert.Greater(slowest, 2f, "movement continues during the gesture");
                yield return Frames(.3f);
                Hands("after scan");
                yield return Press(Key.Q);
                Assert.AreEqual(qGestures + 1, rig.RestoreGestures, "cooldown blocks a second gesture");
                Assert.AreEqual(cues + 1, audio.AbilityCuesPlayed, "cooldown blocks audio");

                // ---- Turning and aiming remain responsive.
                Place();
                Cursor(100f, true);
                yield return Frames(.5f);
                Assert.Less(Vector3.Angle(rig.transform.forward, weapon.AimDirection), 4f, "turns to aim");
                Hands("aim turn");
                Cursor(100f);
                yield return Frames(.5f);

                // ---- Cleanup: pickup during a reload, then death during a reload.
                weapon.AimAtScreen(camera.WorldToScreenPoint(body.position + rig.transform.forward * 4f));
                weapon.TryFire();
                yield return Frames(.5f);
                yield return Press(Key.R);
                yield return Frames(.3f);
                Assert.IsTrue(rig.ReloadGestureActive, "reload gesture before pickup");
                var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                crate.transform.position = body.position + rig.transform.forward * 1.1f - Vector3.up * .75f;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return Press(Key.E);
                Assert.AreSame(crate, carrier.CarriedCargo, "pickup");
                yield return Frames(.1f);
                Assert.IsFalse(rig.ReloadGestureActive, "pickup clears reload gesture");
                float deadline = Time.realtimeSinceStartup + 10f;
                while (rig.Phase != ScoutReconVisual.LoadPhase.Carry && Time.realtimeSinceStartup < deadline) yield return null;
                yield return Frames(.4f);
                Assert.IsFalse(rig.ReloadGestureActive);
                yield return Press(Key.E);
                deadline = Time.realtimeSinceStartup + 10f;
                while (rig.Phase != ScoutReconVisual.LoadPhase.Ready && Time.realtimeSinceStartup < deadline) yield return null;
                yield return Frames(.5f);
                Hands("after unholster");
                if (weapon.Magazine == 8) { weapon.AimAtScreen(camera.WorldToScreenPoint(body.position + rig.transform.forward * 4f)); weapon.TryFire(); yield return Frames(.5f); }
                yield return Press(Key.R);
                yield return Frames(.25f);
                Assert.IsTrue(rig.ReloadGestureActive, "reload gesture before death");
                // The death presentation path (Health.Died -> Die), without ending the mission.
                rig.Die();
                yield return Frames(.2f);
                Assert.IsFalse(rig.ReloadGestureActive, "death clears reload gesture");
                Assert.IsFalse(rig.RestoreGestureActive);
                Debug.Log($"Scout: burst {fired}, reload support reach {support:F2} m, scan reach {reach:F2} m, slowest move {slowest:F2} m/s.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator Record(ScoutReconVisual rig, string name, int frames, Action perFrame)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(480, 360, 24);
            var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Survivors/ScoutHandlingReview/" + name);
            Directory.CreateDirectory(folder);
            try
            {
                for (int i = 0; i < frames; i++)
                {
                    yield return new WaitForEndOfFrame();
                    perFrame?.Invoke();
                    if (i % 2 != 0) continue;
                    var oldTarget = camera.targetTexture;
                    var oldActive = RenderTexture.active;
                    var oldPosition = camera.transform.position;
                    var oldRotation = camera.transform.rotation;
                    float oldSize = camera.orthographicSize;
                    try
                    {
                        camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                        camera.transform.position = rig.transform.position + Vector3.up * .8f - camera.transform.forward * 30f;
                        camera.orthographicSize = 1.3f;
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                        File.WriteAllBytes(Path.Combine(folder, $"{i / 2:D2}.png"), pixels.EncodeToPNG());
                    }
                    finally
                    {
                        camera.targetTexture = oldTarget;
                        camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                        camera.orthographicSize = oldSize;
                        RenderTexture.active = oldActive;
                    }
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
#endif
