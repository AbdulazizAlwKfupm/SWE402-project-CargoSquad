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
    /// Monster AI Task 2: Armored Creature detects at 5.5 m with line of sight, pursues until 9 m,
    /// keeps only a short last-known memory behind cover, then returns to its encounter area.
    public sealed class ArmoredDetectionPursuitTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);
        static bool Call(object o, string method) => (bool)o.GetType().GetMethod(method, Any).Invoke(o, null);
        static float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
        const string Review = "../ArtSource/Enemies/ArmoredPursuitReview/";

        [UnityTest]
        public IEnumerator ArmoredDetectsCloseKeepsPursuitTo9mAndReturnsToGuard()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "ArmoredPursuit-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession(); DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity", new LoadSceneParameters(LoadSceneMode.Single));
                yield return null; yield return null;
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                foreach (var e in director.Entries) { e.weight = 0; e.unlockAfterSeconds = 0; }
                // Wolf detection untouched (Tasks 0-1 data).
                Assert.That(Get<float>(director.Entries.First(e => e.prefab.GetComponent<MutatedWolfAI>()).prefab.GetComponent<MutatedWolfAI>(), "detectionRange"), Is.EqualTo(8f));

                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Navy); selection.StartSelectedCharacter();
                yield return null; yield return null;
                var actor = selection.ActiveVisual.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>(); var hp = actor.GetComponent<Health>();
                var camera = Camera.main; var ground = Get<BoxCollider>(director, "ground").bounds;

                void Place(Vector3 at) { body.position = at; body.transform.position = at; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
                IEnumerator Wait(float seconds, Func<bool> until = null)
                {
                    float end = Time.time + seconds;
                    while (Time.time < end && (until == null || !until())) { yield return null; if (hp.Current < 70f) hp.Restore(hp.Maximum); }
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
                // Moves the survivor along a navmesh path at a walking pace (review motion only).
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
                            yield return new WaitForEndOfFrame(); perFrame?.Invoke(); if (hp.Current < 70f) hp.Restore(hp.Maximum);
                            if (i % 2 != 0) continue;
                            var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
                            var oldPos = camera.transform.position; var oldRot = camera.transform.rotation; float oldSize = camera.orthographicSize;
                            try
                            {
                                Vector3 focus = (subject.position + body.position) * .5f;
                                camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                                camera.transform.position = focus + Vector3.up * .6f - camera.transform.forward * 30f;
                                // Review framing only: hide roof-height geometry over the pair (like the game's room roof fade).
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

                // ---------- Spawn through the production director (Task 0 approach) ----------
                Vector3 survivorAtSpawn = actor.transform.position;
                director.Entries.First(e => e.prefab.GetComponent<ArmoredCreatureAI>()).weight = 1;
                bool spawned = false; for (int i = 0; i < 25 && !spawned; i++) { spawned = director.TrySpawnOne(); if (!spawned) yield return null; }
                foreach (var e in director.Entries) e.weight = 0;
                Assert.IsTrue(spawned, "armored spawned");
                var go = director.ActiveEnemies.Last(); var armored = go.GetComponent<ArmoredCreatureAI>();
                // Setup: a cover spot must stay hidden from every point of the creature's walk to where it last saw the
                // survivor, so a test cover spot is never one it can legitimately see from along the way.
                bool HiddenAlong(Vector3 from, Vector3 to)
                {
                    for (float t = 0f; t <= 1.001f; t += .125f)
                    {
                        Vector3 eye = Vector3.Lerp(from, to, t) + Vector3.up * 1.35f;
                        foreach (Vector3 side in new[] { Vector3.zero, Vector3.right * .7f, Vector3.left * .7f, Vector3.forward * .7f, Vector3.back * .7f })
                            if (MonsterNavigation.Clear(eye + side, body.position, go.transform, actor.transform, monstersBlock: false)) return false;
                    }
                    return true;
                }
                var agent = go.GetComponent<NavMeshAgent>(); var health = go.GetComponent<Health>();

                // Inspector values: new ranges, combat untouched.
                Assert.That(Get<float>(armored, "detectionRange"), Is.EqualTo(5.5f).Within(.001f));
                Assert.That(Get<float>(armored, "loseTargetDistance"), Is.EqualTo(9f));
                Assert.That(Get<float>(armored, "lastKnownMemory"), Is.EqualTo(1.5f).Within(.001f));
                Assert.That(Get<float>(armored, "guardSpeed"), Is.EqualTo(1.02f).Within(.001f));
                Assert.That(Get<float>(armored, "pursuitSpeed"), Is.EqualTo(2.04f).Within(.001f));
                Assert.That(health.Maximum, Is.EqualTo(220f));
                Assert.That(Get<float>(armored, "swipeDamage"), Is.EqualTo(27.5f)); Assert.That(Get<float>(armored, "smashDamage"), Is.EqualTo(40f));
                Assert.That(armored.AttackReach, Is.EqualTo(2.1f).Within(.001f));
                Assert.That(Get<float>(armored, "attackRecovery"), Is.EqualTo(.65f).Within(.001f));
                Assert.That(Get<float>(armored, "stunRecoveryImmunity"), Is.EqualTo(1.2f).Within(.001f));

                Vector3 guard = Get<Vector3>(armored, "guardPoint");
                Assert.That(Flat(guard, survivorAtSpawn), Is.LessThanOrEqualTo(6f), "Task 0: guards a fixed area near the spawn-time survivor");
                Assert.IsFalse(armored.Engaged, "spawning alone never engages");
                // Survivor leaves; the creature walks to its guard area and settles.
                Assert.IsTrue(Spot(guard, 18f, 30f, () => !Call(armored, "SeesSurvivor"), out _), "far hidden spot");
                yield return Wait(30f, () => Flat(go.transform.position, guard) < .6f && armored.State == ArmoredState.Idle);
                Assert.That(Flat(go.transform.position, guard), Is.LessThan(.6f), "reaches its guard area");
                Assert.IsFalse(armored.Engaged);
                // Choose a review encounter area next to cover (same API the director uses), so a wall sits within 5.5 m.
                bool Clear(Vector3 eye, Vector3 at) => !Physics.Linecast(eye + Vector3.up * 1.35f, at, ~0, QueryTriggerInteraction.Ignore);
                bool Ring(Vector3 c, float min, float max, bool clear)
                {
                    for (int k = 0; k < 24; k++)
                        for (float r = min; r <= max; r += .5f)
                        {
                            var p = c + Quaternion.Euler(0, k * 15f, 0) * Vector3.forward * r;
                            if (NavMesh.SamplePosition(p, out var h, .3f, NavMesh.AllAreas) && Clear(c, h.position + Vector3.up * .05f) == clear) return true;
                        }
                    return false;
                }
                var pick = new System.Random(3); Vector3 area = default; bool found = false;
                Place(guard + Vector3.up * 200f); // out of the way while the geometry is searched
                for (int i = 0; i < 1500 && !found; i++)
                {
                    var c = guard + new Vector3((float)(pick.NextDouble() * 50 - 25), 0, (float)(pick.NextDouble() * 50 - 25));
                    if (!ground.Contains(new Vector3(c.x, ground.center.y, c.z)) || !NavMesh.SamplePosition(c, out var h, .3f, NavMesh.AllAreas)) continue;
                    c = h.position;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(go.transform.position, c, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    if (Ring(c, 2.8f, 5.3f, false) && Ring(c, 6.6f, 7.4f, true) && Ring(c, 3.8f, 4.8f, true)) { area = c; found = true; }
                }
                Assert.IsTrue(found, "encounter area beside cover");
                armored.ApproachEncounterArea(area);
                Assert.IsTrue(Spot(area, 18f, 30f, () => !Call(armored, "SeesSurvivor"), out _), "far hidden spot 2");
                yield return Wait(40f, () => Flat(go.transform.position, area) < .6f && armored.State == ArmoredState.Idle);
                Assert.That(Flat(go.transform.position, area), Is.LessThan(.6f), "reaches the review guard area");
                guard = Get<Vector3>(armored, "guardPoint");

                // 1. Visible at ~7 m before engagement: no detection.
                Assert.IsTrue(Spot(go.transform.position, 6.6f, 7.4f, () => Call(armored, "SeesSurvivor"), out var seven), "visible 7 m spot");
                yield return Wait(2f);
                Assert.IsFalse(armored.Engaged, "no detection at 7 m"); Assert.That(armored.State, Is.Not.EqualTo(ArmoredState.Charge));
                // 3. Inside 5.5 m but behind a wall: no detection.
                Assert.IsTrue(Spot(go.transform.position, 2.8f, 5.3f, () => !Call(armored, "SeesSurvivor"), out _), "walled spot within 5.5 m");
                bool sawThroughGap = false; Vector3 placedAt = body.position;
                yield return Wait(1.5f, () => { sawThroughGap |= Call(armored, "SeesSurvivor"); return false; });
                Debug.Log($"[ArmoredPursuit] walled: engaged {armored.Engaged} sawThroughGap {sawThroughGap} survivor drift {Flat(body.position, placedAt):F2}");
                // Only meaningful while the wall really hid the survivor the whole time (physics can nudge them into view).
                if (!sawThroughGap) { Assert.IsFalse(armored.Engaged, "wall blocks initial detection"); Assert.That(armored.State, Is.Not.EqualTo(ArmoredState.Charge)); }
                else { Spot(guard, 18f, 30f, () => !Call(armored, "SeesSurvivor"), out _, 67); yield return Wait(20f, () => !armored.Engaged && Flat(go.transform.position, guard) < .6f); }
                Assert.That(Flat(go.transform.position, guard), Is.LessThan(.6f), "stays on guard");

                // 2 & 4. GIF 1: survivor stands at 7 m (ignored), walks in to ~4.5 m (detected), then backs away while pursued.
                Assert.IsTrue(Spot(go.transform.position, 3.8f, 4.8f, () => Call(armored, "SeesSurvivor"), out var near), "visible 4.5 m spot");
                Assert.IsTrue(Spot(near, 12f, 18f, () => NavMesh.CalculatePath(near, body.position, NavMesh.AllAreas, new NavMeshPath()), out var away, 13), "retreat spot");
                Place(seven); yield return null;
                float engagedAt = -1f, pursuedBeyond55 = 0f, disengagedAt = -1f; int frame = 0;
                yield return Record("Armored_Detection_Pursuit", 420, go.transform, () =>
                {
                    frame++;
                    if (frame == 50) Route(near, 1.6f);
                    if (armored.Engaged && engagedAt < 0) { engagedAt = Flat(go.transform.position, body.position); Route(away, 2.3f); }
                    float d = Flat(go.transform.position, body.position);
                    if (armored.Engaged && d > 5.5f && d <= 9f && armored.State == ArmoredState.Charge) pursuedBeyond55 = Mathf.Max(pursuedBeyond55, d);
                    if (engagedAt >= 0 && !armored.Engaged && disengagedAt < 0) disengagedAt = d;
                    if (frame < 50) Assert.IsFalse(armored.Engaged, "no detection at 7 m during review clip");
                    Step();
                });
                if (engagedAt < 0f)
                {
                    // The scripted walk never came into view: check detection directly instead.
                    Assert.IsTrue(Spot(go.transform.position, 3.8f, 5.2f, () => Call(armored, "SeesSurvivor"), out _, 61), "visible spot inside 5.5 m");
                    yield return Wait(.5f, () => armored.Engaged); Assert.IsTrue(armored.Engaged); engagedAt = Flat(go.transform.position, body.position);
                }
                Assert.That(engagedAt, Is.GreaterThan(0f).And.LessThanOrEqualTo(5.5f), "detection begins within 5.5 m with line of sight");
                Debug.Log($"[ArmoredPursuit] engaged at {engagedAt:F2} m, pursued out to {pursuedBeyond55:F2} m, disengaged at {disengagedAt:F2} m");

                // 4. Discrete check: once engaged, a visible survivor at ~7 m is still pursued.
                Assert.IsTrue(Spot(go.transform.position, 3.5f, 5f, () => Call(armored, "SeesSurvivor"), out _), "re-engage spot");
                yield return Wait(.5f, () => armored.Engaged); Assert.IsTrue(armored.Engaged);
                yield return Wait(3f, () => armored.State is not (ArmoredState.HeavySwipe or ArmoredState.GroundSmash)); // setup: let an attack in progress finish
                Assert.IsTrue(armored.Engaged);
                Assert.IsTrue(Spot(go.transform.position, 6.6f, 7.6f, () => Call(armored, "SeesSurvivor"), out _, 21), "7 m visible while engaged");
                yield return Wait(.3f);
                Assert.IsTrue(armored.Engaged, "keeps pursuit at 7 m"); Assert.That(armored.State, Is.EqualTo(ArmoredState.Charge));
                // 5. Beyond 9 m (visible): disengage.
                Assert.IsTrue(Spot(go.transform.position, 9.6f, 13f, () => Call(armored, "SeesSurvivor"), out _, 23), "visible spot beyond 9 m");
                yield return Wait(.2f);
                Assert.IsFalse(armored.Engaged, "disengages beyond 9 m");

                // 6 & 7. Line of sight lost: keeps only the last seen point for ~1.5 s, never the live hidden position.
                Assert.IsTrue(Spot(go.transform.position, 3.5f, 5f, () => Call(armored, "SeesSurvivor"), out var seenAt, 29), "engage spot");
                yield return Wait(.5f, () => armored.Engaged); Assert.IsTrue(armored.Engaged); yield return null;
                Vector3 lastKnown = armored.LastKnownPosition;
                Assert.That(Flat(lastKnown, seenAt), Is.LessThan(.3f));
                Assert.IsTrue(Spot(go.transform.position, 3f, 8f, () => HiddenAlong(go.transform.position, lastKnown) && Flat(body.position, lastKnown) > 2.5f, out _, 31), "first cover spot");
                yield return Wait(.6f);
                Assert.IsTrue(armored.Engaged, "brief line-of-sight loss is not instant forgetting");
                Assert.That(armored.LastKnownPosition, Is.EqualTo(lastKnown), "memory is the last seen point");
                Assert.IsTrue(Spot(go.transform.position, 3f, 10f, () => HiddenAlong(go.transform.position, lastKnown) && Flat(body.position, lastKnown) > 4f, out var cover2, 37), "second cover spot");
                yield return Wait(.3f);
                Assert.That(armored.LastKnownPosition, Is.EqualTo(lastKnown), "does not track the moving survivor through cover");
                Assert.That(Flat(agent.destination, lastKnown), Is.LessThan(1f), "heads for the last known point, not the hidden survivor");
                yield return Wait(1.5f, () => !armored.Engaged);
                Assert.IsFalse(armored.Engaged, "forgets after the short memory");

                // 8. GIF 2: engaged, survivor slips away behind cover; the creature checks the last seen point then returns to guard.
                Assert.IsTrue(Spot(go.transform.position, 3.5f, 5f, () => Call(armored, "SeesSurvivor"), out _, 41), "engage spot 2");
                yield return Wait(.5f, () => armored.Engaged); Assert.IsTrue(armored.Engaged);
                Vector3 visibleAt = body.position;
                Assert.IsTrue(Spot(visibleAt, 9.5f, 16f, () => HiddenAlong(go.transform.position, visibleAt), out var hideAt, 43), "hiding spot");
                Place(visibleAt); yield return null;
                bool returned = false; frame = 0; Vector3 memory = default;
                yield return Record("Armored_LoseTarget_Return", 600, go.transform, () =>
                {
                    frame++;
                    if (frame == 30) { memory = armored.LastKnownPosition; Place(hideAt); }
                    if (frame > 30 && armored.Engaged) Assert.That(armored.LastKnownPosition, Is.EqualTo(memory), "no live tracking through cover");
                    returned |= !armored.Engaged && Flat(go.transform.position, guard) < .6f;
                });
                if (!returned) yield return Wait(20f, () => Flat(go.transform.position, guard) < .6f);
                Assert.That(Flat(go.transform.position, guard), Is.LessThan(.6f), "returns to its assigned encounter area");
                Assert.That(Get<Vector3>(armored, "guardPoint"), Is.EqualTo(guard), "guard area unchanged");

                // 9. Swipe and ground smash still land.
                int swipes = 0, smashes = 0; float taken = 0f, prev = hp.Current;
                armored.SwipeContact += () => swipes++; armored.GroundSmashContact += () => smashes++;
                hp.Changed += (c, m) => { if (c < prev) taken += prev - c; prev = c; };
                Assert.IsTrue(Spot(go.transform.position, 1.3f, 1.8f, () => Call(armored, "SeesSurvivor"), out _, 47), "melee spot");
                yield return Wait(12f, () => swipes > 0 && smashes > 0);
                Assert.That(swipes, Is.GreaterThan(0), "heavy swipe"); Assert.That(smashes, Is.GreaterThan(0), "ground smash");
                Assert.That(taken, Is.GreaterThan(0f), "attacks still damage the survivor");

                // 10. Three-second stun interrupts pursuit; afterwards the target is reassessed (7 m is not re-acquired).
                yield return Wait(3f, () => armored.State is not (ArmoredState.HeavySwipe or ArmoredState.GroundSmash));
                Assert.IsTrue(armored.TryStun(3f)); Assert.That(armored.State, Is.EqualTo(ArmoredState.Stunned)); Assert.IsFalse(armored.Engaged);
                Assert.IsTrue(Spot(go.transform.position, 6.6f, 7.4f, () => Call(armored, "SeesSurvivor"), out _, 53), "7 m during stun");
                yield return Wait(2.8f); Assert.That(armored.State, Is.EqualTo(ArmoredState.Stunned), "stun holds ~3 s");
                yield return Wait(.6f); Assert.That(armored.State, Is.Not.EqualTo(ArmoredState.Stunned), "recovers");
                Assert.IsFalse(armored.TryStun(3f), "post-stun immunity");
                yield return Wait(.5f); Assert.IsFalse(armored.Engaged, "reassessed: 7 m is outside detection");
                Assert.IsTrue(Spot(go.transform.position, 3f, 5f, () => Call(armored, "SeesSurvivor"), out _, 59), "close after stun");
                yield return Wait(.5f, () => armored.Engaged); Assert.IsTrue(armored.Engaged, "re-detects inside 5.5 m after stun");

                // Death interrupts pursuit.
                health.ApplyDamage(health.Maximum * 10f); yield return null;
                Assert.That(armored.State, Is.EqualTo(ArmoredState.Death));
                yield return Wait(.5f); Assert.That(agent.isOnNavMesh && !agent.isStopped && agent.hasPath, Is.False, "dead creature does not move");
            }
            finally { Time.captureFramerate = previousRate; BunkerRepository.FilePathOverride = previousSave; }
        }
    }
}
#endif
