#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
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
    public sealed class AcidCarriedCargoSmokeTests
    {
        [UnityTest]
        public IEnumerator ConfirmedProductionAcidDamagesOnlyTheCarriedCrate()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "AcidCargo-" + Guid.NewGuid() + ".json");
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
                    var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                    var spitter = director.Entries.Select(entry => entry.prefab.GetComponent<AcidSpitterAI>()).Single(ai => ai);
                    using var config = new SerializedObject(spitter);
                    var projectile = (AcidGlob)config.FindProperty("projectile").objectReferenceValue;
                    float damage = config.FindProperty("spitDamage").floatValue;
                    float speed = config.FindProperty("projectileSpeed").floatValue;
                    using var acid = new SerializedObject(projectile);
                    Assert.AreEqual(8f, acid.FindProperty("cargoAcidDamage").floatValue);
                    director.EndRound();
                    var visual = selection.ActiveVisual.GetComponent<ScoutReconVisual>();
                    var player = visual.GetComponentInParent<PlayerController>();
                    var health = player.GetComponent<Health>();
                    var body = player.GetComponent<Rigidbody>();
                    var capsule = player.GetComponent<CapsuleCollider>();
                    var carrier = player.GetComponent<CargoInteractor>();
                    var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    var station = Object.FindFirstObjectByType<CargoExtraction>();
                    var owner = new GameObject("Acid test shooter").transform;
                    Move(new Vector3(0, 1, -7));
                    float maximum = health.Current;
                    float startingCondition = crate.Condition.Current;
                    int damageEvents = 0, survivorHits = 0;
                    crate.Condition.Changed += (_, _) => damageEvents++;
                    health.HitReceived += (_, _) => survivorHits++;

                    if (kind == SurvivorKind.Heavy)
                    {
                        yield return Shoot(Vector3.right, 3.5f);
                        Assert.AreEqual(maximum - damage, health.Current, .001f);
                        Assert.AreEqual(startingCondition, crate.Condition.Current);
                        Assert.AreEqual(0, damageEvents);
                        health.Restore(health.Maximum);
                        survivorHits = 0;
                    }
                    crate.transform.position = body.position + visual.transform.forward * 1.1f - Vector3.up * .75f;
                    Physics.SyncTransforms();
                    yield return PressE(keyboard);
                    Assert.AreSame(crate, carrier.CarriedCargo);
                    if (kind == SurvivorKind.Heavy)
                    {
                        yield return Await(() => visual.Phase == ScoutReconVisual.LoadPhase.Carry, "carry pose");
                        yield return new WaitForSeconds(.35f);
                    }
                    bool record = kind == SurvivorKind.Heavy && File.Exists("Temp/CharacterArt/acid-cargo-record");
                    Texture2D before = null;
                    if (record)
                    {
                        yield return new WaitForEndOfFrame();
                        before = ScreenCapture.CaptureScreenshotAsTexture();
                    }
                    yield return Shoot(Vector3.right, 3.5f);
                    Assert.AreEqual(maximum - damage, health.Current, .001f, kind.ToString());
                    Assert.AreEqual(startingCondition - 8f, crate.Condition.Current, .001f, kind.ToString());
                    Assert.AreEqual(1, damageEvents, kind.ToString());
                    Assert.AreEqual(1, survivorHits, kind.ToString());

                    if (kind == SurvivorKind.Heavy)
                    {
                        if (record)
                        {
                            yield return new WaitForEndOfFrame();
                            CaptureComparison(before);
                        }
                        // A front shot can contact the carried obstruction first.
                        yield return Shoot(visual.transform.forward, 3.5f);
                        Assert.AreEqual(maximum - damage * 2f, health.Current, .001f);
                        Assert.AreEqual(startingCondition - 16f, crate.Condition.Current, .001f);
                        Assert.AreEqual(2, damageEvents);
                        Assert.AreEqual(2, survivorHits);

                        yield return Shoot(Vector3.right, .45f);
                        Assert.AreEqual(2, damageEvents);
                        Assert.AreEqual(2, survivorHits);

                        var cover = new GameObject("Acid test cover");
                        cover.transform.position = capsule.bounds.center + Vector3.right * 1f;
                        cover.AddComponent<BoxCollider>().size = new Vector3(.16f, 1.5f, 1f);
                        Physics.SyncTransforms();
                        yield return Shoot(Vector3.right, 3.5f);
                        Assert.AreEqual(2, damageEvents);
                        Assert.AreEqual(2, survivorHits);
                        Assert.IsTrue(Object.FindObjectsByType<AcidImpactSplash>(FindObjectsSortMode.None)
                            .Any(splash => splash.transform.Find("Temporary acid stain")));
                        Object.Destroy(cover);
                        yield return null;

                        yield return PressE(keyboard);
                        Assert.IsNull(carrier.CarriedCargo);
                        Assert.AreEqual(startingCondition - 16f, crate.Condition.Current, .001f);
                        Assert.IsTrue(crate.Collider.enabled);
                        yield return Await(() => visual.Phase == ScoutReconVisual.LoadPhase.Ready, "drop completed");
                        yield return PressE(keyboard);
                        Assert.AreSame(crate, carrier.CarriedCargo);
                        Move(station.GetComponent<BoxCollider>().bounds.center);
                        yield return Await(() => station.Result.Outcome == MissionOutcome.CargoRecovered, "normal extraction");
                        Assert.AreEqual(startingCondition - 16f, station.Result.CargoCondition, .001f);
                        Assert.AreEqual(2, damageEvents);
                    }
                    Debug.Log($"{kind}: survivor {maximum:0} → {health.Current:0}, cargo {startingCondition:0} → {crate.Condition.Current:0}, {damageEvents} condition events.");
                    Object.Destroy(owner.gameObject);

                    IEnumerator Shoot(Vector3 from, float range)
                    {
                        Vector3 target = capsule.bounds.center;
                        var glob = Object.Instantiate(projectile, target + from * 2f, Quaternion.identity);
                        glob.Launch(owner, target, speed, damage, range);
                        yield return Await(() => !glob, "projectile resolved");
                    }

                    void Move(Vector3 point)
                    {
                        body.position = new Vector3(point.x, 1f, point.z);
                        body.transform.position = body.position;
                        body.linearVelocity = Vector3.zero;
                        Physics.SyncTransforms();
                    }
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator PressE(Keyboard keyboard)
        {
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
            yield return null;
        }

        static IEnumerator Await(Func<bool> predicate, string label)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!predicate() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(predicate(), label);
        }

        static void CaptureComparison(Texture2D before)
        {
            var after = ScreenCapture.CaptureScreenshotAsTexture();
            var image = new Texture2D(before.width, before.height + after.height, TextureFormat.RGB24, false);
            try
            {
                image.SetPixels(0, after.height, before.width, before.height, before.GetPixels());
                image.SetPixels(0, 0, after.width, after.height, after.GetPixels());
                image.Apply();
                string folder = Path.GetFullPath("../ArtSource/Survivors/AcidCargoReview");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "Cargo_Condition_Before_And_After.png"), image.EncodeToPNG());
            }
            finally
            {
                Object.Destroy(image);
                Object.Destroy(before);
                Object.Destroy(after);
            }
        }
    }
}
#endif
