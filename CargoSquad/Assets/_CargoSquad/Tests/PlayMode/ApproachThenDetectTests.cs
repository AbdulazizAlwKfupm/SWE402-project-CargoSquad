#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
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
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// Monster AI Task 0: spawned monsters walk once to a fixed encounter area, then rely on their own senses.
    public sealed class ApproachThenDetectTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);
        static bool Call(object o, string method) => (bool)o.GetType().GetMethod(method, Any).Invoke(o, null);
        static float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

        [UnityTest]
        public IEnumerator SpawnedMonstersApproachAFixedAreaThenDetectNormally()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Approach-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession(); DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity", new LoadSceneParameters(LoadSceneMode.Single));
                yield return null; yield return null;
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();

                // 9. Pacing and spawn data are untouched.
                Assert.That(Get<float>(director, "spawnInterval"), Is.EqualTo(9f)); Assert.That(Get<int>(director, "maximumAlive"), Is.EqualTo(6));
                Assert.That(Get<int>(director, "difficultyAliveCap"), Is.EqualTo(12)); Assert.That(Get<float>(director, "difficultyPerMinute"), Is.EqualTo(.2f));
                Assert.That(director.Entries.Select(e => e.weight), Is.EqualTo(new[] { 3f, 1f, 2f }));
                Assert.That(director.Entries.Select(e => e.maximumAlive), Is.EqualTo(new[] { 4, 2, 3 }));
                foreach (var e in director.Entries) { e.weight = 0; e.unlockAfterSeconds = 0; }

                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Navy); selection.StartSelectedCharacter();
                yield return null; yield return null;
                var actor = selection.ActiveVisual.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>(); var weapon = actor.GetComponent<PlayerWeapon>(); var hp = actor.GetComponent<Health>();
                var ground = Get<BoxCollider>(director, "ground").bounds;
                void Place(Vector3 at) { body.position = at; body.transform.position = at; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
                IEnumerator Wait(float seconds, Func<bool> until = null)
                {
                    float end = Time.time + seconds;
                    while (Time.time < end && (until == null || !until())) { yield return null; if (hp.Current < 70f) hp.Restore(hp.Maximum); }
                }
                // A navmesh spot for the survivor that satisfies a test, searched around a centre.
                bool Spot(Vector3 centre, float min, float max, Func<bool> ok, out Vector3 found)
                {
                    var rng = new System.Random(7);
                    for (int i = 0; i < 600; i++)
                    {
                        double a = rng.NextDouble() * Math.PI * 2, r = min + rng.NextDouble() * (max - min);
                        var p = centre + new Vector3((float)Math.Cos(a), 0, (float)Math.Sin(a)) * (float)r;
                        if (!ground.Contains(new Vector3(p.x, ground.center.y, p.z)) || !NavMesh.SamplePosition(p, out var hit, 1f, NavMesh.AllAreas)) continue;
                        Place(hit.position + Vector3.up * .05f);
                        if (ok()) { found = hit.position + Vector3.up * .05f; return true; }
                    }
                    found = default; return false;
                }
                IEnumerator Spawn(Type ai, Action<GameObject> done)
                {
                    var entry = director.Entries.First(e => e.prefab && e.prefab.GetComponent(ai)); entry.weight = 1;
                    bool spawned = false;
                    for (int i = 0; i < 25 && !spawned; i++) { spawned = director.TrySpawnOne(); if (!spawned) yield return null; }
                    entry.weight = 0; Assert.IsTrue(spawned, ai.Name + " spawned"); done(director.ActiveEnemies.Last());
                }
                void Kill(GameObject monster) { var h = monster.GetComponent<Health>(); h.ApplyDamage(h.Maximum * 10f); }

                // ---------- Wolf ----------
                Vector3 spawnTimeSurvivor = actor.transform.position;
                GameObject wolfObject = null; yield return Spawn(typeof(MutatedWolfAI), g => wolfObject = g);
                var wolf = wolfObject.GetComponent<MutatedWolfAI>();
                Assert.That(Get<float>(wolf, "detectionRange"), Is.EqualTo(8f)); Assert.That(Get<float>(wolf, "chaseSpeed"), Is.EqualTo(4.5f));
                Assert.That(Get<float>(wolf, "biteDamage"), Is.EqualTo(15f)); Assert.That(Get<float>(wolf, "maximumStunDuration"), Is.EqualTo(3f));
                yield return null; yield return null;
                Vector3 area = wolf.LastKnownPosition;
                Assert.That(wolf.State, Is.EqualTo(WolfState.Investigate), "wolf walks toward its encounter area");
                Assert.That(Flat(area, spawnTimeSurvivor), Is.LessThanOrEqualTo(6f), "area is near where the survivor stood at spawn");
                // 1 & 7. Survivor moves far away, out of sight: the wolf keeps the fixed spawn-time area (no 1.5 s live updates).
                Assert.IsTrue(Spot(wolf.transform.position, 25f, 40f, () => Flat(actor.transform.position, area) > 20f && !Call(wolf, "CanSeeTarget"), out var far), "far hiding spot");
                yield return Wait(4f);
                Assert.That(wolf.LastKnownPosition, Is.EqualTo(area), "no live position updates"); Assert.That(wolf.State, Is.Not.EqualTo(WolfState.Chase));
                Assert.That(Flat(wolf.transform.position, actor.transform.position), Is.GreaterThan(8f));
                // 3. A real gunshot is heard: the wolf investigates the shot's origin, which stays fixed after the survivor leaves.
                Assert.IsTrue(Spot(wolf.transform.position, 10f, 18f, () => !Call(wolf, "CanSeeTarget"), out var shotSpot), "gunshot spot");
                weapon.RestoreAmmo(10, 10); yield return null;
                Assert.IsTrue(weapon.TryFire(), "accepted shot"); Vector3 shotOrigin = wolf.LastKnownPosition;
                Assert.That(Flat(shotOrigin, shotSpot), Is.LessThan(2f), "investigates the gunshot origin"); Assert.That(wolf.State, Is.EqualTo(WolfState.Investigate));
                Place(far); yield return Wait(1f);
                Assert.That(wolf.LastKnownPosition, Is.EqualTo(shotOrigin), "shot origin is not updated to follow the survivor");
                // 2 & 8. Normal sight detection within 8 m, then a bite.
                Assert.IsTrue(Spot(wolf.transform.position, 3f, 6f, () => Call(wolf, "CanSeeTarget"), out _), "visible spot near wolf");
                yield return Wait(1f, () => wolf.State is WolfState.Chase or WolfState.Attack);
                Assert.IsTrue(wolf.State is WolfState.Chase or WolfState.Attack, "wolf detects by sight");
                yield return Wait(6f, () => wolf.State == WolfState.Attack); Assert.That(wolf.State, Is.EqualTo(WolfState.Attack), "wolf bites");
                Kill(wolfObject); yield return null;

                // ---------- Armored Creature ----------
                spawnTimeSurvivor = actor.transform.position;
                GameObject armoredObject = null; yield return Spawn(typeof(ArmoredCreatureAI), g => armoredObject = g);
                var armored = armoredObject.GetComponent<ArmoredCreatureAI>();
                Assert.That(Get<float>(armored, "detectionRange"), Is.EqualTo(5.5f).Within(.001f)); Assert.That(Get<float>(armored, "smashDamage"), Is.EqualTo(40f));
                Vector3 guard = Get<Vector3>(armored, "guardPoint");
                Assert.That(Flat(guard, spawnTimeSurvivor), Is.LessThanOrEqualTo(6f), "guards near the spawn-time survivor spot");
                // 4. Unlimited range is gone: far away, the creature does not charge and its guard point stays fixed.
                Assert.IsTrue(Spot(armoredObject.transform.position, 16f, 30f, () => true, out _), "far spot");
                yield return Wait(2f);
                Assert.That(armored.State, Is.Not.EqualTo(ArmoredState.Charge)); Assert.That(Get<Vector3>(armored, "guardPoint"), Is.EqualTo(guard));
                // 4. Through walls: within range but blocked sight does not trigger pursuit (checked when such a spot exists).
                bool walled = Spot(armoredObject.transform.position, 2.6f, 5.3f, () => !Call(armored, "SeesSurvivor"), out _);
                if (walled) { bool saw = false; yield return Wait(1f, () => { saw |= Call(armored, "SeesSurvivor"); return false; });
                    if (!saw) Assert.That(armored.State, Is.Not.EqualTo(ArmoredState.Charge), "no detection through walls"); }
                else Debug.Log("[Approach] No walled spot within 5.5 m of this armored spawn; wall check skipped.");
                // 5 & 8. Legitimate detection: charge, attack, then stun and recover.
                Assert.IsTrue(Spot(armoredObject.transform.position, 3f, 5f, () => Call(armored, "SeesSurvivor"), out _), "visible spot near armored");
                yield return Wait(8f, () => armored.State is ArmoredState.HeavySwipe or ArmoredState.GroundSmash);
                Assert.IsTrue(armored.State is ArmoredState.HeavySwipe or ArmoredState.GroundSmash, "armored attacks after detection");
                yield return Wait(3f, () => armored.State is not (ArmoredState.HeavySwipe or ArmoredState.GroundSmash));
                Assert.IsTrue(armored.TryStun(3f)); Assert.That(armored.State, Is.EqualTo(ArmoredState.Stunned));
                yield return Wait(3.6f); Assert.That(armored.State, Is.Not.EqualTo(ArmoredState.Stunned), "recovers from stun");
                Kill(armoredObject); yield return null;

                // ---------- Acid Spitter ----------
                spawnTimeSurvivor = actor.transform.position;
                GameObject spitterObject = null; yield return Spawn(typeof(AcidSpitterAI), g => spitterObject = g);
                var spitter = spitterObject.GetComponent<AcidSpitterAI>();
                Assert.That(Get<float>(spitter, "detectionRange"), Is.EqualTo(13f)); Assert.That(Get<float>(spitter, "spitDamage"), Is.EqualTo(14f));
                Vector3 spitterHome = Get<Vector3>(spitter, "home");
                Assert.That(Flat(spitterHome, spawnTimeSurvivor), Is.LessThanOrEqualTo(6f));
                // 6 & 7. No forced pursuit: survivor far and out of sight, the Spitter never runs at them.
                Assert.IsTrue(Spot(spitterObject.transform.position, 20f, 40f, () => Flat(actor.transform.position, spitterHome) > 16f && !Call(spitter, "CanSee"), out _), "far hidden spot");
                bool ran = false; yield return Wait(3f, () => { ran |= spitter.State == SpitterState.Run; return false; });
                Assert.IsFalse(ran, "spitter does not chase an undetected survivor"); Assert.That(Get<Vector3>(spitter, "home"), Is.EqualTo(spitterHome));
                // 8. Genuine detection inside its range still produces a spit.
                int spits = 0; spitter.SpitLaunched += () => spits++;
                Assert.IsTrue(Spot(spitterObject.transform.position, 4.5f, 6.5f, () => Call(spitter, "CanSee"), out _), "visible spot near spitter");
                yield return Wait(6f, () => spits > 0); Assert.That(spits, Is.GreaterThan(0), "spitter attacks after detection");
                Assert.IsTrue(spitter.TryStun(3f)); yield return Wait(3.6f); Assert.That(spitter.State, Is.Not.EqualTo(SpitterState.Stunned), "spitter recovers");
            }
            finally { Time.captureFramerate = previousRate; BunkerRepository.FilePathOverride = previousSave; }
        }
    }
}
#endif
