#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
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
    public sealed class ProductionSurvivorSmokeTests
    {
        [UnityTest] public IEnumerator Heavy() => Verify(SurvivorKind.Heavy);
        [UnityTest] public IEnumerator Medic() => Verify(SurvivorKind.Medic);
        [UnityTest] public IEnumerator Scout() => Verify(SurvivorKind.Scout);
        [UnityTest] public IEnumerator Navy() => Verify(SurvivorKind.Navy);

        static IEnumerator Verify(SurvivorKind kind)
        {
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            string previousSave = BunkerRepository.FilePathOverride;
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "SurvivorSmoke-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                Assert.AreEqual(4, selection.SurvivorCount);
                Assert.AreEqual(4, selection.BasePreview.HeadNames.Length);
                selection.SelectCharacter((int)kind);
                selection.StartSelectedCharacter();
                yield return null;
                yield return null;
                Assert.IsTrue(selection.HasStarted);
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                director.EndRound();
                var active = selection.ActiveVisual;
                var rig = active.GetComponent<ScoutReconVisual>();
                Assert.IsTrue(rig && rig.Animator && rig.Animator.runtimeAnimatorController && rig.MuzzlePoint);
                Assert.IsTrue(active.GetComponent<PixelSurvivorDamageFeedback>());
                Assert.IsTrue(active.GetComponent<TacticalSurfaceImpact>());
                Assert.IsTrue(active.GetComponent<ReviewAbilityEffects>());
                var player = active.GetComponentInParent<PlayerController>();
                var gun = player.GetComponent<PlayerWeapon>();
                var ability = player.GetComponent<CharacterAbility>();
                var body = player.GetComponent<Rigidbody>();
                var camera = Camera.main;
                Assert.IsTrue(camera.orthographic);
                Assert.That(active.transform.position.y, Is.InRange(-.5f, .5f));
                body.position = new Vector3(0f, 1f, -7f);
                body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.70f);
                Vector2 cursor = new Vector2(Screen.width * .62f, Screen.height * .53f);
                void SetMouse(bool pressed)
                {
                    mouse.MakeCurrent();
                    var state = new MouseState { position = cursor };
                    InputSystem.QueueStateEvent(mouse, pressed ? state.WithButton(MouseButton.Left) : state);
                }
                IEnumerator KeyPress(Key key)
                {
                    keyboard.MakeCurrent();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
                    yield return null;
                }
                SetMouse(false);
                yield return new WaitForSeconds(.20f);
                int start = gun.Magazine;
                int shots = 0;
                gun.Fired += () => shots++;
                if (kind == SurvivorKind.Medic)
                {
                    Assert.AreEqual(45f, gun.EffectiveConeAngle);
                    Assert.AreEqual(4f, gun.EffectiveRange);
                    player.GetComponent<PlayerStamina>().Tick(true, 1f, 3f);
                }
                if (kind == SurvivorKind.Scout)
                {
                    Assert.AreEqual(20f, gun.EffectiveConeAngle);
                    Assert.AreEqual(4.5f, gun.EffectiveRange);
                }
                if (kind == SurvivorKind.Navy) Assert.AreEqual(0f, gun.EffectiveConeAngle);
                yield return KeyPress(Key.Q);
                Assert.Greater(ability.CooldownRemaining, 0f);
                if (kind == SurvivorKind.Heavy)
                {
                    Assert.IsTrue(ability.IsCharging);
                    yield return new WaitForSeconds(.10f);
                    Capture(camera, kind, active.transform);
                    yield return new WaitForSeconds(.60f);
                }
                if (kind == SurvivorKind.Medic)
                {
                    Assert.That(player.GetComponent<PlayerStamina>().Current, Is.GreaterThanOrEqualTo(99f));
                    Assert.IsTrue(active.GetComponentInChildren<ParticleSystem>());
                    Capture(camera, kind, active.transform);
                }
                if (kind == SurvivorKind.Scout)
                {
                    Assert.IsTrue(ability.ScanActive);
                    var cargo = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    cargo.transform.position = player.transform.position + Vector3.forward * 5f - Vector3.up * .75f;
                    yield return null;
                    CollectionAssert.Contains(player.GetComponent<CargoScannerDisplay>().Detected, cargo);
                    Capture(camera, kind, active.transform);
                }
                if (kind == SurvivorKind.Navy)
                {
                    Assert.IsTrue(ability.UnlimitedAmmo);
                    Capture(camera, kind, active.transform);
                }
                SetMouse(true);
                yield return new WaitForSeconds(.46f);
                SetMouse(false);
                yield return null;
                Assert.That(shots, kind == SurvivorKind.Navy ? Is.GreaterThan(1) : Is.EqualTo(kind == SurvivorKind.Scout ? 3 : 1));
                Assert.AreEqual(kind == SurvivorKind.Navy ? start : start - shots, gun.Magazine);
                Assert.That(Vector3.Distance(gun.ShotOrigin, rig.MuzzlePoint.position), Is.LessThan(.001f));
                Assert.AreEqual(1, rig.MuzzlePoint.GetComponentsInChildren<TacticalShotgunFlash>().Length);
                if (kind == SurvivorKind.Navy)
                {
                    yield return new WaitForSeconds(5f);
                    Assert.IsFalse(ability.UnlimitedAmmo);
                    Assert.IsTrue(gun.TryFire());
                    Assert.AreEqual(start - 1, gun.Magazine);
                }
                if (kind == SurvivorKind.Heavy)
                {
                    player.GetComponent<Health>().ApplyDamageFrom(8f, Vector3.forward, true);
                    var arc = Object.FindFirstObjectByType<SurvivorDamageIndicator>();
                    Assert.IsTrue(arc && arc.enabled);
                    var cargo = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    cargo.transform.position = player.transform.position + Vector3.forward * 1.1f - Vector3.up * .75f;
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                    yield return KeyPress(Key.E);
                    Assert.AreSame(cargo, player.GetComponent<CargoInteractor>().CarriedCargo);
                    float timeout = Time.time + 4f;
                    while (rig.Phase != ScoutReconVisual.LoadPhase.Carry && Time.time < timeout) yield return null;
                    Assert.AreEqual(ScoutReconVisual.LoadPhase.Carry, rig.Phase);
                    Assert.IsTrue(cargo.transform.IsChildOf(rig.CargoSocket.transform));
                    yield return KeyPress(Key.E);
                    timeout = Time.time + 4f;
                    while (rig.Phase != ScoutReconVisual.LoadPhase.Ready && Time.time < timeout) yield return null;
                    Assert.AreEqual(ScoutReconVisual.LoadPhase.Ready, rig.Phase);
                    yield return KeyPress(Key.E);
                    Assert.AreSame(cargo, player.GetComponent<CargoInteractor>().CarriedCargo);
                    var station = Object.FindFirstObjectByType<CargoSquad.Missions.CargoExtraction>();
                    var center = station.GetComponent<BoxCollider>().bounds.center;
                    body.position = new Vector3(center.x, 1f, center.z);
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                    yield return new WaitForSecondsRealtime(.35f);
                    Assert.IsTrue(cargo.IsDelivered);
                }
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static void Capture(Camera camera, SurvivorKind survivor, Transform visual)
        {
            if (!File.Exists("Temp/CharacterArt/production-survivor-record")) return;
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var oldPosition = camera.transform.position;
            var oldRotation = camera.transform.rotation;
            float oldSize = camera.orthographicSize;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = 3.2f;
                camera.transform.rotation = Quaternion.Euler(45f, 145f, 0f);
                camera.transform.position = visual.position + Vector3.up * .85f - camera.transform.forward * 30f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/Survivors/ProductionReview");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, survivor + "_Seed101.png"), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                camera.orthographicSize = oldSize;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
