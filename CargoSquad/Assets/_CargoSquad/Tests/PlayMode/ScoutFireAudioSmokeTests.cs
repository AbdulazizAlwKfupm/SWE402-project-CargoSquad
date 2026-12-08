#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using CargoSquad.AI;
using CargoSquad.Bunker;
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
    /// Production Scout SMG: the whole-burst Scout_SMG_Fire recording plays once per accepted burst.
    public sealed class ScoutFireAudioSmokeTests
    {
        [UnityTest]
        public IEnumerator ScoutBurstPlaysNewFireSoundOnce()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "ScoutAudio-" + Guid.NewGuid() + ".json");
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
                var camera = Camera.main;
                var definition = weapon.Definition;
                Assert.AreEqual(SurvivorKind.Scout, ability.Kind);
                Assert.AreEqual("ScoutGameplaySMG", definition.name, "production Scout weapon");
                Assert.IsNotNull(definition.burstFireClip, "burst clip assigned");
                Assert.AreEqual("Scout_SMG_Fire", definition.burstFireClip.name);
                Assert.AreEqual(3, definition.burstCount, "burst unchanged");
                Assert.AreEqual(.1f, definition.burstInterval, 1e-4f, "burst interval unchanged");
                Assert.AreEqual(4.5f, weapon.EffectiveRange, 1e-4f, "range unchanged");
                Assert.AreEqual(20f, weapon.EffectiveConeAngle, 1e-4f, "cone unchanged");
                Assert.AreEqual(16, definition.magazineCapacity, "magazine unchanged");
                Assert.AreEqual(1.3f, definition.reloadDuration, 1e-4f, "reload unchanged");
                Assert.Greater(definition.burstFireClip.length, .3f, "clip spans the burst");

                void Keys(params Key[] keys) { keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
                void Cursor(bool held)
                {
                    var state = new MouseState { position = (Vector2)camera.WorldToScreenPoint(body.position + Vector3.forward * 4f) };
                    mouse.MakeCurrent();
                    InputSystem.QueueStateEvent(mouse, held ? state.WithButton(MouseButton.Left) : state);
                }
                IEnumerator Frames(float seconds) { float until = Time.time + seconds; while (Time.time < until) yield return null; }
                IEnumerator Click() { Cursor(true); yield return null; yield return null; Cursor(false); yield return null; }

                body.position = new Vector3(0f, 1f, -7f); body.transform.position = body.position; body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                Cursor(false);
                yield return Frames(.6f);

                int shots = 0;
                weapon.Fired += () => shots++;
                int reloadCues = 0; AudioClip reloadCue = null;
                weapon.ReloadCuePlayed += clip => { reloadCues++; reloadCue = clip; };

                // One click: three rounds, one burst sound, never the old per-round clip.
                int cues = weapon.FireCuesPlayed;
                yield return Click();
                // A second click mid-burst is rejected and must stay silent.
                yield return Click();
                yield return Frames(.5f);
                Assert.AreEqual(3, shots, "one three-round burst");
                Assert.AreEqual(cues + 1, weapon.FireCuesPlayed, "burst sound once per burst");
                Assert.AreSame(definition.burstFireClip, weapon.LastFireCue, "new Scout sound");
                Assert.AreNotSame(definition.fireClip, weapon.LastFireCue, "old sound not played");

                // A second accepted burst plays it once more.
                yield return Click();
                yield return Frames(.5f);
                Assert.AreEqual(6, shots);
                Assert.AreEqual(cues + 2, weapon.FireCuesPlayed, "second burst, second sound");

                // Empty magazine: clicks are rejected and play no firing sound.
                weapon.RestoreAmmo(0, weapon.Reserve);
                int emptyCues = weapon.FireCuesPlayed, emptyShots = shots;
                yield return Click();
                yield return Frames(.4f);
                Assert.AreEqual(emptyShots, shots, "empty magazine does not fire");
                Assert.AreEqual(emptyCues, weapon.FireCuesPlayed, "empty magazine makes no firing sound");

                // Reload audio unchanged.
                Keys(Key.R); yield return null; Keys();
                yield return Frames(definition.reloadDuration + .3f);
                Assert.AreEqual(16, weapon.Magazine, "reloaded");
                Assert.GreaterOrEqual(reloadCues, 1, "reload cue plays");
                Assert.AreSame(definition.reloadClip, reloadCue, "reload clip unchanged");
                Assert.AreEqual(emptyCues, weapon.FireCuesPlayed, "reload makes no firing sound");

                // Cargo Scanner audio unchanged and separate from firing.
                int abilityCues = audio.AbilityCuesPlayed;
                Keys(Key.Q); yield return null; Keys();
                yield return Frames(.3f);
                Assert.IsTrue(ability.ScanActive, "scanner active");
                Assert.AreEqual(abilityCues + 1, audio.AbilityCuesPlayed, "scanner audio once");
                Assert.AreEqual(emptyCues, weapon.FireCuesPlayed, "scanner makes no firing sound");
                Debug.Log($"Scout audio: {shots} rounds, {weapon.FireCuesPlayed} burst cues, clip {definition.burstFireClip.length:F2}s.");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
            }
        }
    }
}
#endif
