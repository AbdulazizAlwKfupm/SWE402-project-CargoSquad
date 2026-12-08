#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CargoSquad.Tests
{
    public sealed class ProductionRenderingSmokeTests
    {
        static string Evidence => Path.GetFullPath("../ArtSource/PostProcessing/Reviews/Production");
        const int Width = 1920, Height = 1080;

        [UnityTest]
        public IEnumerator DeployedCameraAndDynamicEncounterEffects()
        {
            string save = BunkerRepository.FilePathOverride;
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath,
                    "ProductionRendering-" + System.Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                MissionResultTestSupport.KeepSimulationRunning();
                var map = Object.FindFirstObjectByType<SeededMapGenerator>();
                Assert.AreEqual(101, map.Plan.Seed);
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.StartSelectedCharacter();
                yield return null;
                yield return null;
                Assert.IsTrue(selection.HasStarted);
                var player = Object.FindFirstObjectByType<PlayerController>();
                var body = player.GetComponent<Rigidbody>();
                Move(body, new Vector3(5.6f, 1f, -7f));
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                var entries = director.Entries.ToArray();
                Assert.AreEqual(3, entries.Length);
                foreach (var entry in entries)
                {
                    entry.weight = 0;
                    entry.unlockAfterSeconds = 0;
                }
                CheckCamera(Camera.main, map.Plan.CargoPosition);
                foreach (var entry in entries)
                {
                    entry.weight = 1;
                    bool spawned = false;
                    for (int attempt = 0; attempt < 25 && !spawned; attempt++)
                    {
                        spawned = director.TrySpawnOne();
                        if (!spawned) yield return null;
                    }
                    entry.weight = 0;
                    Assert.IsTrue(spawned, entry.name);
                    var enemy = director.ActiveEnemies.Last();
                    Assert.AreEqual(director.transform, enemy.transform.parent);
                    Assert.AreEqual(1, enemy.GetComponents<MonsterAttackEffects>().Length);
                    Assert.AreEqual(1, enemy.GetComponents<EnemyDamageFeedback>().Length);
                    Assert.IsEmpty(enemy.GetComponents<EnemyHitFlash>(), "Hit flash should be allocated on contact.");
                    var agent = enemy.GetComponent<NavMeshAgent>();
                    Assert.IsTrue(agent.isOnNavMesh);
                    if (enemy.TryGetComponent(out MutatedWolfAI wolf))
                    {
                        Assert.AreEqual(1, enemy.GetComponents<WolfDeathFeedback>().Length);
                        Assert.IsTrue(agent.Warp(new Vector3(7f, 0f, -7f)));
                        Move(body, new Vector3(4.5f, 1f, -7f));
                        int contacts = 0;
                        wolf.BiteContact += () => contacts++;
                        var survivorHealth = player.GetComponent<Health>();
                        float initial = survivorHealth.Current;
                        yield return WaitFor(() => wolf.State == WolfState.Attack, "wolf windup");
                        Move(body, new Vector3(1f, 1f, -7f));
                        yield return WaitFor(() => contacts == 1, "wolf miss");
                        Assert.AreEqual(initial, survivorHealth.Current);
                        Assert.IsNull(wolf.transform.Find("Infected bite flecks"));
                        Move(body, new Vector3(5.6f, 1f, -7f));
                        yield return WaitFor(() => survivorHealth.Current < initial, "confirmed bite");
                        yield return null;
                        Assert.AreEqual(2, contacts);
                        Assert.AreEqual(3, wolf.GetComponentsInChildren<LineRenderer>().Count(line => line.enabled && line.name.StartsWith("Confirmed bite slash")));
                        Capture(Camera.main, "Wolf_Bite", (wolf.transform.position + body.position) * .5f, 2.5f);
                        yield return MonsterDamageVfxTests.Check(wolf, "Wolf", () => Object.FindObjectsByType<WolfDeathBurst>(FindObjectsSortMode.None),
                            "Mutated Mist", 4, "Crimson Burst");
                    }
                    else if (enemy.TryGetComponent(out ArmoredCreatureAI armored))
                    {
                        Assert.AreEqual(1, enemy.GetComponents<GroundSmashFeedback>().Length);
                        Assert.AreEqual(1, enemy.GetComponents<ArmoredDeathFeedback>().Length);
                        Assert.IsTrue(agent.Warp(new Vector3(7f, 0f, -7f)));
                        Move(body, new Vector3(5.6f, 1f, -7f));
                        int swipe = 0, smash = 0;
                        armored.SwipeContact += () => swipe++;
                        armored.GroundSmashContact += () => smash++;
                        yield return WaitFor(() => swipe == 1, "armored swipe");
                        yield return null;
                        Assert.AreEqual(2, armored.GetComponentsInChildren<LineRenderer>().Count(line => line.enabled && line.name.StartsWith("Heavy swipe arc")));
                        yield return WaitFor(() => armored.GetComponentInChildren<SmashGroundShape>(), "smash warning");
                        yield return WaitFor(() => smash == 1, "armored smash");
                        var impact = Object.FindObjectsByType<GroundSmashBurst>(FindObjectsSortMode.None).Single();
                        Capture(Camera.main, "Armored_Smash", impact.transform.position, 2.8f);
                        yield return WaitFor(() => !impact, "smash cleanup");
                        yield return MonsterDamageVfxTests.Check(armored, "Armored", () => Object.FindObjectsByType<ArmoredDeathBurst>(FindObjectsSortMode.None),
                            "Heavy Collapse Dust", 3, "Metallic Sparks");
                    }
                    else
                    {
                        var spitter = enemy.GetComponent<AcidSpitterAI>();
                        Assert.IsTrue(spitter);
                        Assert.AreEqual(1, enemy.GetComponents<SpitterDeathFeedback>().Length);
                        Assert.IsTrue(agent.Warp(new Vector3(7f, 0f, -7f)));
                        Move(body, new Vector3(1f, 1f, -7f));
                        int launches = 0;
                        spitter.SpitLaunched += () => launches++;
                        yield return WaitFor(() => launches == 1, "acid launch");
                        var glob = Object.FindObjectsByType<AcidGlob>(FindObjectsSortMode.None).Single();
                        Assert.Greater(spitter.transform.Find("Acid mouth droplets").GetComponent<ParticleSystem>().particleCount, 0);
                        var trail = glob.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "Trailing Droplets");
                        yield return WaitFor(() => glob && trail.particleCount > 0, "acid trail");
                        // The approved stain appears on scenery. Intercept the live glob
                        // after launch so the temporary cover does not affect AI targeting.
                        var barrier = new GameObject("Acid impact test cover");
                        barrier.transform.position = Vector3.Lerp(glob.transform.position, body.position, .55f);
                        barrier.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(body.position - glob.transform.position, Vector3.up));
                        barrier.AddComponent<BoxCollider>().size = new Vector3(2.5f, 2.5f, .2f);
                        Physics.SyncTransforms();
                        yield return WaitFor(() => !glob, "acid impact on cover");
                        var splash = Object.FindObjectsByType<AcidImpactSplash>(FindObjectsSortMode.None).Single();
                        var stain = splash.transform.Find("Temporary acid stain");
                        Assert.IsTrue(stain);
                        Assert.IsNull(stain.GetComponent<Collider>());
                        Capture(Camera.main, "Spitter_Impact", splash.transform.position, 2.8f);
                        yield return WaitFor(() => !stain, "acid stain cleanup");
                        Object.Destroy(barrier);
                        yield return MonsterDamageVfxTests.Check(spitter, "Spitter", () => Object.FindObjectsByType<SpitterDeathBurst>(FindObjectsSortMode.None),
                            "Toxic Vapor", 3, "Reservoir Rupture");
                    }
                    player.GetComponent<Health>().Restore(1000f);
                }
            }
            finally
            {
                BunkerRepository.FilePathOverride = save;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator WaitFor(System.Func<bool> condition, string description)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), description);
        }

        static void Move(Rigidbody body, Vector3 position)
        {
            body.position = position;
            body.transform.position = position;
            body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        static void CheckCamera(Camera camera, Vector3 location)
        {
            Assert.IsTrue(camera.orthographic && camera.GetComponent<TopDownCameraFollow>());
            Assert.IsFalse(RenderSettings.fog);
            var data = camera.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UniversalAdditionalCameraData");
            var post = data.GetType().GetProperty("renderPostProcessing");
            Assert.IsTrue((bool)post.GetValue(data));
            Assert.AreEqual("SubpixelMorphologicalAntiAliasing", data.GetType().GetProperty("antialiasing").GetValue(data).ToString());
            Assert.AreEqual("High", data.GetType().GetProperty("antialiasingQuality").GetValue(data).ToString());
            var volume = GameObject.Find("Industrial Atmosphere").GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "Volume");
            Assert.IsTrue(volume.isActiveAndEnabled);
            Assert.AreEqual("CargoSquad_Cinematic_Industrial", ((Object)volume.GetType().GetField("sharedProfile").GetValue(volume)).name);
            Assert.AreEqual(0f, camera.GetComponent<LowHealthFeedback>().Intensity);
            try
            {
                post.SetValue(data, false);
                var off = Capture(camera, "Post_Off", location + Vector3.back * 3f, camera.orthographicSize);
                post.SetValue(data, true);
                var on = Capture(camera, "Post_On", location + Vector3.back * 3f, camera.orthographicSize);
                int changed = off.Zip(on, (a, b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 8).Count(x => x);
                Assert.Greater(changed, Width * Height / 10, "The approved profile should visibly change the same rendered frame.");
                Debug.Log($"Production camera post OFF/ON changed {changed:N0} of {Width * Height:N0} pixels (RGB delta > 8).");
            }
            finally { post.SetValue(data, true); }
        }

        static Color32[] Capture(Camera camera, string name, Vector3 center, float size)
        {
            var old = camera.targetTexture;
            var position = camera.transform.position;
            float zoom = camera.orthographicSize;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Width, Height, 24);
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = size;
                camera.transform.position = center + Vector3.up * .7f - camera.transform.forward * 31f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                Directory.CreateDirectory(Evidence);
                File.WriteAllBytes(Path.Combine(Evidence, name + "_Seed101.png"), image.EncodeToPNG());
                return image.GetPixels32();
            }
            finally
            {
                camera.targetTexture = old;
                camera.transform.position = position;
                camera.orthographicSize = zoom;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
