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
    /// Animation Task 5C: production Navy rifle reload, unlimited-ammo gesture and red laser sight.
    public sealed class NavyHandlingSmokeTests
    {
        [UnityTest]
        public IEnumerator NavyReloadOverdriveAndLaser()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool record = File.Exists("Temp/CharacterArt/navy-record");
            GameObject wall = null;
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Navy-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Navy);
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
                var glow = rig.GetComponent<NavyReviewRifleGlow>();
                Assert.IsNotNull(effects, "production ability effects");
                Assert.IsNotNull(glow, "production rifle glow");
                var carrier = actor.GetComponent<CargoInteractor>();
                var camera = Camera.main;
                Assert.AreEqual(SurvivorKind.Navy, ability.Kind);
                Assert.IsTrue(weapon.Definition.automatic, "automatic unchanged");
                Assert.AreEqual(24, weapon.Definition.magazineCapacity, "magazine unchanged");
                Assert.AreEqual(1.8f, weapon.Definition.reloadDuration, 1e-4f, "reload duration unchanged");
                Transform Field(string name) =>
                    (Transform)typeof(ScoutReconVisual).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);
                Transform rightHand = Field("rightHand"), rightGrip = Field("rightGrip");
                Transform leftHand = Field("leftHand"), leftGrip = Field("leftGrip");
                Transform pivot = rig.WeaponPivot;
                bool Glowing() => (bool)typeof(NavyReviewRifleGlow).GetField("glowing", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(glow);
                string Cue() => typeof(ReviewAbilityEffects).GetField("cue", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(effects).ToString();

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
                void LaserOnAim(string label)
                {
                    Assert.IsTrue(weapon.LaserVisible, label + " laser visible");
                    Assert.Less(Vector3.Distance(weapon.LaserStart, weapon.ShotOrigin), .001f, label + " laser starts at the muzzle");
                    Assert.Less(Vector3.Angle(weapon.LaserEnd - weapon.LaserStart, weapon.AimDirection), .5f, label + " laser follows aim");
                    Assert.LessOrEqual(Vector3.Distance(weapon.LaserStart, weapon.LaserEnd), weapon.EffectiveRange + .001f, label + " laser range");
                    Assert.AreEqual(2, weapon.LaserRendererCount, label + " no duplicate laser renderers");
                    Assert.IsFalse(weapon.ConeVisible, label + " old cone line hidden");
                }
                void Off(string label) { Assert.IsFalse(weapon.LaserVisible, label + " laser off"); Assert.LessOrEqual(weapon.LaserRendererCount, 2, label + " no duplicate renderers"); }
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
                Off("idle");
                // ---- Walking and sprinting without aim input keep the laser off, even though the rifle faces the cursor.
                Keys(Key.W);
                yield return Frames(.4f, () => Off("walking"));
                Keys(Key.W, Key.LeftShift);
                yield return Frames(.4f, () => Off("sprinting"));
                Keys();
                yield return Frames(.3f);
                Place();
                Cursor(0f);
                yield return Frames(.4f, () => Off("idle again"));

                // ---- Automatic fire with recoil; the laser stays on and reaches the effective range or first hit.
                int fired = 0;
                weapon.Fired += () => fired++;
                float kick = 0f;
                Cursor(0f, true);
                yield return Frames(.6f, () => { Hands("auto", false); kick = Mathf.Max(kick, Vector3.Distance(restPivot, pivot.localPosition)); LaserOnAim("auto"); });
                Cursor(0f);
                yield return Frames(.3f);
                Off("after releasing fire");
                yield return Frames(.1f);
                Assert.GreaterOrEqual(fired, 3, "automatic fire");
                Assert.Greater(kick, .004f, "recoil still applied");

                // ---- Reload: one gesture, ammo once, laser hidden while lowered, hands and pivot restored.
                int magazine = weapon.Magazine, reserve = weapon.Reserve, ammoChanges = 0, lastMagazine = magazine, gestures = rig.ReloadGestures;
                weapon.Changed += () => { if (weapon.Magazine != lastMagazine) { ammoChanges++; lastMagazine = weapon.Magazine; } };
                yield return Press(Key.R);
                Assert.IsTrue(weapon.Reloading);
                float support = 0f;
                Action reloadFrame = () =>
                {
                    if (!rig.ReloadGestureActive) return;
                    Hands("reload", false);
                    Assert.IsFalse(weapon.LaserVisible, "laser hidden during reload");
                    support = Mathf.Max(support, Vector3.Distance(leftHand.position, leftGrip.position));
                };
                if (record) yield return Record(rig, "Navy_Reload", 118, reloadFrame, 1.3f, Vector3.zero);
                yield return Frames(weapon.Definition.reloadDuration + .35f, reloadFrame);
                Assert.IsFalse(weapon.Reloading);
                Assert.AreEqual(gestures + 1, rig.ReloadGestures, "one reload gesture");
                Assert.AreEqual(1, ammoChanges, "ammo updated once");
                Assert.AreEqual(24, weapon.Magazine);
                Assert.AreEqual(reserve - (24 - magazine), weapon.Reserve);
                Assert.Greater(support, .12f, "support hand changes the magazine");
                Assert.IsFalse(rig.ReloadGestureActive);
                Hands("after reload");
                Assert.That(Vector3.Distance(restPivot, pivot.localPosition), Is.LessThan(.002f), "pivot restored");
                Off("after reload");

                // ---- Q: one gesture, unlimited ammo for 5 s, cyan glow, audio, cooldown, laser stays on.
                int qGestures = rig.RestoreGestures, cues = audio.AbilityCuesPlayed;
                yield return Press(Key.Q);
                Assert.IsTrue(ability.UnlimitedAmmo, "unlimited ammo active");
                float startedAt = Time.time;
                Assert.AreEqual(qGestures + 1, rig.RestoreGestures, "one Q gesture");
                Assert.AreEqual("AmmoStart", Cue(), "approved cyan ammo cue");
                Assert.AreEqual(ability.CooldownDuration, ability.CooldownRemaining, .05f, "cooldown");
                float press = 0f;
                Action qFrame = () =>
                {
                    if (!rig.RestoreGestureActive) return;
                    Hands("Q", false);
                    Off("Q alone");
                    press = Mathf.Max(press, Vector3.Distance(leftHand.position, leftGrip.position));
                };
                if (record) yield return Record(rig, "Navy_UnlimitedAmmo", 46, qFrame, 1.3f, Vector3.zero);
                yield return Frames(ScoutReconVisual.OverdriveGestureDuration + .15f, qFrame);
                Assert.AreEqual(cues + 1, audio.AbilityCuesPlayed, "overdrive audio once");
                Assert.IsTrue(Glowing(), "rifle glows");
                Assert.IsFalse(rig.RestoreGestureActive);
                Assert.That(ScoutReconVisual.OverdriveGestureDuration, Is.InRange(.4f, .6f));
                Assert.Greater(press, .06f, "support hand reaches the control");
                Hands("after Q");
                magazine = weapon.Magazine;
                Cursor(0f, true);
                yield return Frames(.5f, () => LaserOnAim("Q aiming"));
                Cursor(0f);
                yield return Frames(.3f);
                Off("Q after release");
                Assert.AreEqual(magazine, weapon.Magazine, "unlimited ammo does not spend the magazine");
                yield return Press(Key.Q);
                Assert.AreEqual(qGestures + 1, rig.RestoreGestures, "cooldown blocks a second gesture");
                while (ability.UnlimitedAmmo && Time.time < startedAt + 6f) yield return null;
                Assert.AreEqual(5f, Time.time - startedAt, .1f, "unlimited ammo lasts 5 s");
                yield return Frames(.5f);
                Assert.IsFalse(Glowing(), "glow materials restored");
                foreach (var renderer in rig.GetComponentsInChildren<MeshRenderer>())
                foreach (var material in renderer.sharedMaterials)
                    Assert.IsFalse(material && material.name.Contains("Review Ammo Glow"), "original rifle materials restored");
                Assert.AreEqual(cues + 1, audio.AbilityCuesPlayed, "no audio from cooldown press");

                // ---- Laser stops at a wall placed in the aim path, and agrees with the shot.
                Place();
                Cursor(0f);
                yield return Frames(.4f);
                var aim = weapon.AimDirection;
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "Navy laser test wall";
                wall.transform.localScale = new Vector3(3f, 3f, .3f);
                wall.transform.rotation = Quaternion.LookRotation(aim);
                wall.transform.position = weapon.ShotOrigin + aim * 3.15f;
                Physics.SyncTransforms();
                Off("wall before aiming");
                Cursor(0f, true);
                yield return Frames(.1f);
                LaserOnAim("wall");
                Assert.IsTrue(weapon.LaserBlocked, "laser blocked by wall");
                Assert.AreEqual(0f, Vector3.Dot(weapon.LaserEnd - (wall.transform.position - aim * .15f), aim), .02f, "laser stops at the wall face");
                Action laserFrame = () => LaserOnAim("wall fire");
                if (record) yield return Record(rig, "Navy_RedLaser", 70, laserFrame, 2.3f, aim * 1.6f);
                yield return Frames(.4f, laserFrame);
                Cursor(0f);
                Object.Destroy(wall);
                wall = null;
                yield return Frames(.3f);

                // ---- Hidden while carrying, restored after unholster, hidden on death.
                var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                crate.transform.position = body.position + rig.transform.forward * 1.1f - Vector3.up * .75f;
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return Press(Key.E);
                Assert.AreSame(crate, carrier.CarriedCargo, "pickup");
                yield return Frames(.1f);
                Assert.IsFalse(weapon.LaserVisible, "laser hidden on pickup");
                float deadline = Time.realtimeSinceStartup + 10f;
                while (rig.Phase != ScoutReconVisual.LoadPhase.Carry && Time.realtimeSinceStartup < deadline) { Assert.IsFalse(weapon.LaserVisible, "hidden while holstering"); yield return null; }
                yield return Frames(.3f);
                Assert.IsFalse(weapon.LaserVisible, "laser hidden while carrying");
                yield return Press(Key.E);
                deadline = Time.realtimeSinceStartup + 10f;
                while (rig.Phase != ScoutReconVisual.LoadPhase.Ready && Time.realtimeSinceStartup < deadline) { Assert.IsFalse(weapon.LaserVisible, "hidden while unholstering"); yield return null; }
                yield return Frames(.5f);
                Hands("after unholster");
                Off("after unholster");
                Cursor(0f, true);
                yield return Frames(.2f, () => LaserOnAim("aim after unholster"));
                var update = (Action)Delegate.CreateDelegate(typeof(Action), weapon,
                    typeof(PlayerWeapon).GetMethod("UpdateLaser", BindingFlags.NonPublic | BindingFlags.Instance));
                update();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++) update();
                Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before, "laser update allocates nothing");
                LaserOnAim("aim before death");
                rig.Die();
                yield return Frames(.2f);
                Assert.IsFalse(weapon.LaserVisible, "laser hidden on death");
                Cursor(0f);
                Assert.IsFalse(rig.ReloadGestureActive);
                Assert.IsFalse(rig.RestoreGestureActive);
                Debug.Log($"Navy: auto {fired} shots, recoil {kick:F3} m, reload reach {support:F2} m, Q reach {press:F2} m.");
            }
            finally
            {
                if (wall) Object.Destroy(wall);
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator Record(ScoutReconVisual rig, string name, int frames, Action perFrame, float size, Vector3 focus)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(480, 360, 24);
            var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Survivors/NavyHandlingReview/" + name);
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
                        camera.transform.position = rig.transform.position + focus + Vector3.up * .8f - camera.transform.forward * 30f;
                        camera.orthographicSize = size;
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
