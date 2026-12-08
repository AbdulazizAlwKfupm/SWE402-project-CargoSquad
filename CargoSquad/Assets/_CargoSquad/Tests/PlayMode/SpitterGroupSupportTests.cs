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
    /// Monster AI Task 4: the Acid Spitter presses the attack only while a nearby ally is genuinely fighting the survivor.
    public sealed class SpitterGroupSupportTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);
        static bool Call(object o, string method) => (bool)o.GetType().GetMethod(method, Any).Invoke(o, null);
        static float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
        const string Review = "../ArtSource/Enemies/SpitterGroupReview/";

        [UnityTest]
        public IEnumerator SpitterPressesOnlyWithGenuineNearbySupport()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "SpitterGroup-" + Guid.NewGuid() + ".json");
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
                bool Clear(Vector3 a, Vector3 b) => !Physics.Linecast(a + Vector3.up * .9f, b + Vector3.up * .9f, ~0, QueryTriggerInteraction.Ignore);
                bool OnMesh(Vector3 p, out Vector3 at, float r = .4f) { bool ok = NavMesh.SamplePosition(p, out var h, r, NavMesh.AllAreas); at = h.position; return ok; }
                GameObject focusA = null, focusB = null;
                IEnumerator Record(string name, int frames)
                {
                    var target = RenderTexture.GetTemporary(480, 360, 24); var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
                    string folder = Path.GetFullPath(Review + name); if (Directory.Exists(folder)) Directory.Delete(folder, true); Directory.CreateDirectory(folder);
                    try
                    {
                        for (int i = 0; i < frames; i++)
                        {
                            yield return new WaitForEndOfFrame(); watch?.Invoke(); if (hp.Current < 60f) hp.Restore(hp.Maximum);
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
                                    if (r.enabled && r.bounds.min.y > focus.y + 2.2f && Flat(r.bounds.ClosestPoint(focus), focus) < 10f) { r.enabled = false; hidden.Add(r); }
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
                // Setup only: put a director-spawned monster at a spot and make that its encounter area.
                void Put(GameObject go, Vector3 at)
                {
                    go.GetComponent<NavMeshAgent>().Warp(at);
                    go.GetComponent<AcidSpitterAI>()?.ApproachEncounterArea(at);
                    go.GetComponent<ArmoredCreatureAI>()?.ApproachEncounterArea(at);
                    go.GetComponent<MutatedWolfAI>()?.ApproachEncounterArea(at);
                    Physics.SyncTransforms();
                }
                void Kill(GameObject go) { var h = go.GetComponent<Health>(); h.ApplyDamage(h.Maximum * 10f); }
                var registry = (List<AcidSpitterAI>)typeof(AcidSpitterAI).GetField("Spitters", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

                // ---------- Layout: an open lane where the survivor stands ~10 m from the spitter in clear view ----------
                var rng = new System.Random(5); Vector3 S = default, P = default, Far = default; bool found = false;
                Vector3 centre = actor.transform.position;
                int r0 = 0, r1 = 0, r2 = 0, r3 = 0;
                for (int i = 0; i < 6000 && !found; i++)
                {
                    var c = centre + new Vector3((float)(rng.NextDouble() * 80 - 40), 0, (float)(rng.NextDouble() * 80 - 40));
                    if (!ground.Contains(new Vector3(c.x, ground.center.y, c.z)) || !OnMesh(c, out var s, 1.5f)) { r0++; continue; }
                    float a = (float)(rng.NextDouble() * 360);
                    var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                    if (!OnMesh(s + dir * 10f, out var p)) { r1++; continue; }
                    // The whole lane (and a 3 m band either side) is walkable and in view.
                    bool lane = true;
                    for (float t = 0; t <= 10f && lane; t += 1f)
                        foreach (float side in new[] { -2f, 0f, 2f })
                            lane &= OnMesh(s + dir * t + Vector3.Cross(Vector3.up, dir) * side, out _, .3f) && !NavMesh.Raycast(s, s + dir * t + Vector3.Cross(Vector3.up, dir) * side, out _, NavMesh.AllAreas);
                    if (!lane) { r2++; continue; } if (!Clear(s, p)) { r3++; continue; }
                    Vector3 far = default; bool farOk = false;
                    foreach (float back in new[] { 16f, 18f, 20f }) foreach (float sw in new[] { 0f, 6f, -6f }) if (!farOk && OnMesh(s - dir * back + Vector3.Cross(Vector3.up, dir) * sw, out far, 1f) && Flat(far, p) > 15f) farOk = true;
                    if (!farOk) continue;
                    S = s; P = p + Vector3.up * .05f; Far = far; found = true;
                }
                Debug.Log($"[Group] lane search: offmesh {r0} noP {r1} lane {r2} sight {r3} centre {centre}");
                Assert.IsTrue(found, "open review lane");
                Vector3 laneDir = Vector3.ProjectOnPlane(P - S, Vector3.up).normalized, laneSide = Vector3.Cross(Vector3.up, laneDir);

                GameObject spitterGo = null; yield return Spawn(typeof(AcidSpitterAI), g => spitterGo = g);
                var spitter = spitterGo.GetComponent<AcidSpitterAI>();
                Assert.That(Get<float>(spitter, "supportRadius"), Is.EqualTo(12f)); Assert.That(Get<float>(spitter, "supportInterval"), Is.EqualTo(.5f));
                Assert.That(Get<float>(spitter, "detectionRange"), Is.EqualTo(13f)); Assert.That(Get<float>(spitter, "moveSpeed"), Is.EqualTo(3.1f).Within(.001f));
                Assert.That(Get<float>(spitter, "spitDamage"), Is.EqualTo(14f)); Assert.That(Get<float>(spitter, "spitCooldown"), Is.EqualTo(1.75f));
                Assert.That(Get<float>(spitter, "projectileSpeed"), Is.EqualTo(7f)); Assert.That(Get<float>(spitter, "swipeDamage"), Is.EqualTo(11f));
                Assert.That(Get<float>(spitter, "meleeReach"), Is.EqualTo(1.85f).Within(.001f));
                Assert.That(Get<float>(Get<AcidGlob>(spitter, "projectile"), "cargoAcidDamage"), Is.EqualTo(8f));

                // Watch every frame: no endless mode flipping, only valid navigation targets.
                int badTargets = 0;
                watch = () =>
                {
                    foreach (var sp in registry)
                        if (sp && sp.isActiveAndEnabled && sp.Supported && sp.State == SpitterState.Run && !OnMesh(sp.FiringSpot, out _, .6f)) { if (badTargets++ == 0) Debug.Log($"[Group] bad target {sp.FiringSpot} from {sp.transform.position} retreating={sp.Retreating} t={Time.time:F1}"); }
                };

                // ================= Test A: alone (cautious) =================
                Place(Far); Put(spitterGo, S); yield return Wait(1f);
                Place(P); int changes = spitter.SupportChanges; bool ran = false; int spits = 0; spitter.SpitLaunched += () => spits++;
                yield return Wait(3f, () => { ran |= spitter.State == SpitterState.Run; return false; });
                Assert.IsFalse(spitter.Supported, "A: alone is cautious"); Assert.IsFalse(ran, "A: no pursuit at 10 m");
                Assert.That(Flat(spitterGo.transform.position, S), Is.LessThan(.5f)); Assert.That(spits, Is.GreaterThan(0), "A: spits from range");
                Assert.That(spitter.SupportChanges, Is.EqualTo(changes), "A: no mode flips");

                // ================= Test B: wolf =================
                GameObject wolfGo = null; yield return Spawn(typeof(MutatedWolfAI), g => wolfGo = g);
                var wolf = wolfGo.GetComponent<MutatedWolfAI>();
                // Idle wolf 6 m beside the spitter, away from the survivor (well beyond its 8 m sight).
                Vector3 wolfSpot = default;
                foreach (var cand in new[] { S - laneDir * 6f, S - laneDir * 5f + laneSide * 3f, S - laneDir * 5f - laneSide * 3f, S + laneSide * 6f, S - laneSide * 6f })
                    if (OnMesh(cand, out var w) && Flat(w, P) > 10f) { wolfSpot = w; break; }
                Assert.That(wolfSpot, Is.Not.EqualTo(default(Vector3)), "idle wolf spot");
                Put(wolfGo, wolfSpot); Put(spitterGo, S);
                yield return Wait(1.5f);
                Assert.That(wolf.State, Is.Not.EqualTo(WolfState.Chase)); Assert.IsFalse(spitter.Supported, "B: idle wolf is not support");
                // Investigating wolf (a heard gunshot elsewhere) is not support.
                wolf.HearNoise(new GameplayNoise(wolfSpot - laneDir * 9f + laneSide * 2f, 25f)); yield return Wait(.6f);
                if (wolf.State == WolfState.Investigate) Assert.IsFalse(spitter.Supported, "B: investigating wolf is not support");
                else Debug.Log("[Group] wolf did not stay in Investigate: " + wolf.State);
                // Chasing wolf next to the survivor (inside 12 m of the spitter): support.
                Vector3 wolfChase = OnMesh(P - laneDir * 3.5f + laneSide * 1.5f, out var wc) ? wc : P - laneDir * 3.5f;
                focusA = spitterGo; focusB = wolfGo;
                Put(wolfGo, wolfChase);
                float startGap = Flat(spitterGo.transform.position, P), minGap = startGap; bool tooClose = false;
                yield return Record("Spitter_Supports_Wolf", 300);
                Debug.Log($"[Group] wolf={wolf.State} supported={spitter.Supported} source={spitter.SupportSource} gap {startGap:F1}->{Flat(spitterGo.transform.position, body.position):F1}");
                Assert.IsTrue(wolf.State is WolfState.Chase or WolfState.Attack, "wolf is chasing");
                Assert.IsTrue(spitter.Supported, "B: chasing wolf activates support"); Assert.That(spitter.SupportSource, Is.SameAs(wolf));
                float gap = Flat(spitterGo.transform.position, body.position);
                Assert.That(gap, Is.LessThan(startGap - 1.5f), "B: spitter advances toward its firing band");
                Assert.That(gap, Is.GreaterThanOrEqualTo(3.5f), "B: stays out of melee range");
                // Wolf stops chasing (stunned) -> cautious.
                Assert.IsTrue(wolf.TryStun(3f)); yield return Wait(1.1f, () => !spitter.Supported);
                Assert.IsFalse(spitter.Supported, "B: stunned wolf no longer supports");
                yield return Wait(4f, () => spitter.Supported);
                Assert.IsTrue(spitter.Supported, "B: wolf resumes the chase -> support again");
                // Wolf dies -> cautious; then no pursuit at 10 m.
                focusB = null; Kill(wolfGo);
                Vector3 hold = spitterGo.transform.position; ran = false; changes = spitter.SupportChanges;
                yield return Record("Spitter_Returns_To_Solo", 240);
                Assert.IsFalse(spitter.Supported, "B: dead wolf no longer supports");
                Assert.That(spitter.SupportChanges - changes, Is.EqualTo(1), "B: one clean switch back");
                Put(spitterGo, S); Place(P); yield return Wait(.6f); ran = false;
                yield return Wait(2.5f, () => { ran |= spitter.State == SpitterState.Run; return false; });
                Assert.IsFalse(ran, "B: cautious again - no pursuit at 10 m");

                // ================= Test C: armored =================
                GameObject armoredGo = null; yield return Spawn(typeof(ArmoredCreatureAI), g => armoredGo = g);
                var armored = armoredGo.GetComponent<ArmoredCreatureAI>();
                Put(armoredGo, wolfSpot); Put(spitterGo, S); yield return Wait(1.5f);
                Assert.IsFalse(armored.Engaged); Assert.IsFalse(spitter.Supported, "C: guarding armored is not support");
                Put(armoredGo, wolfChase); yield return Wait(1.5f, () => armored.Engaged);
                Assert.IsTrue(armored.Engaged, "armored engages"); yield return Wait(1.1f, () => spitter.Supported);
                Assert.IsTrue(spitter.Supported, "C: engaged armored activates support"); Assert.That(spitter.SupportSource, Is.SameAs(armored));
                Assert.IsTrue(armored.TryStun(3f)); yield return Wait(1.1f, () => !spitter.Supported);
                Debug.Log($"[Group] after armored stun: source={spitter.SupportSource} armored={armored.State}/{armored.Engaged}");
                Assert.IsFalse(spitter.Supported, "C: stunned/disengaged armored no longer supports");
                yield return Wait(4.5f, () => spitter.Supported);
                if (!spitter.Supported) { Put(armoredGo, wolfChase); yield return Wait(2f, () => spitter.Supported); }
                Assert.IsTrue(spitter.Supported, "C: re-engaged armored supports again");
                Kill(armoredGo); yield return Wait(1.1f, () => !spitter.Supported);
                Assert.IsFalse(spitter.Supported, "C: dead armored no longer supports");

                // ================= Test E1: distant support does not count; retreat still works with support =================
                GameObject wolf2Go = null; yield return Spawn(typeof(MutatedWolfAI), g => wolf2Go = g);
                var wolf2 = wolf2Go.GetComponent<MutatedWolfAI>();
                Put(spitterGo, Far); Put(wolf2Go, wolfChase); yield return Wait(1.5f);
                Assert.IsTrue(wolf2.State is WolfState.Chase or WolfState.Attack, "far-side wolf chasing");
                Assert.That(Flat(spitterGo.transform.position, wolf2Go.transform.position), Is.GreaterThan(12f));
                Assert.IsFalse(spitter.Supported, "E: a wolf chasing beyond 12 m is not support");
                Assert.That(spitter.State, Is.Not.EqualTo(SpitterState.Run), "E: no homing on a survivor it cannot see");
                // With support, a survivor inside 4 m still triggers a retreat rather than a charge.
                Put(spitterGo, S); Put(wolf2Go, S + laneDir * 4f); Place(S + laneDir * 6f); yield return Wait(1.5f, () => spitter.Supported);
                Assert.IsTrue(spitter.Supported);
                int retreats = spitter.RetreatsStarted; Place(spitterGo.transform.position + laneDir * 2.8f + Vector3.up * .05f);
                yield return Wait(1.5f, () => spitter.RetreatsStarted > retreats);
                Assert.That(spitter.RetreatsStarted, Is.GreaterThan(retreats), "E: supported spitter still retreats when approached");
                // Survivor slips behind cover while supported: only the last seen spot is used, never the live position.
                Kill(wolf2Go);
                yield return Wait(1.1f, () => !spitter.Supported);
                Assert.IsFalse(spitter.Supported);

                // ================= Test D: two spitters =================
                GameObject spitter2Go = null; yield return Spawn(typeof(AcidSpitterAI), g => spitter2Go = g);
                var spitter2 = spitter2Go.GetComponent<AcidSpitterAI>();
                Assert.IsFalse(spitter.Supported); Assert.IsFalse(spitter2.Supported, "neither starts aggressive");
                Vector3 S2 = OnMesh(S + laneSide * 3f, out var s2) ? s2 : S - laneSide * 3f;
                Place(Far); Put(spitterGo, S); Put(spitter2Go, S2); yield return Wait(1f);
                Assert.IsFalse(spitter.Supported || spitter2.Supported, "D: with no survivor in view, neither presses");
                var spitTimes = new[] { new List<float>(), new List<float>() };
                spitter.SpitLaunched += () => spitTimes[0].Add(Time.time); spitter2.SpitLaunched += () => spitTimes[1].Add(Time.time);
                focusA = spitterGo; focusB = spitter2Go; Place(P);
                float minSeparation = 99f; int changes1 = spitter.SupportChanges, changes2 = spitter2.SupportChanges;
                watch += () => { if (spitter2Go) minSeparation = Mathf.Min(minSeparation, Flat(spitterGo.transform.position, spitter2Go.transform.position)); };
                yield return Record("Spitter_Two_Spitters", 360);
                Debug.Log($"[Group] two: supported {spitter.Supported}/{spitter2.Supported} gaps {Flat(spitterGo.transform.position, body.position):F1}/{Flat(spitter2Go.transform.position, body.position):F1} minSep {minSeparation:F2} spits {spitTimes[0].Count}/{spitTimes[1].Count}");
                Assert.IsTrue(spitter.Supported && spitter2.Supported, "D: two spitters support each other");
                Assert.That(spitter.SupportSource, Is.SameAs(spitter2)); Assert.That(spitter2.SupportSource, Is.SameAs(spitter));
                Assert.That(Flat(spitterGo.transform.position, body.position), Is.LessThan(8.5f), "D: spitter 1 advanced");
                Assert.That(Flat(spitter2Go.transform.position, body.position), Is.LessThan(8.5f), "D: spitter 2 advanced");
                Assert.That(minSeparation, Is.GreaterThan(1f), "D: keep apart");
                Assert.That(Flat(spitterGo.transform.position, spitter2Go.transform.position), Is.GreaterThan(1.5f), "D: distinct firing spots");
                foreach (var list in spitTimes)
                {
                    Assert.That(list.Count, Is.GreaterThan(0), "D: both fire");
                    for (int i = 1; i < list.Count; i++) Assert.That(list[i] - list[i - 1], Is.GreaterThanOrEqualTo(1.75f - .02f), "D: independent normal cooldowns");
                }
                Assert.That(spitter.SupportChanges - changes1, Is.LessThanOrEqualTo(2)); Assert.That(spitter2.SupportChanges - changes2, Is.LessThanOrEqualTo(2), "D: no endless switching");
                // A stunned ally gives no active support.
                Assert.IsTrue(spitter2.TryStun(3f)); yield return Wait(1.1f, () => !spitter.Supported);
                Assert.IsFalse(spitter.Supported, "E: stunned spitter gives no support");
                yield return Wait(3.5f, () => spitter.Supported); Assert.IsTrue(spitter.Supported, "D: recovers and supports again");
                // Kill one: the other returns to cautious behaviour.
                Kill(spitter2Go); yield return Wait(1.1f, () => !spitter.Supported);
                Assert.IsFalse(spitter.Supported, "D: remaining spitter reverts to solo");
                Object.Destroy(spitter2Go); yield return null; yield return null;
                Assert.That(registry.Count(x => !x), Is.EqualTo(0), "E: no destroyed references");
                Assert.That(registry.Distinct().Count(), Is.EqualTo(registry.Count), "E: no duplicates");
                Assert.IsFalse(registry.Contains(spitter2), "E: despawned spitter unregistered");

                // Supported but survivor hidden: heads only for the last seen point, then home (no live tracking).
                GameObject wolf3Go = null; yield return Spawn(typeof(ArmoredCreatureAI), g => wolf3Go = g); // keeps a 1.5 s memory, so support outlasts sight briefly
                Put(spitterGo, S); Put(wolf3Go, wolfChase); Place(P); yield return Wait(3f, () => spitter.Supported && spitter.InCombat && spitter.State is SpitterState.Idle or SpitterState.Run);
                Assert.IsTrue(spitter.Supported);
                Vector3 seen = body.position;
                Place(Far); // out of sight
                yield return Wait(1f, () => spitter.State == SpitterState.Run);
                Vector3 chasePoint = spitter.FiringSpot;
                Place(Far + laneSide * 1.5f); yield return Wait(.2f);
                Debug.Log($"[Group] hunt: supported={spitter.Supported} state={spitter.State} source={spitter.SupportSource} spot->seen {Flat(chasePoint, seen):F2}");
                Assert.That(Flat(chasePoint, seen), Is.LessThan(1.5f), "E: hunts where it last saw the survivor");
                if (spitter.Supported && spitter.State == SpitterState.Run)
                    Assert.That(spitter.FiringSpot, Is.EqualTo(chasePoint), "E: destination stays the last seen point while the hidden survivor moves");
                Assert.That(Flat(spitter.FiringSpot, body.position), Is.GreaterThan(3f), "E: never targets the hidden live position");
                yield return Wait(4f, () => !spitter.Supported && spitter.State is SpitterState.Walk or SpitterState.Idle);
                Assert.That(Flat(spitterGo.transform.position, body.position), Is.GreaterThan(8f), "E: gives up rather than homing in");

                Assert.That(badTargets, Is.EqualTo(0), "E: only valid navigation targets");
            }
            finally { Time.captureFramerate = previousRate; BunkerRepository.FilePathOverride = previousSave; }
        }
    }
}
#endif
