#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.Bunker;
using CargoSquad.Combat;
using UnityEngine.AI;
using CargoSquad.AI;
using CargoSquad.Cargo;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CargoSquad.Tests
{
    public sealed class TacticalCargoVfxTests
    {
        [UnityTest]
        public IEnumerator Seed101PickupDropAndDeliveryFeedback()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            float oldScale = Time.timeScale;
            var previousSave = BunkerRepository.FilePathOverride;
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath,
                    "Integration-" + System.Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                MissionResultTestSupport.KeepSimulationRunning();
                yield return null;
                var map = Object.FindFirstObjectByType<SeededMapGenerator>();
                Assert.AreEqual(101, map.Plan.Seed);
                foreach (var wolf in Object.FindObjectsByType<MutatedWolfAI>(FindObjectsSortMode.None)) wolf.enabled = false;
                foreach (var armored in Object.FindObjectsByType<ArmoredCreatureAI>(FindObjectsSortMode.None)) armored.enabled = false;
                foreach (var spitter in Object.FindObjectsByType<AcidSpitterAI>(FindObjectsSortMode.None)) spitter.enabled = false;
                Assert.IsFalse(RenderSettings.fog);
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                Assert.AreEqual(4, selection.SurvivorCount);
                for (int index = 0; index < selection.SurvivorCount; index++)
                {
                    selection.SelectCharacter(index);
                    Assert.AreEqual(index, selection.SelectedIndex);
                    Assert.IsTrue(selection.GetVisual(index).Definition);
                }
                selection.SelectCharacter(0);
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                Assert.IsFalse(director.TrySpawnOne());
                selection.StartSelectedCharacter();
                yield return null;
                yield return null;
                Assert.IsTrue(selection.HasStarted);
                Assert.AreEqual(3, director.Entries.Count());
                foreach (var entry in director.Entries)
                {
                    foreach (var other in director.Entries)
                        other.weight = other == entry ? 1 : 0;
                    bool spawned = false;
                    for (int attempt = 0; attempt < 15 && !spawned; attempt++)
                    {
                        spawned = director.TrySpawnOne();
                        yield return null;
                    }
                    Assert.IsTrue(spawned, entry.name);
                    var enemy = director.ActiveEnemies.Last();
                    Assert.IsTrue(enemy.GetComponent<NavMeshAgent>().isOnNavMesh, entry.name);
                    Assert.AreEqual(1, enemy.GetComponentsInChildren<MonsterAttackEffects>(true).Length, entry.name);
                    Assert.AreEqual(1, enemy.GetComponentsInChildren<EnemyDamageFeedback>(true).Length, entry.name);
                }
                director.EndRound();
                var cargo = map.MissionCargo;
                var carrier = Object.FindFirstObjectByType<CargoInteractor>();
                var body = carrier.GetComponent<Rigidbody>();
                var station = Object.FindFirstObjectByType<CargoExtraction>();
                var marker = Object.FindFirstObjectByType<ExtractionMarker>();
                var ground = GameObject.Find("Ground").GetComponent<BoxCollider>();
                var dust = carrier.transform.Find("Cargo Pickup Dust Particles").GetComponent<ParticleSystem>();
                var chips = carrier.transform.Find("Cargo lift and landing flecks").GetComponent<ParticleSystem>();

                IEnumerator PressE()
                {
                    keyboard.MakeCurrent();
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
                    yield return null;
                }
                void Move(Vector3 point)
                {
                    body.position = point;
                    body.transform.position = point;
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                }

                Move(station.transform.position);
                yield return new WaitForFixedUpdate();
                yield return PressE();
                Assert.IsNull(carrier.CarriedCargo);
                Assert.AreEqual(MissionOutcome.None, station.Result.Outcome);
                Assert.IsNull(marker.transform.Find("Delivery expanding ring"));
                Assert.AreEqual(0, dust.particleCount + chips.particleCount);

                var stored = cargo.Collider.bounds;
                Move(stored.center + Vector3.back * 1.45f + Vector3.up * (1f - stored.center.y));
                yield return new WaitForFixedUpdate();
                yield return PressE();
                Assert.AreSame(cargo, carrier.CarriedCargo);
                VerifyGroundBurst(dust, chips, stored, 3);
                Capture("Pickup", stored.center);
                yield return new WaitForSeconds(.50f);
                Assert.AreEqual(0, dust.particleCount + chips.particleCount);

                ground.enabled = false;
                yield return PressE();
                ground.enabled = true;
                Assert.AreSame(cargo, carrier.CarriedCargo, "A blocked drop must retain the cargo.");
                Assert.AreEqual(0, dust.particleCount + chips.particleCount);
                Move(new Vector3(0f, 1f, -7f));
                yield return new WaitForFixedUpdate();
                yield return PressE();
                Assert.IsNull(carrier.CarriedCargo);
                var landing = cargo.Collider.bounds;
                VerifyGroundBurst(dust, chips, landing, 5);
                Capture("Drop", landing.center);
                yield return new WaitForSeconds(.50f);
                Assert.AreEqual(0, dust.particleCount + chips.particleCount);

                yield return PressE();
                Assert.AreSame(cargo, carrier.CarriedCargo);
                int finalized = 0;
                station.ResultFinalized += _ => finalized++;
                Move(station.transform.position);
                float deadline = Time.realtimeSinceStartup + 3f;
                while (finalized == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreEqual(MissionOutcome.CargoRecovered, station.Result.Outcome);
                Assert.AreEqual(1, finalized);
                Assert.IsTrue(cargo.IsDelivered);
                yield return new WaitForSecondsRealtime(.21f);
                var ring = marker.transform.Find("Delivery expanding ring");
                var scan = marker.transform.Find("Delivery upward scan");
                var teal = marker.transform.Find("Extraction Particles").GetComponent<ParticleSystem>();
                Assert.IsTrue(ring.GetComponent<LineRenderer>().enabled && scan.GetComponent<LineRenderer>().enabled);
                Assert.Greater(scan.localPosition.y, .25f);
                Assert.Greater(teal.particleCount, 0);
                Capture("Extraction", marker.transform.position, 5.5f);
                yield return new WaitForSecondsRealtime(1.55f);
                Assert.IsFalse(ring.GetComponent<LineRenderer>().enabled || scan.GetComponent<LineRenderer>().enabled);
                Assert.AreEqual(0, teal.particleCount);
                Assert.AreEqual(1, finalized);
                Debug.Log("Seed 101: failed pickup, drop, and delivery had no cues. Successful dust, flecks, and extraction pulses used the confirmed positions and cleaned up.");
            }
            finally
            {
                BunkerRepository.FilePathOverride = previousSave;
                InputSystem.RemoveDevice(keyboard);
                Time.timeScale = oldScale;
            }
        }

        static void VerifyGroundBurst(ParticleSystem dust, ParticleSystem chips, Bounds bounds, int expectedFlecks)
        {
            Assert.AreEqual(expectedFlecks, chips.particleCount);
            var samples = new ParticleSystem.Particle[48];
            int count = dust.GetParticles(samples);
            Assert.Greater(count, 0);
            Vector3 middle = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                middle += samples[i].position;
                Assert.That(samples[i].position.y, Is.InRange(bounds.min.y, bounds.min.y + .19f));
            }
            middle /= count;
            Assert.Less(Vector2.Distance(new Vector2(middle.x, middle.z), new Vector2(bounds.center.x, bounds.center.z)), .13f);
        }

        static void Capture(string name, Vector3 position, float zoom = 2.55f)
        {
            if (!File.Exists("Temp/CharacterArt/tactical-cargo-record")) return;
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            float size = camera.orthographicSize;
            var oldPosition = camera.transform.position;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = zoom;
                camera.transform.position = position + Vector3.up * .35f - camera.transform.forward * 31f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/PostProcessing/Reviews/TacticalCargo");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + "_Seed101_45.png"), image.EncodeToPNG());
            }
            finally
            {
                camera.orthographicSize = size;
                camera.transform.position = oldPosition;
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
