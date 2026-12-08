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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// Monster AI Task 1: the wolf investigates where a real gunshot happened at ~3 m/s, searches, and returns.
    public sealed class WolfGunshotInvestigationTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;
        static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);
        static bool Call(object o, string method) => (bool)o.GetType().GetMethod(method, Any).Invoke(o, null);
        static float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;
        const string Review = "../ArtSource/Enemies/WolfGunshotReview/";

        [UnityTest]
        public IEnumerator WolfInvestigatesTheGunshotOriginSearchesAndReturns()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            Mouse mouse = null;
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Gunshot-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession(); DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity", new LoadSceneParameters(LoadSceneMode.Single));
                yield return null; yield return null;
                mouse = InputSystem.AddDevice<Mouse>();
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                foreach (var e in director.Entries) { e.weight = 0; e.unlockAfterSeconds = 0; }
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Scout); selection.StartSelectedCharacter();
                yield return null; yield return null;
                var actor = selection.ActiveVisual.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>(); var weapon = actor.GetComponent<PlayerWeapon>(); var hp = actor.GetComponent<Health>();
                var camera = Camera.main; var ground = Get<BoxCollider>(director, "ground").bounds;

                // 9. Weapon noise radii unchanged.
                Assert.That(weapon.GetDefinition(SurvivorKind.Navy).noiseRadius, Is.EqualTo(22f));
                Assert.That(weapon.GetDefinition(SurvivorKind.Heavy).noiseRadius, Is.EqualTo(20f));
                Assert.That(weapon.GetDefinition(SurvivorKind.Scout).noiseRadius, Is.EqualTo(14f));
                Assert.That(weapon.GetDefinition(SurvivorKind.Medic).noiseRadius, Is.EqualTo(9f));
                Assert.That(weapon.Definition.burstCount, Is.EqualTo(3));

                void Place(Vector3 at) { body.position = at; body.transform.position = at; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
                IEnumerator Wait(float seconds, Func<bool> until = null, Action each = null)
                {
                    float end = Time.time + seconds;
                    while (Time.time < end && (until == null || !until())) { yield return null; each?.Invoke(); if (hp.Current < 60f) hp.Restore(hp.Maximum); }
                }
                bool Spot(Vector3 centre, float min, float max, Func<bool> ok, out Vector3 found)
                {
                    var rng = new System.Random(11);
                    for (int i = 0; i < 800; i++)
                    {
                        double a = rng.NextDouble() * Math.PI * 2, r = min + rng.NextDouble() * (max - min);
                        var p = centre + new Vector3((float)Math.Cos(a), 0, (float)Math.Sin(a)) * (float)r;
                        if (!ground.Contains(new Vector3(p.x, ground.center.y, p.z)) || !NavMesh.SamplePosition(p, out var hit, .5f, NavMesh.AllAreas)) continue;
                        Place(hit.position + Vector3.up * .05f);
                        if (ok()) { found = hit.position + Vector3.up * .05f; return true; }
                    }
                    found = default; return false;
                }
                // A real Scout click: three rounds through the production burst path.
                IEnumerator Burst()
                {
                    weapon.RestoreAmmo(30, 60);
                    var aim = new MouseState { position = (Vector2)camera.WorldToScreenPoint(body.position + Vector3.forward * 4f) };
                    mouse.MakeCurrent(); InputSystem.QueueStateEvent(mouse, aim); yield return null; yield return new WaitForSeconds(.3f);
                    InputSystem.QueueStateEvent(mouse, aim.WithButton(MouseButton.Left)); yield return null; yield return null;
                    InputSystem.QueueStateEvent(mouse, aim); yield return new WaitForSeconds(.45f);
                }
                // Production 45° gameplay framing on a fixed focus, every other frame to PNG.
                IEnumerator Record(string name, int frames, Transform subject, Func<Vector3> focus, Action perFrame)
                {
                    var target = RenderTexture.GetTemporary(480, 360, 24); var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
                    string folder = Path.GetFullPath(Review + name); if (Directory.Exists(folder)) Directory.Delete(folder, true); Directory.CreateDirectory(folder);
                    try
                    {
                        for (int i = 0; i < frames; i++)
                        {
                            yield return new WaitForEndOfFrame(); perFrame?.Invoke(); if (hp.Current < 60f) hp.Restore(hp.Maximum);
                            if (i % 2 != 0) continue;
                            var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
                            var oldPos = camera.transform.position; var oldRot = camera.transform.rotation; float oldSize = camera.orthographicSize;
                            try
                            {
                                camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                                camera.transform.position = focus() + Vector3.up * .6f - camera.transform.forward * 30f;
                                // Review framing only: hide roof-height geometry over the wolf (like the game's occupied-room roof fade).
                                var hidden = new System.Collections.Generic.List<Renderer>();
                                Vector3 at = subject.position;
                                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                                    if (r.enabled && r.bounds.min.y > at.y + 2.2f && Flat(r.bounds.ClosestPoint(at), at) < 7f) { r.enabled = false; hidden.Add(r); }
                                camera.orthographicSize = 6.5f; camera.targetTexture = target; camera.Render();
                                foreach (var r in hidden) r.enabled = true;
                                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                                File.WriteAllBytes(Path.Combine(folder, $"{i / 2:D3}.png"), pixels.EncodeToPNG());
                            }
                            finally { camera.targetTexture = oldTarget; camera.transform.SetPositionAndRotation(oldPos, oldRot); camera.orthographicSize = oldSize; RenderTexture.active = oldActive; }
                        }
                    }
                    finally { RenderTexture.ReleaseTemporary(target); Object.Destroy(pixels); }
                }

                // 11. Task 0 approach is intact: spawn walks at patrol pace to a fixed area, not as a gunshot.
                Vector3 survivorAtSpawn = actor.transform.position;
                director.Entries.First(e => e.prefab.GetComponent<MutatedWolfAI>()).weight = 1;
                bool spawned = false; for (int i = 0; i < 25 && !spawned; i++) { spawned = director.TrySpawnOne(); if (!spawned) yield return null; }
                foreach (var e in director.Entries) e.weight = 0;
                Assert.IsTrue(spawned, "wolf spawned");
                var wolfGo = director.ActiveEnemies.Last(); var wolf = wolfGo.GetComponent<MutatedWolfAI>(); var agent = wolfGo.GetComponent<NavMeshAgent>();
                yield return null; yield return null;
                Assert.That(Get<float>(wolf, "detectionRange"), Is.EqualTo(8f)); Assert.That(Get<float>(wolf, "patrolSpeed"), Is.EqualTo(1.5f));
                Assert.That(Get<float>(wolf, "chaseSpeed"), Is.EqualTo(4.5f)); Assert.That(Get<float>(wolf, "investigateSpeed"), Is.EqualTo(3f));
                Assert.That(Get<float>(wolf, "biteDamage"), Is.EqualTo(15f)); Assert.That(Get<float>(wolf, "maximumStunDuration"), Is.EqualTo(3f));
                Assert.That(wolf.State, Is.EqualTo(WolfState.Investigate)); Assert.IsFalse(wolf.InvestigatingNoise, "approach is not a gunshot");
                Assert.That(agent.speed, Is.EqualTo(1.5f).Within(.01f), "approach keeps patrol pace");
                Vector3 area = wolf.LastKnownPosition; Assert.That(Flat(area, survivorAtSpawn), Is.LessThanOrEqualTo(6f));

                // 1-2. A burst beyond Scout's 14 m noise radius is not heard.
                Assert.IsTrue(Spot(wolfGo.transform.position, 17f, 26f, () => !Call(wolf, "CanSeeTarget"), out _), "out-of-earshot spot");
                int started = wolf.NoiseInvestigationsStarted; int shots = 0; weapon.Fired += () => shots++;
                yield return Burst();
                Assert.That(shots, Is.EqualTo(3), "three real rounds");
                Assert.That(wolf.NoiseInvestigationsStarted, Is.EqualTo(started), "out of range: not heard"); Assert.IsFalse(wolf.InvestigatingNoise);

                // 1, 3, 8. A burst inside 14 m (but beyond 8 m sight, out of view) is heard once and investigated at its origin.
                Assert.IsTrue(Spot(wolfGo.transform.position, 10f, 13f, () => !Call(wolf, "CanSeeTarget") && Flat(actor.transform.position, wolfGo.transform.position) > 9f, out var shotSpot), "in-earshot spot");
                shots = 0; yield return Burst();
                Assert.That(shots, Is.EqualTo(3));
                Assert.That(wolf.NoiseInvestigationsStarted, Is.EqualTo(started + 1), "one investigation per burst (3 rounds coalesced)");
                Assert.IsTrue(wolf.InvestigatingNoise); Vector3 heard = wolf.LastKnownPosition;
                Assert.That(Flat(heard, shotSpot), Is.LessThan(2.1f), "investigates the gunshot origin");

                // 4-5. The survivor slips away out of sight; the wolf keeps the original location and moves at ~3 m/s.
                Assert.IsTrue(Spot(shotSpot, 18f, 30f, () => !Call(wolf, "CanSeeTarget") && Flat(actor.transform.position, heard) > 14f, out _), "escape spot");
                float fast = 0f, sampled = 0f, peak = 0f;
                yield return Record("Wolf_Gunshot_Investigation", 150, wolfGo.transform, () => (wolfGo.transform.position + heard) * .5f, () =>
                {
                    if (wolf.State != WolfState.Investigate) return;
                    float v = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude; peak = Mathf.Max(peak, v);
                    sampled += Time.deltaTime; if (v > 2.5f) fast += Time.deltaTime;
                });
                Assert.That(wolf.LastKnownPosition, Is.EqualTo(heard), "destination not updated to the moved survivor");
                Assert.That(peak, Is.InRange(2.6f, 3.15f), "investigation pace ~3 m/s (chase is 4.5)");
                Assert.Greater(fast, .5f, "moved with purpose");
                Assert.That(agent.speed, wolf.State == WolfState.Investigate ? Is.EqualTo(3f).Within(.01f) : Is.GreaterThan(0f));

                // 7. Nothing found: Search, then Return toward the encounter area.
                yield return Wait(12f, () => wolf.State == WolfState.Search);
                Assert.That(wolf.State, Is.EqualTo(WolfState.Search), "searches at the gunshot spot");
                Assert.That(Flat(wolfGo.transform.position, heard), Is.LessThan(3f), "reached the gunshot spot");
                bool returned = false;
                yield return Record("Wolf_Investigate_Search_Return", 300, wolfGo.transform, () => wolfGo.transform.position, () => returned |= wolf.State is WolfState.Return or WolfState.Idle or WolfState.Patrol);
                yield return Wait(4f, () => returned |= wolf.State is WolfState.Return or WolfState.Idle or WolfState.Patrol);
                Assert.IsTrue(returned, "returns after a fruitless search");
                Assert.That(Get<Vector3>(wolf, "home"), Is.EqualTo(area), "returns to the Task 0 encounter area");

                // Returning wolves still answer a genuine nearby gunshot.
                yield return Wait(1f, () => wolf.State == WolfState.Return);
                Assert.IsTrue(Spot(wolfGo.transform.position, 9.5f, 13f, () => !Call(wolf, "CanSeeTarget") && Flat(actor.transform.position, wolfGo.transform.position) > 9f, out var secondSpot), "second shot spot");
                int before = wolf.NoiseInvestigationsStarted; yield return Burst();
                Assert.That(wolf.NoiseInvestigationsStarted, Is.EqualTo(before + 1)); Assert.IsTrue(wolf.InvestigatingNoise);
                Assert.That(Flat(wolf.LastKnownPosition, secondSpot), Is.LessThan(2.1f), "a new location updates the investigation");

                // 6 & 10. Genuine sight -> Chase; noise does not interrupt Chase or a bite.
                Assert.IsTrue(Spot(wolfGo.transform.position, 3f, 6f, () => Call(wolf, "CanSeeTarget"), out _), "visible spot");
                yield return Wait(1f, () => wolf.State is WolfState.Chase or WolfState.Attack);
                Assert.IsTrue(wolf.State is WolfState.Chase or WolfState.Attack, "chases on sight");
                before = wolf.NoiseInvestigationsStarted; yield return Burst();
                Assert.IsTrue(wolf.State is WolfState.Chase or WolfState.Attack, "gunshot does not interrupt a chase");
                yield return Wait(6f, () => wolf.State == WolfState.Attack);
                Assert.That(wolf.State, Is.EqualTo(WolfState.Attack));
                wolf.HearNoise(new GameplayNoise(actor.transform.position, 14f));
                Assert.That(wolf.State, Is.EqualTo(WolfState.Attack), "a duplicate noise does not cancel a bite");
                Assert.That(wolf.NoiseInvestigationsStarted, Is.EqualTo(before), "no investigation while chasing or biting");

                // 10. Stun priority, then existing recovery (Search).
                yield return Wait(2f, () => wolf.State == WolfState.Chase);
                Assert.IsTrue(wolf.TryStun(3f)); wolf.HearNoise(new GameplayNoise(wolfGo.transform.position + Vector3.right * 3f, 14f));
                Assert.That(wolf.State, Is.EqualTo(WolfState.Stunned), "stays stunned when hearing a shot");
                yield return Wait(3.3f, () => wolf.State != WolfState.Stunned);
                Assert.That(wolf.State, Is.Not.EqualTo(WolfState.Stunned), "recovers after the 3 s stun");

                // 10. Death ignores noise.
                wolfGo.GetComponent<Health>().ApplyDamage(10000f); yield return null;
                before = wolf.NoiseInvestigationsStarted; wolf.HearNoise(new GameplayNoise(wolfGo.transform.position, 14f));
                Assert.That(wolf.State, Is.EqualTo(WolfState.Death)); Assert.That(wolf.NoiseInvestigationsStarted, Is.EqualTo(before));
                Debug.Log($"[Gunshot] peak investigate speed {peak:F2} m/s, fast {fast:F2}s of {sampled:F2}s, heard {Flat(heard, shotSpot):F2} m from the shot.");
            }
            finally
            {
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                Time.captureFramerate = previousRate; BunkerRepository.FilePathOverride = previousSave;
            }
        }
    }
}
#endif
