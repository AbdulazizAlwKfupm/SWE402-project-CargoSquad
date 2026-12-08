#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    public sealed class MonsterDamageVfxTests
    {
        [UnityTest]
        public IEnumerator Seed101DamageAndDeathFeedbackForAllThreeMonsters()
        {
            int oldRate = Time.captureFramerate;
            float oldScale = Time.timeScale;
            try
            {
                Time.captureFramerate = 60;
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode(
                    "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                MissionResultTestSupport.KeepSimulationRunning();
                yield return null;
                Assert.AreEqual(101, Object.FindFirstObjectByType<SeededMapGenerator>().Plan.Seed);
                Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
                yield return null;
                yield return Check(Object.FindFirstObjectByType<MutatedWolfAI>(), "Wolf", GetBurst<WolfDeathBurst>,
                    "Mutated Mist", 4, "Crimson Burst");
                yield return Check(Object.FindFirstObjectByType<ArmoredCreatureAI>(), "Armored", GetBurst<ArmoredDeathBurst>,
                    "Heavy Collapse Dust", 3, "Metallic Sparks");
                yield return Check(Object.FindFirstObjectByType<AcidSpitterAI>(), "Spitter", GetBurst<SpitterDeathBurst>,
                    "Toxic Vapor", 3, "Reservoir Rupture");
            }
            finally
            {
                Time.captureFramerate = oldRate;
                Time.timeScale = oldScale;
            }
        }

        static Component[] GetBurst<T>() where T : Component =>
            Object.FindObjectsByType<T>(FindObjectsSortMode.None);

        internal static IEnumerator Check(Component enemy, string name, Func<Component[]> deathBursts, string secondary,
            int expectedSystems, string primary)
        {
            Assert.IsNotNull(enemy);
            if (name != "Spitter")
            {
                var agent = enemy.GetComponent<NavMeshAgent>();
                var anchors = name == "Wolf"
                    ? new[] { new Vector3(-4f, 0f, -7f), new Vector3(-9f, 0f, -8f), new Vector3(0f, 0f, -6f) }
                    : new[] { new Vector3(5f, 0f, -7f), new Vector3(9f, 0f, -6f), new Vector3(2f, 0f, -8f) };
                foreach (var anchor in anchors)
                {
                    if (!NavMesh.SamplePosition(anchor, out var sample, .55f, agent.areaMask)) continue;
                    Vector3 focus = sample.position + Vector3.up;
                    if (Physics.OverlapBox(focus, new Vector3(1.8f, .75f, 1.65f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                        .Any(collider => !collider.transform.IsChildOf(enemy.transform))) continue;
                    Assert.IsTrue(agent.Warp(sample.position));
                    enemy.transform.rotation = Quaternion.LookRotation(Vector3.right);
                    Physics.SyncTransforms();
                    break;
                }
            }
            var health = enemy.GetComponent<Health>();
            var skin = enemy.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsNotNull(skin);
            Assert.AreEqual(1, enemy.GetComponents<EnemyDamageFeedback>().Length);
            Assert.AreEqual(0, deathBursts().Length);
            var originals = skin.sharedMaterials;
            var hitCollider = enemy.GetComponent<Collider>();
            Vector3 center = hitCollider.bounds.center;
            Assert.IsTrue(hitCollider.Raycast(new Ray(center + Vector3.right * 2f, Vector3.left), out var hit, 3f));
            int damageEvents = 0, deaths = 0;
            health.Damaged += (_, _) => damageEvents++;
            health.Died += () => deaths++;

            float initial = health.Current;
            health.ApplyDamage(4f, hit.point, hit.normal);
            Assert.AreEqual(initial - 4f, health.Current);
            Assert.AreEqual(1, damageEvents);
            Assert.AreEqual(0, deaths);
            Assert.AreEqual("CargoSquad/Enemy Hit Flash", skin.sharedMaterial.shader.name);
            Assert.AreEqual(1, enemy.GetComponents<EnemyHitFlash>().Length);
            var pooled = enemy.GetComponentsInChildren<EnemyDamageBurst>().Single();
            var hitParticles = pooled.GetComponentsInChildren<ParticleSystem>();
            Assert.AreEqual(2, hitParticles.Length);
            var particles = new ParticleSystem.Particle[40];
            foreach (var system in hitParticles)
            {
                int count = system.GetParticles(particles);
                Assert.That(count, Is.InRange(1, 10));
                Assert.Less(Vector3.Distance(hit.point + hit.normal * .045f, particles[0].position), .007f,
                    name + " nonlethal impact should use the damage contact");
                Assert.IsTrue(system.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.isSupported);
            }
            yield return new WaitForSecondsRealtime(.17f);
            CollectionAssert.AreEqual(originals, skin.sharedMaterials);
            health.ApplyDamage(3f, hit.point, hit.normal);
            Assert.AreSame(pooled, enemy.GetComponentsInChildren<EnemyDamageBurst>().Single(), "Hit burst should be reused");
            yield return new WaitForSecondsRealtime(.17f);

            health.ApplyDamage(health.Maximum, hit.point, hit.normal);
            health.ApplyDamage(10f, hit.point, hit.normal);
            Assert.IsTrue(health.IsDead);
            Assert.AreEqual(3, damageEvents);
            Assert.AreEqual(1, deaths);
            var burst = deathBursts().Single();
            var systems = burst.GetComponentsInChildren<ParticleSystem>().ToDictionary(p => p.name);
            Assert.AreEqual(expectedSystems, systems.Count);
            Assert.IsTrue(systems.Values.All(p => p.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.isSupported));
            Assert.Greater(systems[primary].particleCount, 0);
            Assert.AreEqual(0, systems[secondary].particleCount);
            Assert.IsEmpty(burst.GetComponentsInChildren<Collider>());

            if (name == "Spitter")
            {
                yield return new WaitForSecondsRealtime(.10f);
                Capture(name, burst.transform.position);
            }
            yield return Await(() => systems[secondary].particleCount > 0, name + " animated collapse phase");
            if (name == "Armored")
            {
                var ring = burst.GetComponentsInChildren<SmashGroundShape>().Single();
                Assert.AreEqual("Collapse pressure ring", ring.name);
            }
            if (name != "Spitter")
            {
                yield return new WaitForSecondsRealtime(.09f);
                Capture(name, burst.transform.position);
            }
            yield return Await(() => !burst, name + " death VFX cleanup");
            Assert.AreEqual(0, deathBursts().Length);
            Assert.IsTrue(hitParticles.All(system => !system || system.particleCount == 0));
            Debug.Log(name + ": two hits reused one contact emitter; one death fired its timed phases and cleaned up.");
        }

        static IEnumerator Await(Func<bool> condition, string label)
        {
            float deadline = Time.realtimeSinceStartup + 7f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), label);
        }

        static void Capture(string name, Vector3 center)
        {
            if (!File.Exists("Temp/CharacterArt/monster-death-record")) return;
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            float size = camera.orthographicSize;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = 2.5f;
                camera.transform.rotation = Quaternion.Euler(45f, name == "Wolf" ? -18f : 0f, 0f);
                camera.transform.position = center + Vector3.up * .55f - camera.transform.forward * 21f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/Characters/Reviews/MonsterDeath");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + "_Death_45.png"), image.EncodeToPNG());
            }
            finally
            {
                camera.orthographicSize = size;
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
