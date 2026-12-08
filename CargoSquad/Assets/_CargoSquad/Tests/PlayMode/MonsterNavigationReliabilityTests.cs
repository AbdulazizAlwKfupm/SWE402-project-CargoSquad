#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Monster AI Task 5: partial/unreachable paths, stuck recovery, and monster-aware line of sight.
    /// Unreachable goals are made with a runtime-built carved pen (test-only geometry; the baked map is untouched).
    public sealed class MonsterNavigationReliabilityTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);
        static bool Call(object o, string method) => (bool)o.GetType().GetMethod(method, Any).Invoke(o, null);
        static float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
        const string Review = "../ArtSource/Enemies/MonsterReliabilityReview/";

        [UnityTest]
        public IEnumerator MonstersHandleUnreachableGoalsStuckPathsAndMonsterSightlines()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var built = new List<GameObject>();
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "NavReliability-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession(); DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity", new LoadSceneParameters(LoadSceneMode.Single));
                yield return null; yield return null;
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                foreach (var e in director.Entries) { e.weight = 0; e.unlockAfterSeconds = 0; }
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Navy); selection.StartSelectedCharacter();
                yield return null; yield return null;
                var actor = selection.ActiveVisual.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>(); var hp = actor.GetComponent<Health>();
                var camera = Camera.main; var ground = Get<BoxCollider>(director, "ground").bounds;

                void Place(Vector3 at) { body.position = at; body.transform.position = at; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
                Action watch = null;
                IEnumerator Wait(float seconds, Func<bool> until = null)
                {
                    float end = Time.time + seconds;
                    while (Time.time < end && (until == null || !until())) { yield return null; watch?.Invoke(); if (hp.Current < 60f) hp.Restore(hp.Maximum); }
                }
                bool OnMesh(Vector3 p, out Vector3 at, float r = .4f) { bool ok = NavMesh.SamplePosition(p, out var h, r, NavMesh.AllAreas); at = h.position; return ok; }
                bool Open(Vector3 c, float r)
                {
                    for (int k = 0; k < 16; k++) if (NavMesh.Raycast(c, c + Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward * r, out _, NavMesh.AllAreas)) return false;
                    return true;
                }
                Vector3 FindOpen(float r, int seed, Func<Vector3, bool> extra = null)
                {
                    var rng = new System.Random(seed); Vector3 centre = actor.transform.position;
                    for (int i = 0; i < 8000; i++)
                    {
                        var c = centre + new Vector3((float)(rng.NextDouble() * 90 - 45), 0, (float)(rng.NextDouble() * 90 - 45));
                        if (!ground.Contains(new Vector3(c.x, ground.center.y, c.z)) || !OnMesh(c, out var s, 1.5f)) continue;
                        if (Open(s, r) && (extra == null || extra(s))) return s;
                    }
                    Assert.Fail("no open area of radius " + r); return default;
                }
                GameObject Block(Vector3 at, Vector3 size, bool carve = true, bool visible = true)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = "TestPen"; built.Add(go);
                    go.transform.position = at + Vector3.up * size.y * .5f; go.transform.localScale = size;
                    if (!visible) go.GetComponent<Renderer>().enabled = false;
                    var ob = go.AddComponent<NavMeshObstacle>(); ob.shape = NavMeshObstacleShape.Box; ob.size = Vector3.one; ob.carving = carve; ob.carveOnlyStationary = false;
                    return go;
                }
                // A closed square pen: its interior becomes a disconnected navmesh island (partial paths only).
                void Pen(Vector3 c, float half, float height)
                {
                    float t = .5f, len = half * 2 + t;
                    Block(c + Vector3.forward * half, new Vector3(len, height, t)); Block(c - Vector3.forward * half, new Vector3(len, height, t));
                    Block(c + Vector3.right * half, new Vector3(t, height, len)); Block(c - Vector3.right * half, new Vector3(t, height, len));
                }
                GameObject focusA = null, focusB = null;
                IEnumerator Record(string name, int frames, Action perFrame = null)
                {
                    var target = RenderTexture.GetTemporary(480, 360, 24); var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
                    string folder = Path.GetFullPath(Review + name); if (Directory.Exists(folder)) Directory.Delete(folder, true); Directory.CreateDirectory(folder);
                    try
                    {
                        for (int i = 0; i < frames; i++)
                        {
                            yield return new WaitForEndOfFrame(); perFrame?.Invoke(); watch?.Invoke(); if (hp.Current < 60f) hp.Restore(hp.Maximum);
                            if (i % 2 != 0) continue;
                            var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
                            var oldPos = camera.transform.position; var oldRot = camera.transform.rotation; float oldSize = camera.orthographicSize;
                            try
                            {
                                Vector3 focus = body.position; int n = 1;
                                if (focusA) { focus += focusA.transform.position; n++; }
                                if (focusB) { focus += focusB.transform.position; n++; }
                                focus /= n;
                                camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                                camera.transform.position = focus + Vector3.up * .6f - camera.transform.forward * 30f;
                                var hidden = new List<Renderer>();
                                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                                    if (r.enabled && r.gameObject.name != "TestPen" && r.bounds.min.y > focus.y + 2.2f && Flat(r.bounds.ClosestPoint(focus), focus) < 10f) { r.enabled = false; hidden.Add(r); }
                                camera.orthographicSize = 8.5f; camera.targetTexture = target; camera.Render();
                                foreach (var r in hidden) r.enabled = true;
                                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                                File.WriteAllBytes(Path.Combine(folder, $"{i / 2:D3}.png"), pixels.EncodeToPNG());
                            }
                            finally { camera.targetTexture = oldTarget; camera.transform.SetPositionAndRotation(oldPos, oldRot); camera.orthographicSize = oldSize; RenderTexture.active = oldActive; }
                        }
                    }
                    finally { RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels); }
                }
                IEnumerator Spawn(Type ai, Action<GameObject> done)
                {
                    var entry = director.Entries.First(e => e.prefab && e.prefab.GetComponent(ai)); entry.weight = 1;
                    bool spawned = false;
                    for (int i = 0; i < 25 && !spawned; i++) { spawned = director.TrySpawnOne(); if (!spawned) yield return null; }
                    entry.weight = 0; Assert.IsTrue(spawned, ai.Name + " spawned"); var go = director.ActiveEnemies.Last();
                    yield return null; yield return null; done(go);
                }
                void Put(GameObject go, Vector3 at)
                {
                    go.GetComponent<NavMeshAgent>().Warp(at);
                    go.GetComponent<AcidSpitterAI>()?.ApproachEncounterArea(at);
                    go.GetComponent<ArmoredCreatureAI>()?.ApproachEncounterArea(at);
                    go.GetComponent<MutatedWolfAI>()?.ApproachEncounterArea(at);
                    Physics.SyncTransforms();
                }
                void Kill(GameObject go) { var h = go.GetComponent<Health>(); h.ApplyDamage(h.Maximum * 10f); }

                // ---------- Monsters (director spawns) and unchanged combat/detection values (12) ----------
                GameObject wolfGo = null; yield return Spawn(typeof(MutatedWolfAI), g => wolfGo = g);
                GameObject armoredGo = null; yield return Spawn(typeof(ArmoredCreatureAI), g => armoredGo = g);
                GameObject spitterGo = null; yield return Spawn(typeof(AcidSpitterAI), g => spitterGo = g);
                var wolf = wolfGo.GetComponent<MutatedWolfAI>(); var armored = armoredGo.GetComponent<ArmoredCreatureAI>(); var spitter = spitterGo.GetComponent<AcidSpitterAI>();
                Assert.That(Get<float>(wolf, "detectionRange"), Is.EqualTo(8f)); Assert.That(Get<float>(wolf, "investigateSpeed"), Is.EqualTo(3f));
                Assert.That(Get<float>(wolf, "biteDamage"), Is.EqualTo(15f)); Assert.That(Get<float>(wolf, "chaseSpeed"), Is.EqualTo(4.5f));
                Assert.That(Get<float>(armored, "detectionRange"), Is.EqualTo(5.5f).Within(.001f)); Assert.That(Get<float>(armored, "loseTargetDistance"), Is.EqualTo(9f));
                Assert.That(Get<float>(armored, "lastKnownMemory"), Is.EqualTo(1.5f).Within(.001f)); Assert.That(Get<float>(armored, "swipeDamage"), Is.EqualTo(27.5f));
                Assert.That(Get<float>(armored, "smashDamage"), Is.EqualTo(40f)); Assert.That(Get<float>(armored, "attackRecovery"), Is.EqualTo(.65f).Within(.001f));
                Assert.That(Get<float>(spitter, "detectionRange"), Is.EqualTo(13f)); Assert.That(Get<float>(spitter, "spitDamage"), Is.EqualTo(14f));
                Assert.That(Get<float>(spitter, "spitCooldown"), Is.EqualTo(1.75f)); Assert.That(Get<float>(spitter, "swipeDamage"), Is.EqualTo(11f));
                Assert.That(Get<float>(spitter, "supportRadius"), Is.EqualTo(12f)); Assert.That(Get<float>(spitter, "retreatTrigger"), Is.EqualTo(4f));
                Assert.That(Get<float>(Get<AcidGlob>(spitter, "projectile"), "cargoAcidDamage"), Is.EqualTo(8f));

                // Park everyone out of the way while the first scenario runs.
                Vector3 penC = FindOpen(6f, 5);
                Vector3 park = FindOpen(1.5f, 2, c => Flat(c, penC) > 16f);
                Place(park + Vector3.up * .05f);
                Vector3 parkA = FindOpen(1.5f, 3, c => Flat(c, penC) > 16f && Flat(c, park) > 14f), parkS = FindOpen(1.5f, 4, c => Flat(c, penC) > 16f && Flat(c, park) > 14f && Flat(c, parkA) > 14f);
                Put(armoredGo, parkA); Put(spitterGo, parkS);

                // ================= 1. Wolf: unreachable gunshot inside a closed pen =================
                // (pen centre chosen first below)
                Pen(penC, 1.75f, 2.6f); yield return Wait(.3f);
                var island = new NavMeshPath();
                Vector3 wolfStart = penC + (penC - park).normalized * -5.8f; OnMesh(wolfStart, out wolfStart, 1f);
                Assert.IsTrue(NavMesh.CalculatePath(wolfStart, penC, NavMesh.AllAreas, island) && island.status != NavMeshPathStatus.PathComplete, "pen interior is unreachable");
                Put(wolfGo, wolfStart); yield return Wait(.5f);
                int unreach0 = wolf.UnreachableGoals;
                focusA = wolfGo; Place(park + Vector3.up * .05f);
                var states = new HashSet<WolfState>(); bool falseArrival = false;
                wolf.HearNoise(new GameplayNoise(penC, 30f));
                Assert.That(wolf.State, Is.EqualTo(WolfState.Investigate)); Assert.IsFalse(wolf.GoalReachable, "gunshot flagged unreachable");
                Assert.That(wolf.UnreachableGoals, Is.GreaterThan(unreach0));
                float peak = 0f;
                yield return Record("Monster_Path_Recovery", 480, () =>
                {
                    states.Add(wolf.State); peak = Mathf.Max(peak, wolfGo.GetComponent<NavMeshAgent>().velocity.magnitude);
                    falseArrival |= wolf.State == WolfState.Search && wolf.ReachedInvestigationPoint;
                    // the camera frames the wolf alone
                    body.position = park + Vector3.up * .05f;
                });
                Debug.Log($"[Nav] wolf states {string.Join(",", states)} searchCentre->pen {Flat(wolf.SearchCenter, penC):F2} peak {peak:F2} recoveries {wolf.NavigationRecoveries}");
                Assert.That(peak, Is.InRange(2.7f, 3.3f), "gunshot investigation still at ~3 m/s");
                Assert.IsTrue(states.Contains(WolfState.Search), "searches after getting as close as it can");
                Assert.IsFalse(falseArrival, "never claims to have reached the unreachable gunshot");
                Assert.That(Flat(wolf.SearchCenter, penC), Is.InRange(1.5f, 5f), "searches around the closest reachable point");
                yield return Wait(14f, () => wolf.State is WolfState.Return or WolfState.Idle or WolfState.Patrol);
                Assert.IsTrue(wolf.State is WolfState.Return or WolfState.Idle or WolfState.Patrol, "eventually returns to its encounter area");

                // ================= 2. Wolf: pinned mid-path (stuck) recovers, then falls back =================
                Put(wolfGo, wolfStart); yield return Wait(.3f);
                Vector3 reachable = penC + (wolfStart - penC).normalized * 4.5f + Vector3.Cross(Vector3.up, wolfStart - penC).normalized * 3f; OnMesh(reachable, out reachable, 1.5f);
                wolf.HearNoise(new GameplayNoise(reachable + (reachable - wolfStart).normalized * 6f, 30f));
                Assert.That(wolf.State, Is.EqualTo(WolfState.Investigate));
                var wolfAgent = wolfGo.GetComponent<NavMeshAgent>(); Vector3 pin = wolfGo.transform.position; int rec0 = wolf.NavigationRecoveries;
                yield return Wait(6f, () => { wolfAgent.speed = 0f; wolfAgent.velocity = Vector3.zero; return wolf.State != WolfState.Investigate; });
                Debug.Log($"[Nav] pinned wolf -> {wolf.State}, recoveries {wolf.NavigationRecoveries - rec0}");
                Assert.That(wolf.NavigationRecoveries - rec0, Is.InRange(1, 3), "stuck detected, re-planned, then gave up");
                Assert.That(wolf.State, Is.EqualTo(WolfState.Search), "falls back to searching where it got to");
                // 10. Stun stops recovery: pinned while stunned is not 'stuck'.
                wolf.HearNoise(new GameplayNoise(reachable + (reachable - wolfStart).normalized * 6f, 30f)); yield return null;
                Assert.IsTrue(wolf.TryStun(3f)); rec0 = wolf.NavigationRecoveries;
                yield return Wait(2.8f, () => { wolfAgent.speed = 0f; return false; });
                Assert.That(wolf.NavigationRecoveries, Is.EqualTo(rec0), "no recovery while stunned");
                Put(wolfGo, park + Vector3.forward * 40f); // out of the way

                // ================= 3 & 4. Armored: target lost behind cover, unreachable guard point =================
                Vector3 guard = penC + (wolfStart - penC).normalized * 5f; OnMesh(guard, out guard, 1.5f);
                Put(armoredGo, guard); Place(park + Vector3.up * .05f); yield return Wait(1f);
                Assert.IsTrue(OnMesh(guard + (guard - penC).normalized * 3.5f, out var seenSpot, 1.5f));
                Place(seenSpot + Vector3.up * .05f); yield return Wait(1f, () => armored.Engaged);
                Assert.IsTrue(armored.Engaged, "armored engages at 3.5 m");
                // The survivor slips into the pen: walls hide them and the spot is unreachable.
                Place(penC + Vector3.up * .05f); yield return null;
                Assert.IsFalse(Call(armored, "SeesSurvivor"), "9. walls block armored sight");
                Assert.IsFalse(Call(spitter, "CanSee") && Flat(spitterGo.transform.position, penC) < 13f, "9. walls block spitter sight");
                float lostAt = Time.time; yield return Wait(3f, () => !armored.Engaged);
                Assert.IsFalse(armored.Engaged, "forgets the hidden survivor"); Assert.That(Time.time - lostAt, Is.LessThanOrEqualTo(1.7f), "within its 1.5 s memory");
                yield return Wait(12f, () => Flat(armoredGo.transform.position, guard) < .6f && armored.State == ArmoredState.Idle);
                Assert.That(Flat(armoredGo.transform.position, guard), Is.LessThan(.6f), "returns to its guard area");
                // Guard point inside the pen: walks as close as it can, then stands guard there instead of walking forever.
                int armoredUnreach = armored.UnreachableGoals; Place(park + Vector3.up * .05f);
                armored.ApproachEncounterArea(penC);
                yield return Wait(2f, () => armored.State == ArmoredState.Walk);
                yield return Wait(15f, () => armored.State == ArmoredState.Idle);
                yield return Wait(.5f);
                float walkFrames = 0; yield return Wait(3f, () => { if (armored.State == ArmoredState.Walk) walkFrames++; return false; });
                var ag = armoredGo.GetComponent<NavMeshAgent>(); Debug.Log($"[Nav] armored agent: hasPath {ag.hasPath} status {ag.pathStatus} remaining {ag.remainingDistance:F2} stopped {ag.isStopped} vel {ag.velocity.magnitude:F2} stopDist {ag.stoppingDistance:F2} planned {Get<bool>(armored, "planned")}/{Get<bool>(armored, "plannedPartial")} strikes {Get<int>(armored, "stuckStrikes")} recov {armored.NavigationRecoveries} engaged {armored.Engaged} pos {armoredGo.transform.position} goal {Get<Vector3>(armored, "plannedGoal")} guard {Get<Vector3>(armored, "guardPoint")} dest {Flat(ag.destination, armoredGo.transform.position):F2} pending {ag.pathPending}");
                Debug.Log($"[Nav] armored at pen: dist {Flat(armoredGo.transform.position, penC):F2} state {armored.State} unreachable {armored.UnreachableGoals - armoredUnreach} walkFrames {walkFrames}");
                Assert.That(armored.UnreachableGoals, Is.GreaterThan(armoredUnreach), "unreachable guard point detected");
                Assert.That(Flat(armoredGo.transform.position, penC), Is.InRange(1.5f, 4f), "got as close as the pen allows");
                Assert.That(walkFrames, Is.LessThan(60), "does not keep walking into the wall");
                armored.ApproachEncounterArea(guard); yield return Wait(15f, () => Flat(armoredGo.transform.position, guard) < .6f);
                Assert.That(Flat(armoredGo.transform.position, guard), Is.LessThan(.6f), "guards again once its area is reachable");
                // 10. Death stops navigation.
                Assert.IsTrue(OnMesh(guard + (guard - penC).normalized * 3f, out var close, 1.5f)); Place(close + Vector3.up * .05f);
                yield return Wait(1f, () => armored.State == ArmoredState.Charge);
                int aRec = armored.NavigationRecoveries; Kill(armoredGo); yield return Wait(1f);
                var aAgent = armoredGo.GetComponent<NavMeshAgent>();
                Assert.IsFalse(aAgent.isOnNavMesh && !aAgent.isStopped && aAgent.hasPath, "dead armored does not move"); Assert.That(armored.NavigationRecoveries, Is.EqualTo(aRec));

                // ================= 5. Lone spitter retreats near the pen without crossing it =================
                Vector3 sp = penC + (wolfStart - penC).normalized * 2.6f; OnMesh(sp, out sp, 1f);
                Put(spitterGo, sp); Place(park + Vector3.up * .05f); yield return Wait(1f);
                Vector3 along = Vector3.Cross(Vector3.up, sp - penC).normalized;
                Assert.IsTrue(OnMesh(sp + (sp - penC).normalized * 2.8f, out var threat, 1f));
                int r0 = spitter.RetreatsStarted; bool insidePen = false; Place(threat + Vector3.up * .05f);
                yield return Wait(2.5f, () => { insidePen |= Mathf.Abs(spitterGo.transform.position.x - penC.x) < 1.6f && Mathf.Abs(spitterGo.transform.position.z - penC.z) < 1.6f; return false; });
                Assert.That(spitter.RetreatsStarted, Is.GreaterThan(r0), "retreats when approached beside the pen");
                Assert.IsFalse(insidePen, "never enters the walled pen");
                Assert.IsTrue(OnMesh(spitter.RetreatDestination, out _, .5f), "retreat destination on the navmesh");

                // ================= 8. Another monster between spitter and survivor (sight vs. projectile) =================
                foreach (var b in built) Object.Destroy(b); built.Clear(); yield return Wait(.3f);
                Vector3 lane = FindOpen(5f, 9);
                GameObject blockerGo = null; yield return Spawn(typeof(ArmoredCreatureAI), g => blockerGo = g);
                Vector3 survivorAt = lane + Vector3.forward * 4.5f, spitAt = lane - Vector3.forward * 4.5f;
                OnMesh(survivorAt, out survivorAt, 1f); OnMesh(spitAt, out spitAt, 1f);
                Put(blockerGo, Vector3.Lerp(spitAt, survivorAt, .5f)); yield return null;
                blockerGo.GetComponent<ArmoredCreatureAI>().enabled = false; blockerGo.GetComponent<NavMeshAgent>().enabled = false; // a living, stationary body in the way
                Put(spitterGo, spitAt); Place(survivorAt + Vector3.up * .05f); yield return null;
                Assert.IsTrue(Call(spitter, "CanSee"), "a monster between them does not hide the survivor");
                Assert.IsFalse(Call(spitter, "ClearShot"), "but the glob would hit that monster");
                // Solo: holds fire rather than spitting into the monster.
                yield return Wait(1.2f); // let any spit started in the previous scenario finish
                int spits = 0; spitter.SpitLaunched += () => spits++; int blocked0 = spitter.BlockedShots;
                yield return Wait(2.5f);
                Assert.That(spits, Is.EqualTo(0), "solo spitter never spits into a monster"); Assert.That(spitter.BlockedShots, Is.GreaterThan(blocked0));
                // Supported (a chasing wolf): it moves to a spot with a clear shot, then spits.
                Put(wolfGo, survivorAt + Vector3.right * 3f); yield return Wait(1.5f, () => spitter.Supported);
                Assert.IsTrue(spitter.Supported, "supported by the chasing wolf");
                bool clearAtLaunch = true; spitter.SpitLaunched += () => clearAtLaunch &= Call(spitter, "ClearShot");
                focusA = spitterGo; focusB = blockerGo;
                yield return Record("Spitter_Support_LineOfSight", 300, () => { if (wolfGo && wolf.State == WolfState.Stunned) { } });
                Debug.Log($"[Nav] LoS: spits {spits} blocked {spitter.BlockedShots} moved {Flat(spitterGo.transform.position, spitAt):F2} clearAtLaunch {clearAtLaunch}");
                Assert.That(spits, Is.GreaterThan(0), "repositions and spits once the line is clear");
                Assert.IsTrue(clearAtLaunch, "every glob launched with a clear line");
                Assert.That(Flat(spitterGo.transform.position, spitAt), Is.GreaterThan(.8f), "moved to an unobstructed firing position");
                // The wolf sees through the monster too, but not through walls (checked above).
                Assert.IsTrue(Call(wolf, "CanSeeTarget") || Flat(wolfGo.transform.position, body.position) > 8f, "wolf sight ignores monsters");
                Kill(wolfGo); Kill(blockerGo); yield return Wait(.6f);

                // ================= 6 & 7. Two supported spitters whose firing ring is all off the navmesh =================
                GameObject spitter2Go = null; yield return Spawn(typeof(AcidSpitterAI), g => spitter2Go = g);
                var spitter2 = spitter2Go.GetComponent<AcidSpitterAI>();
                Vector3 hole = FindOpen(5f, 13, c => OnMesh(c + Vector3.forward * 9f, out _, .5f) && OnMesh(c + Vector3.forward * 9f + Vector3.right * 3f, out _, .5f) && !NavMesh.Raycast(c, c + Vector3.forward * 9f, out _, NavMesh.AllAreas) && !NavMesh.Raycast(c, c + Vector3.forward * 9f + Vector3.right * 3f, out _, NavMesh.AllAreas));
                var holeGo = new GameObject("TestPen"); built.Add(holeGo); holeGo.transform.position = hole;
                var carve = holeGo.AddComponent<NavMeshObstacle>(); carve.shape = NavMeshObstacleShape.Capsule; carve.radius = 7.2f; carve.height = 3f; carve.carving = true; carve.carveOnlyStationary = false;
                yield return Wait(.3f);
                bool ring1 = OnMesh(hole + Vector3.forward * 9f, out var a1, 1f), ring2 = OnMesh(hole + Vector3.forward * 9f + Vector3.right * 3f, out var a2, 1.5f);
                Assert.IsTrue(ring1 && ring2, "ring outside the hole");
                Put(spitterGo, a1); Put(spitter2Go, a2); Place(hole + Vector3.up * .05f);
                yield return Wait(1.5f, () => spitter.Supported && spitter2.Supported);
                Assert.IsTrue(spitter.Supported && spitter2.Supported, "two spitters support each other");
                int u1 = spitter.UnreachableGoals, u2 = spitter2.UnreachableGoals, n1 = spitter.NavigationRecoveries, n2 = spitter2.NavigationRecoveries;
                spits = 0; spitter2.SpitLaunched += () => spits++;
                float runTime = 0f; yield return Wait(6f, () => { if (spitter.State == SpitterState.Run || spitter2.State == SpitterState.Run) runTime += Time.deltaTime; return false; });
                Debug.Log($"[Nav] two-spitter: unreachable +{spitter.UnreachableGoals - u1}/+{spitter2.UnreachableGoals - u2} recoveries +{spitter.NavigationRecoveries - n1}/+{spitter2.NavigationRecoveries - n2} run {runTime:F2}s spits {spits}");
                Assert.That(spitter.UnreachableGoals - u1 + spitter2.UnreachableGoals - u2, Is.LessThanOrEqualTo(14), "invalid destinations are not retried endlessly");
                Assert.That(runTime, Is.LessThan(2f), "does not keep running at invalid spots");
                Assert.That(spits, Is.GreaterThan(0), "holds and keeps spitting from where it stands");
                Assert.That(Flat(spitterGo.transform.position, hole), Is.GreaterThan(7f), "never moves into the off-mesh hole");
            }
            finally
            {
                foreach (var b in built) if (b) Object.Destroy(b);
                Time.captureFramerate = previousRate; BunkerRepository.FilePathOverride = previousSave;
            }
        }
    }
}
#endif
