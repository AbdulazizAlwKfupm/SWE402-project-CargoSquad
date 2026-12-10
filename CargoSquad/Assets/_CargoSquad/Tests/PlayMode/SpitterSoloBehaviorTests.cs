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
    /// Monster AI Task 3: a lone Acid Spitter never chases; it holds its area, spits from range,
    /// retreats along the navmesh when approached, and claws when it is cornered.
    public sealed class SpitterSoloBehaviorTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);
        static bool Call(object o, string method) => (bool)o.GetType().GetMethod(method, Any).Invoke(o, null);
        static float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
        const string Review = "../ArtSource/Enemies/SpitterSoloReview/";

        [UnityTest]
        public IEnumerator LoneSpitterHoldsRangeRetreatsAndNeverChases()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var cornerWalls = new List<GameObject>();
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "SpitterSolo-" + Guid.NewGuid() + ".json");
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
                bool Spot(Vector3 centre, float min, float max, Func<bool> ok, out Vector3 found, int seed = 7)
                {
                    var rng = new System.Random(seed);
                    for (int i = 0; i < 900; i++)
                    {
                        double a = rng.NextDouble() * Math.PI * 2, r = min + rng.NextDouble() * (max - min);
                        var p = centre + new Vector3((float)Math.Cos(a), 0, (float)Math.Sin(a)) * (float)r;
                        if (!ground.Contains(new Vector3(p.x, ground.center.y, p.z)) || !NavMesh.SamplePosition(p, out var hit, .5f, NavMesh.AllAreas)) continue;
                        Place(hit.position + Vector3.up * .05f);
                        if (ok()) { found = hit.position + Vector3.up * .05f; return true; }
                    }
                    found = default; return false;
                }
                Queue<Vector3> route = new Queue<Vector3>(); float routeSpeed = 0f;
                void Route(Vector3 to, float speed)
                {
                    route.Clear(); routeSpeed = speed; var path = new NavMeshPath();
                    if (NavMesh.CalculatePath(body.position, to, NavMesh.AllAreas, path)) foreach (var c in path.corners.Skip(1)) route.Enqueue(c + Vector3.up * .05f);
                }
                void Step()
                {
                    if (route.Count == 0) return;
                    var next = Vector3.MoveTowards(body.position, route.Peek(), routeSpeed * Time.deltaTime);
                    if ((next - route.Peek()).sqrMagnitude < .0004f) route.Dequeue();
                    var dir = Vector3.ProjectOnPlane(next - body.position, Vector3.up);
                    Place(next); if (dir.sqrMagnitude > 1e-6f) body.transform.rotation = Quaternion.LookRotation(dir);
                }
                IEnumerator Record(string name, int frames, Transform subject, Action perFrame)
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
                                Vector3 focus = (subject.position + body.position) * .5f;
                                camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                                camera.transform.position = focus + Vector3.up * .6f - camera.transform.forward * 30f;
                                var hidden = new List<Renderer>();
                                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                                    if (r.enabled && r.bounds.min.y > subject.position.y + 2.2f && Flat(r.bounds.ClosestPoint(focus), focus) < 9f) { r.enabled = false; hidden.Add(r); }
                                camera.orthographicSize = 7.5f; camera.targetTexture = target; camera.Render();
                                foreach (var r in hidden) r.enabled = true;
                                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                                File.WriteAllBytes(Path.Combine(folder, $"{i / 2:D3}.png"), pixels.EncodeToPNG());
                            }
                            finally { camera.targetTexture = oldTarget; camera.transform.SetPositionAndRotation(oldPos, oldRot); camera.orthographicSize = oldSize; RenderTexture.active = oldActive; }
                        }
                    }
                    finally { RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels); }
                }

                // ---------- Spawn through the director (Task 0) ----------
                Vector3 survivorAtSpawn = actor.transform.position;
                director.Entries.First(e => e.prefab.GetComponent<AcidSpitterAI>()).weight = 1;
                bool spawned = false; for (int i = 0; i < 25 && !spawned; i++) { spawned = director.TrySpawnOne(); if (!spawned) yield return null; }
                foreach (var e in director.Entries) e.weight = 0;
                Assert.IsTrue(spawned, "spitter spawned"); yield return null; yield return null;
                var go = director.ActiveEnemies.Last(); var spitter = go.GetComponent<AcidSpitterAI>(); var agent = go.GetComponent<NavMeshAgent>();

                // 11. Combat data unchanged; new retreat tuning in the Inspector.
                Assert.That(Get<float>(spitter, "detectionRange"), Is.EqualTo(13f));
                Assert.That(Get<float>(spitter, "projectileSpeed"), Is.EqualTo(7f)); Assert.That(Get<float>(spitter, "spitDamage"), Is.EqualTo(14f));
                Assert.That(Get<float>(spitter, "spitCooldown"), Is.EqualTo(1.75f)); Assert.That(Get<float>(spitter, "swipeDamage"), Is.EqualTo(11f));
                Assert.That(Get<float>(spitter, "meleeReach"), Is.EqualTo(1.85f).Within(.001f)); Assert.That(Get<float>(spitter, "moveSpeed"), Is.EqualTo(3.1f).Within(.001f));
                Assert.That(Get<float>(Get<AcidGlob>(spitter, "projectile"), "cargoAcidDamage"), Is.EqualTo(8f));
                Assert.That(Get<float>(spitter, "retreatTrigger"), Is.EqualTo(4f)); Assert.That(Get<float>(spitter, "safeDistance"), Is.EqualTo(5.5f));
                Assert.That(Get<float>(spitter, "retreatDistance"), Is.EqualTo(3.5f)); Assert.That(Get<float>(spitter, "retreatCooldown"), Is.EqualTo(.6f).Within(.001f));

                // 12. Fixed encounter area near the spawn-time survivor, no homing.
                Vector3 home = Get<Vector3>(spitter, "home");
                Assert.That(Flat(home, survivorAtSpawn), Is.LessThanOrEqualTo(6f), "approaches a fixed area near the spawn-time survivor");

                // Every frame: the spitter stays on the navmesh and never crosses a navmesh edge (walls/obstacles).
                Vector3 lastPos = go.transform.position; int wallCrossings = 0;
                watch = () =>
                {
                    var now = go.transform.position;
                    // Off the walkable surface, or a straight move through solid scenery (ignoring itself and the survivor).
                    bool off = agent.enabled && !NavMesh.SamplePosition(now, out _, .3f, NavMesh.AllAreas);
                    bool through = Physics.Linecast(lastPos + Vector3.up * .6f, now + Vector3.up * .6f, out var wh, ~0, QueryTriggerInteraction.Ignore) &&
                        !wh.transform.IsChildOf(go.transform) && !wh.transform.IsChildOf(actor.transform);
                    if (agent.enabled && (off || through)) wallCrossings++;
                    lastPos = now;
                };
                int spits = 0, swipes = 0; spitter.SpitLaunched += () => spits++; spitter.SwipeContact += () => swipes++;
                var hits = new List<float>(); float prev = hp.Current; hp.Changed += (c, m) => { if (c < prev) hits.Add(prev - c); prev = c; };

                // Settle at a chosen area via the same API the director uses.
                IEnumerator Settle(Vector3 area)
                {
                    spitter.ApproachEncounterArea(area);
                    Assert.IsTrue(Spot(area, 20f, 34f, () => !Call(spitter, "CanSee"), out _, 3), "far hidden spot");
                    yield return Wait(30f, () => Flat(go.transform.position, area) < .6f && spitter.State == SpitterState.Idle);
                    Assert.That(Flat(go.transform.position, area), Is.LessThan(.6f), "settles at its area");
                }
                bool Open(Vector3 c, float r)
                {
                    for (int k = 0; k < 16; k++)
                        if (NavMesh.Raycast(c, c + Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward * r, out _, NavMesh.AllAreas)) return false;
                    return true;
                }
                Vector3 FindArea(Func<Vector3, bool> ok, int seed)
                {
                    var rng = new System.Random(seed);
                    for (int i = 0; i < 4000; i++)
                    {
                        var c = home + new Vector3((float)(rng.NextDouble() * 70 - 35), 0, (float)(rng.NextDouble() * 70 - 35));
                        if (!ground.Contains(new Vector3(c.x, ground.center.y, c.z)) || !NavMesh.SamplePosition(c, out var h, .3f, NavMesh.AllAreas)) continue;
                        var path = new NavMeshPath();
                        if (!NavMesh.CalculatePath(go.transform.position, h.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                        if (ok(h.position)) return h.position;
                    }
                    Assert.Fail("no suitable review area"); return default;
                }

                // ---------- Open ground: ranged combat, no chase, retreat ----------
                Vector3 open = FindArea(c => Open(c, 5f), 5);
                yield return Settle(open);

                // 1 & 2. Visible at ~10 m: holds position (never runs at the survivor) and spits from range.
                Assert.IsTrue(Spot(open, 9.5f, 11f, () => Call(spitter, "CanSee"), out var ten, 9), "visible 10 m spot");
                Vector3 anchor = go.transform.position; bool ran = false; int spitsBefore = spits; float closest = Flat(anchor, ten);
                yield return Record("Spitter_Solo_RangedCombat", 360, go.transform, () =>
                {
                    ran |= spitter.State == SpitterState.Run;
                    closest = Mathf.Min(closest, Flat(go.transform.position, body.position));
                });
                Assert.IsFalse(ran, "lone spitter never runs at a survivor 10 m away");
                Assert.That(Flat(go.transform.position, anchor), Is.LessThan(.5f), "holds its position");
                Debug.Log($"[SpitterSolo] ranged: spits {spits - spitsBefore} blocked {spitter.BlockedShots} blocker {(MonsterNavigation.LastBlocker ? MonsterNavigation.LastBlocker.name + " @" + MonsterNavigation.LastBlocker.bounds.center : "none")} mouth {spitter.Mouth.position} target {body.position}");
                Assert.That(spits, Is.GreaterThan(spitsBefore), "spits from a valid visible position");
                yield return Wait(2f);

                // 3 & 4. Survivor walks in: the spitter retreats along the navmesh and restores a safer distance.
                Spot(open, 6.5f, 7.5f, () => Call(spitter, "CanSee"), out var start, 13);
                Place(start); yield return null;
                int retreatsBefore = spitter.RetreatsStarted; float minGap = 99f, endGap = 0f;
                yield return Record("Spitter_Solo_Retreat", 420, go.transform, () =>
                {
                    float gap = Flat(go.transform.position, body.position);
                    if (route.Count == 0 && gap > 3.2f) Route(go.transform.position, 1.6f); // keep walking at it
                    if (route.Count > 0 && gap <= 3.2f) route.Clear();
                    minGap = Mathf.Min(minGap, gap); endGap = gap; Step();
                });
                Assert.That(spitter.RetreatsStarted, Is.GreaterThan(retreatsBefore), "retreats when approached");
                yield return Wait(3f, () => !spitter.Retreating);
                float gapAfter = Flat(go.transform.position, body.position);
                Assert.That(gapAfter, Is.GreaterThanOrEqualTo(4f), "maintains a safer distance");
                Debug.Log($"[SpitterSolo] retreats={spitter.RetreatsStarted} closest={minGap:F2} gap after={gapAfter:F2}");

                // 8. Survivor runs away: no pursuit.
                Spot(go.transform.position, 5f, 6.5f, () => Call(spitter, "CanSee"), out _, 17);
                yield return Wait(.8f);
                anchor = go.transform.position;
                Assert.IsTrue(Spot(anchor, 11f, 15f, () => Call(spitter, "CanSee"), out var gone, 19) ||
                              Spot(anchor, 11f, 18f, () => true, out gone, 19), "run-away spot");
                ran = false; yield return Wait(4f, () => { ran |= spitter.State == SpitterState.Run; return false; });
                Assert.IsFalse(ran, "does not chase a survivor who runs away");
                // Either it holds (visible: spit from range) or it walks back to its own area (hidden) - never toward the survivor otherwise.
                bool held = Flat(go.transform.position, anchor) < .5f, homeward = Flat(go.transform.position, open) <= Flat(anchor, open) + .3f;
                Assert.IsTrue(held || homeward || Flat(go.transform.position, gone) >= Flat(anchor, gone) - .5f, "never closes on the runaway");

                // 10. Stun interrupts a retreat; recovery re-evaluates the survivor.
                Assert.IsTrue(Spot(go.transform.position, 2.3f, 3.3f, () => Call(spitter, "CanSee"), out var close, 23), "close spot");
                yield return Wait(1f, () => spitter.Retreating); Assert.IsTrue(spitter.Retreating, "retreat started");
                Assert.IsTrue(spitter.TryStun(3f)); Assert.That(spitter.State, Is.EqualTo(SpitterState.Stunned));
                Assert.IsFalse(spitter.Retreating, "stun cancels the retreat"); Vector3 stunnedAt = go.transform.position;
                Spot(go.transform.position, 2.3f, 3.3f, () => Call(spitter, "CanSee"), out _, 29); // still close on recovery
                yield return Wait(2.8f);
                Assert.That(spitter.State, Is.EqualTo(SpitterState.Stunned)); Assert.That(Flat(go.transform.position, stunnedAt), Is.LessThan(.15f), "no movement while stunned");
                yield return Wait(1.6f, () => spitter.Retreating || spitter.State is SpitterState.SpitWindup or SpitterState.MeleeSwipe);
                Assert.IsTrue(spitter.Retreating || spitter.State is SpitterState.SpitWindup or SpitterState.MeleeSwipe, "re-evaluates after recovery");

                // ---------- Wall behind: 5 & 6. Direct retreat blocked, it slides sideways instead ----------
                Vector3 survivorFor = default;
                bool DirectBlockedSideOpen(Vector3 c)
                {
                    if (!NavMesh.FindClosestEdge(c, out var edge, NavMesh.AllAreas) || edge.distance > .9f || edge.distance < .5f) return false;
                    Vector3 n = Vector3.ProjectOnPlane(edge.normal, Vector3.up).normalized; // into open space
                    if (!NavMesh.SamplePosition(c + n * 3f, out var sh, .3f, NavMesh.AllAreas) || NavMesh.Raycast(c, sh.position, out _, NavMesh.AllAreas)) return false;
                    // The straight-back option (same rules as the AI) must be genuinely unusable: no nearby surface, or only a long detour.
                    Vector3 away = -n;
                    if (NavMesh.SamplePosition(c + away * 3.5f, out var back, 1.2f, NavMesh.AllAreas))
                    {
                        var p = new NavMeshPath();
                        if (NavMesh.CalculatePath(c, back.position, NavMesh.AllAreas, p) && p.status == NavMeshPathStatus.PathComplete)
                        {
                            float len = 0; for (int i = 1; i < p.corners.Length; i++) len += Vector3.Distance(p.corners[i - 1], p.corners[i]);
                            if (len < 3.5f * 1.8f) return false;
                        }
                    }
                    Vector3 side = Vector3.Cross(Vector3.up, n);
                    if (NavMesh.Raycast(c, c + side * 3.5f, out _, NavMesh.AllAreas) && NavMesh.Raycast(c, c - side * 3.5f, out _, NavMesh.AllAreas)) return false;
                    survivorFor = sh.position + Vector3.up * .05f; return true;
                }
                Vector3 walled = FindArea(DirectBlockedSideOpen, 31); Vector3 survivorWall = survivorFor;
                yield return Settle(walled);
                int startedBefore = spitter.RetreatsStarted, blockedBefore = spitter.RetreatsBlocked;
                Place(survivorWall); yield return null;
                Assume.That(Call(spitter, "CanSee"), "survivor visible in front of the walled spitter");
                yield return Wait(3f, () => spitter.Retreating || spitter.RetreatsBlocked > blockedBefore);
                Assert.That(spitter.RetreatsStarted > startedBefore || spitter.RetreatsBlocked > blockedBefore, Is.True, "reacts to the approach");
                if (spitter.RetreatsStarted > startedBefore)
                {
                    Vector3 away = Vector3.ProjectOnPlane(walled - survivorWall, Vector3.up).normalized;
                    float angle = Vector3.Angle(away, Vector3.ProjectOnPlane(spitter.RetreatDestination - walled, Vector3.up));
                    Debug.Log($"[SpitterSolo] wall retreat angle {angle:F0} deg");
                    Assert.That(angle, Is.GreaterThan(20f), "straight back is a wall: picks an alternative direction");
                }
                yield return Wait(3f, () => !spitter.Retreating);

                // ---------- Cornered: 7 & 9. No safe destination -> claws; never stuck re-trying one spot ----------
                bool Trapped(Vector3 c)
                {
                    if (!NavMesh.FindClosestEdge(c, out var edge, NavMesh.AllAreas) || edge.distance > .7f) return false;
                    Vector3 n = Vector3.ProjectOnPlane(edge.normal, Vector3.up).normalized;
                    Vector3 s = c + n * 1.3f;
                    if (!NavMesh.SamplePosition(s, out var sh, .2f, NavMesh.AllAreas)) return false;
                    Vector3 away = Vector3.ProjectOnPlane(c - sh.position, Vector3.up).normalized; float d = Flat(c, sh.position);
                    foreach (float a in new[] { 0f, 35f, -35f, 70f, -70f, 100f, -100f })
                    {
                        var probe = c + Quaternion.Euler(0, a, 0) * away * 3.5f;
                        if (!NavMesh.SamplePosition(probe, out var h, 1.4f, NavMesh.AllAreas)) continue;
                        var p = new NavMeshPath();
                        if (!NavMesh.CalculatePath(c, h.position, NavMesh.AllAreas, p) || p.status != NavMeshPathStatus.PathComplete) continue;
                        float len = 0; for (int i = 1; i < p.corners.Length; i++) len += Vector3.Distance(p.corners[i - 1], p.corners[i]);
                        if (len <= 3.5f * 1.75f && Flat(h.position, sh.position) > d + .6f) return false;
                    }
                    survivorFor = sh.position + Vector3.up * .05f; return true;
                }
                // Build a deterministic U-shaped QA pocket; random seeded geometry need not contain a trapped corner.
                yield return Settle(open);
                foreach(var wall in new[]{(new Vector3(0,1.5f,-1.1f),new Vector3(2.6f,3,.3f)),(new Vector3(-1.3f,1.5f,2.1f),new Vector3(.3f,3,6.4f)),(new Vector3(1.3f,1.5f,2.1f),new Vector3(.3f,3,6.4f))})
                {
                    var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.name="Spitter QA corner";blocker.transform.position=open+wall.Item1;blocker.transform.localScale=wall.Item2;
                    var obstacle=blocker.AddComponent<NavMeshObstacle>();obstacle.shape=NavMeshObstacleShape.Box;obstacle.size=Vector3.one;obstacle.carving=true;obstacle.carvingTimeToStationary=0;
                    cornerWalls.Add(blocker);
                }
                yield return new WaitForSeconds(1f);
                Vector3 corner=open;Assert.That(Trapped(corner),Is.True,"Authored QA pocket blocks every safe retreat probe.");Vector3 survivorCorner=survivorFor;
                yield return Settle(corner);
                agent.Warp(corner); Physics.SyncTransforms(); lastPos = go.transform.position; // setup: stand exactly on the analysed corner
                blockedBefore = spitter.RetreatsBlocked; int swipesBefore = swipes;
                Place(survivorCorner); yield return null;
                float runTime = 0f; float trapStart = Time.time;
                yield return Wait(6f, () => { if (spitter.State == SpitterState.Run) runTime += Time.deltaTime; return swipes > swipesBefore; });
                Debug.Log($"[SpitterSolo] corner diag: state={spitter.State} gap={Flat(go.transform.position, body.position):F2} sees={Call(spitter, "CanSee")} started={spitter.RetreatsStarted} blocked={spitter.RetreatsBlocked - blockedBefore} moved={Flat(go.transform.position, corner):F2} spits={spits}");
                Assert.That(swipes, Is.GreaterThan(swipesBefore), "claws when trapped at close range");
                Assert.That(hits.Any(h => Mathf.Abs(h - 11f) < .01f), Is.True, "claw hit for 11");
                int searches = spitter.RetreatsBlocked - blockedBefore; float trapped = Time.time - trapStart;
                Assert.That(searches, Is.LessThanOrEqualTo(Mathf.CeilToInt(trapped / .6f) + 1), "retreat searches are rate-limited");
                Assert.That(runTime, Is.LessThan(2.5f), "does not keep running at an unreachable destination");
                Debug.Log($"[SpitterSolo] cornered: swipes={swipes - swipesBefore} blockedSearches={searches} run={runTime:F2}s");

                Debug.Log("[SpitterSolo] hits: " + string.Join(",", hits.Select(h => h.ToString("F1"))));
                Assert.That(hits.Any(h => Mathf.Abs(h - 14f) < .01f), Is.True, "an acid glob hit for 14");
                Assert.That(wallCrossings, Is.EqualTo(0), "never crosses a navmesh boundary");
            }
            finally { foreach(var wall in cornerWalls) if(wall) Object.Destroy(wall); Time.captureFramerate = previousRate; BunkerRepository.FilePathOverride = previousSave; }
        }
    }
}
#endif
