#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Combat;
using CargoSquad.Player;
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
    public sealed class MonsterAttackVfxTests
    {
        const string Root = "Assets/_CargoSquad/Scenes/";

        [UnityTest]
        public IEnumerator ThreeMonstersEmitOnlyOnTheirAttackCues()
        {
            int oldRate = Time.captureFramerate;
            float oldScale = Time.timeScale;
            try
            {
                Time.captureFramerate = 60;
                yield return Wolf();
                yield return Armored();
                yield return Spitter();
            }
            finally
            {
                Time.captureFramerate = oldRate;
                Time.timeScale = oldScale;
            }
        }

        [UnityTest]
        public IEnumerator Seed101WolfBitePresentation()
        {
            int oldRate = Time.captureFramerate;
            float oldScale = Time.timeScale;
            try
            {
                Time.captureFramerate = 60;
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                Load("Main/IndustrialExpansionLargePrototype");
                yield return null;
                MissionResultTestSupport.KeepSimulationRunning();
                yield return null;
                Assert.AreEqual(101, Object.FindFirstObjectByType<SeededMapGenerator>().Plan.Seed);
                Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
                var wolf = Object.FindFirstObjectByType<MutatedWolfAI>();
                var player = Object.FindFirstObjectByType<PlayerController>();
                var body = player.GetComponent<Rigidbody>();
                var health = player.GetComponent<Health>();
                var capsule = player.GetComponent<CapsuleCollider>();
                var agent = wolf.GetComponent<NavMeshAgent>();
                var graphics = wolf.GetComponentInChildren<Animator>().transform;
                var rest = graphics.localPosition;
                var jaw = wolf.GetComponentsInChildren<Transform>().Single(t => t.name == "Jaw");
                Assert.AreEqual(1, wolf.GetComponents<MonsterAttackEffects>().Length);

                Vector3 start = default, axis = default;
                foreach (var point in new[] { new Vector3(0f, 0f, -8f), new Vector3(0f, 0f, -5f),
                    new Vector3(-9f, 0f, -5f), new Vector3(8f, 0f, 6f) })
                {
                    if (!NavMesh.SamplePosition(point, out var nav, .45f, agent.areaMask)) continue;
                    foreach (var bearing in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                    {
                        if (NavMesh.Raycast(nav.position, nav.position + bearing * 3.9f, out _, agent.areaMask)) continue;
                        if (Physics.Linecast(nav.position + Vector3.up * .80f,
                            nav.position + bearing * 3.9f + Vector3.up * .80f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        start = nav.position;
                        axis = bearing;
                        break;
                    }
                    if (axis.sqrMagnitude > 0f) break;
                }
                Assert.Greater(axis.sqrMagnitude, 0f, "Expected clear test ground in seed 101");
                Assert.IsTrue(agent.Warp(start));
                wolf.transform.rotation = Quaternion.LookRotation(axis);
                Move(body, start + axis * 1.46f + Vector3.up);
                int contacts = 0;
                wolf.BiteContact += () => contacts++;
                float full = health.Current;

                yield return Await(() => wolf.State == WolfState.Attack, "Wolf first windup");
                Move(body, start + axis * 3.8f + Vector3.up);
                yield return Await(() => contacts == 1, "Miss impact frame");
                Assert.AreEqual(full, health.Current);
                Assert.IsNull(wolf.transform.Find("Infected bite flecks"));
                yield return Await(() => wolf.State != WolfState.Attack, "Miss recovery");

                Assert.IsTrue(agent.Warp(start));
                wolf.transform.rotation = Quaternion.LookRotation(axis);
                Move(body, start + axis * .98f + Vector3.up);
                yield return Await(() => wolf.State == WolfState.Attack, "Close-range windup");
                Vector3 attackRoot = wolf.transform.position;
                yield return Await(() => health.Current < full, "Confirmed close-range bite");
                yield return null;
                Assert.AreEqual(2, contacts);
                Assert.AreEqual(full - wolf.BiteDamage, health.Current);
                Assert.That(Vector3.Distance(wolf.transform.position, attackRoot), Is.LessThan(.08f));
                Assert.Greater(Vector3.Distance(rest, graphics.localPosition), .02f, "Visual-only spacing should engage at close range.");
                Vector3 capsuleCenter = capsule.bounds.center;
                Assert.IsTrue(capsule.Raycast(new Ray(capsuleCenter - axis * 2f, axis), out var face, 2.1f));
                float intrusion = Vector3.Dot(jaw.position - face.point, axis);
                Assert.LessOrEqual(intrusion, .055f, "Jaw should remain near the front surface of the survivor.");
                int ActiveSlashes() => wolf.GetComponentsInChildren<LineRenderer>().Count(line =>
                    line.enabled && line.name.StartsWith("Confirmed bite slash", StringComparison.Ordinal));
                Assert.AreEqual(3, ActiveSlashes());
                Assert.AreEqual(1, wolf.GetComponentsInChildren<ParticleSystem>()
                    .Count(system => system.name == "Infected bite flecks"));

                // Wait out the survivor's existing hit tint so the screenshots show the mouth and slashes clearly.
                yield return new WaitForSeconds(.135f);
                Vector3 focus = (wolf.transform.position + capsuleCenter) * .5f;
                Vector3 side = Vector3.Cross(Vector3.up, axis);
                Capture("Wolf_Bite_Refined_45", focus, 1.8f, side - axis * .35f);
                Capture("Wolf_Bite_Spacing_45", focus, 1.55f, -side - axis * .18f);
                yield return new WaitForSeconds(.065f);
                Assert.AreEqual(3, ActiveSlashes(), "Slash should still be readable after the old lifetime.");
                yield return new WaitForSeconds(.14f);
                Assert.AreEqual(0, ActiveSlashes());
                Debug.Log($"Seed 101 wolf: one miss, one hit, 3 slashes; jaw intrusion {intrusion:F3} m; locomotion root held.");
            }
            finally
            {
                Time.captureFramerate = oldRate;
                Time.timeScale = oldScale;
            }
        }

        static IEnumerator Wolf()
        {
            Load("Main/IndustrialDistrict");
            yield return null;
            MissionResultTestSupport.KeepSimulationRunning();
            yield return null;
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            var wolf = Object.FindFirstObjectByType<MutatedWolfAI>();
            Assert.IsNotNull(wolf.GetComponent<MonsterAttackEffects>());
            var player = Object.FindFirstObjectByType<PlayerController>();
            var body = player.GetComponent<Rigidbody>();
            var health = player.GetComponent<Health>();
            Assert.IsTrue(wolf.GetComponent<NavMeshAgent>().Warp(new Vector3(7f, 0f, -7f)));
            Move(body, new Vector3(4.5f, 1f, -7f));
            int contacts = 0;
            wolf.BiteContact += () => contacts++;
            float full = health.Current;
            yield return Await(() => wolf.State == WolfState.Attack, "Wolf windup");
            Move(body, new Vector3(1f, 1f, -7f));
            yield return Await(() => contacts == 1, "Wolf miss impact frame");
            Assert.AreEqual(full, health.Current);
            Assert.IsNull(wolf.transform.Find("Infected bite flecks"));
            Move(body, new Vector3(5.6f, 1f, -7f));
            yield return Await(() => health.Current < full, "Wolf confirmed bite");
            yield return null;
            Assert.AreEqual(2, contacts);
            Assert.AreEqual(full - wolf.BiteDamage, health.Current);
            Vector3 jaw = wolf.GetComponentsInChildren<Transform>().Single(t => t.name == "Jaw").position;
            var flecks = wolf.transform.Find("Infected bite flecks").GetComponent<ParticleSystem>();
            Assert.That(flecks.particleCount, Is.InRange(1, 5));
            var slashes = wolf.GetComponentsInChildren<LineRenderer>()
                .Where(r => r.enabled && r.name.StartsWith("Confirmed bite slash", StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(3, slashes.Length);
            Vector3 center = slashes[1].GetPosition(2);
            Assert.Less(Vector3.Distance(center, player.GetComponent<CapsuleCollider>().ClosestPoint(jaw)), .45f);
            Vector3 flank = Vector3.Cross(Vector3.up, wolf.transform.forward);
            Capture("Wolf_Bite_45", (wolf.transform.position + player.transform.position) * .5f, 1.95f,
                flank - wolf.transform.forward * .48f);
            Debug.Log("Wolf miss emitted no contact effect. The confirmed hit emitted three slashes and one fleck burst near the survivor collider.");
        }

        static IEnumerator Armored()
        {
            Load("Preview/Enemies/ArmoredCreatureReview");
            yield return null;
            var creature = Object.FindFirstObjectByType<ArmoredCreatureAI>();
            Assert.IsNotNull(creature.GetComponent<MonsterAttackEffects>());
            Assert.AreEqual(1, creature.GetComponents<GroundSmashFeedback>().Length);
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            int swipe = 0, smash = 0;
            creature.SwipeContact += () => swipe++;
            creature.GroundSmashContact += () => smash++;
            yield return Await(() => swipe == 1, "Armored swipe contact");
            yield return null;
            var curves = creature.GetComponentsInChildren<LineRenderer>()
                .Where(r => r.enabled && r.name.StartsWith("Heavy swipe arc", StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(2, curves.Length);
            var center = curves[0].GetPosition(7);
            Vector3 outward = Vector3.ProjectOnPlane(center - creature.transform.position, Vector3.up);
            Assert.That(outward.magnitude, Is.EqualTo(1.43f).Within(.05f));
            Assert.Greater(Vector3.Dot(outward, creature.transform.forward), .40f);
            Capture("Armored_Swipe_45", creature.transform.position + creature.transform.forward * .55f, 2.15f);
            yield return Await(() => creature.GetComponentInChildren<SmashGroundShape>(), "Armored warning");
            yield return Await(() => smash == 1, "Armored smash contact");
            var impact = Object.FindObjectsByType<GroundSmashBurst>(FindObjectsSortMode.None).Single();
            Assert.IsNull(creature.GetComponentInChildren<SmashGroundShape>());
            Vector3 expected = creature.transform.position + creature.transform.forward * .95f + Vector3.up * .035f;
            Assert.Less(Vector3.Distance(expected, impact.transform.position), .08f);
            Assert.That(impact.GetComponentsInChildren<ParticleSystem>().Sum(p => p.particleCount), Is.InRange(2, 17));
            Debug.Log("Armored swipe used one two-strip sweep. The original warning changed to one smash ring, dust and debris at the impact.");
        }

        static IEnumerator Spitter()
        {
            Load("Preview/Enemies/SpitterReview");
            yield return null;
            var spitter = Object.FindFirstObjectByType<AcidSpitterAI>();
            Assert.IsNotNull(spitter.GetComponent<MonsterAttackEffects>());
            var player = Object.FindFirstObjectByType<PlayerController>();
            var health = player.GetComponent<Health>();
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            int launches = 0;
            spitter.SpitLaunched += () => launches++;
            yield return Await(() => spitter.State == SpitterState.SpitAttack, "Spitter windup");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Vector3 wallPoint = Vector3.Lerp(spitter.transform.position, player.transform.position, .69f);
            wall.transform.position = new Vector3(wallPoint.x, 1.25f, wallPoint.z);
            wall.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.transform.position - spitter.transform.position, Vector3.up));
            wall.transform.localScale = new Vector3(2.8f, 2.5f, .25f);
            Physics.SyncTransforms();
            float full = health.Current;
            yield return Await(() => launches == 1, "Spitter launch notification");
            var glob = Object.FindObjectsByType<AcidGlob>(FindObjectsSortMode.None).Single();
            var mouth = spitter.transform.Find("Acid mouth droplets").GetComponent<ParticleSystem>();
            var particles = new ParticleSystem.Particle[12];
            int count = mouth.GetParticles(particles);
            Assert.AreEqual(5, count);
            Assert.Less(Vector3.Distance(particles[0].position, glob.transform.position), .27f);
            Vector3 launch = glob.transform.position;
            var trail = glob.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "Trailing Droplets");
            yield return Await(() => !glob || trail.particleCount > 0, "Projectile trail emission");
            Assert.IsTrue(glob);
            Assert.Greater(Vector3.Distance(glob.transform.position, launch), .08f);
            Assert.Greater(trail.particleCount, 0);
            yield return Await(() => !glob, "Acid impact on cover");
            var splash = Object.FindObjectsByType<AcidImpactSplash>(FindObjectsSortMode.None).Single();
            var stain = splash.transform.Find("Temporary acid stain");
            Assert.IsNotNull(stain);
            Assert.IsNull(stain.GetComponent<Collider>());
            Assert.Less(Vector3.Distance(wall.GetComponent<BoxCollider>().ClosestPoint(stain.position), stain.position), .06f);
            Assert.AreEqual(full, health.Current);
            Capture("Spitter_Acid_45", (spitter.transform.position + splash.transform.position) * .5f, 2.55f,
                spitter.transform.position - splash.transform.position + wall.transform.right * 2.2f);
            yield return Await(() => !stain, "Acid stain cleanup");
            Debug.Log("Spitter emitted one mouth burst and a trail on its moving acid glob. Cover caught the projectile and its visual stain expired.");
        }

        static void Load(string path) => EditorSceneManager.LoadSceneInPlayMode(Root + path + ".unity",
            new LoadSceneParameters(LoadSceneMode.Single));

        static void Move(Rigidbody body, Vector3 position)
        {
            body.position = position;
            body.transform.position = position;
            Physics.SyncTransforms();
        }

        static IEnumerator Await(Func<bool> condition, string label)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(condition(), label);
        }

        static void Capture(string name, Vector3 center, float size, Vector3 viewFrom = default)
        {
            if (!File.Exists("Temp/CharacterArt/monster-attack-record")) return;
            var camera = Camera.main;
            Assert.IsNotNull(camera);
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            float oldSize = camera.orthographicSize;
            bool orthographic = camera.orthographic;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographic = true;
                camera.orthographicSize = size;
                Vector3 bearing = Vector3.ProjectOnPlane(viewFrom, Vector3.up);
                float yaw = bearing.sqrMagnitude > .001f ? Mathf.Atan2(-bearing.x, -bearing.z) * Mathf.Rad2Deg : 0f;
                camera.transform.rotation = Quaternion.Euler(45f, yaw, 0f);
                camera.transform.position = new Vector3(center.x, .70f, center.z) - camera.transform.forward * 8f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/Characters/Reviews/MonsterAttacks");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                camera.orthographic = orthographic;
                camera.orthographicSize = oldSize;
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
