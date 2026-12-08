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
    /// Final monster polish: wolf halts on stun (no sliding); Acid Spitter melee pose matches its contact frame.
    public sealed class MonsterPolishSmokeTests
    {
        static T Private<T>(object target, string field) =>
            (T)target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);

        [UnityTest]
        public IEnumerator WolfStunNoSlidingAndSpitterMeleeSync()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            bool record = File.Exists("Temp/CharacterArt/polish-record");
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Polish-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                foreach (var e in director.Entries) { e.weight = 0; e.unlockAfterSeconds = 0; }
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Medic);
                selection.StartSelectedCharacter();
                yield return null;
                yield return null;
                var actor = selection.ActiveVisual.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>();
                var weapon = actor.GetComponent<PlayerWeapon>();
                var playerHealth = actor.GetComponent<Health>();
                var camera = Camera.main;
                void Place(Vector3 at) { body.position = at; body.transform.position = at; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
                void Heal() { if (playerHealth.Current < 70f) playerHealth.Restore(playerHealth.Maximum); }
                IEnumerator Frames(float seconds, Action each = null)
                {
                    float until = Time.time + seconds;
                    while (Time.time < until) { yield return new WaitForEndOfFrame(); Heal(); each?.Invoke(); }
                }
                IEnumerator Spawn(Type ai, Action<GameObject> done)
                {
                    var entry = director.Entries.First(e => e.prefab && e.prefab.GetComponent(ai));
                    entry.weight = 1;
                    bool ok = false;
                    for (int i = 0; i < 25 && !ok; i++) { ok = director.TrySpawnOne(); if (!ok) yield return null; }
                    entry.weight = 0;
                    Assert.IsTrue(ok, ai.Name + " spawned");
                    done(director.ActiveEnemies.Last());
                }
                float Flat(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

                // ===================== Wolf =====================
                Place(new Vector3(0f, 1f, -7f));
                yield return Frames(.4f);
                GameObject wolfGo = null;
                yield return Spawn(typeof(MutatedWolfAI), g => wolfGo = g);
                var wolf = wolfGo.GetComponent<MutatedWolfAI>();
                var agent = wolfGo.GetComponent<NavMeshAgent>();
                var view = wolfGo.GetComponent<PixelWolfAnimation>();
                Assert.AreEqual(4.5f, Private<float>(wolf, "chaseSpeed"), 1e-4f, "chase speed");
                Assert.AreEqual(3f, Private<float>(wolf, "maximumStunDuration"), 1e-4f, "stun cap");
                Assert.AreEqual(2f, Private<float>(wolf, "stunRecoveryImmunity"), 1e-4f, "immunity");
                float acceleration = agent.acceleration;

                // Drift over the whole stun, measured from the stun frame.
                IEnumerator MeasureStun(string label, float stunnedAt, Action<float, float> result, string gif)
                {
                    Vector3 anchor = wolfGo.transform.position;
                    float drift = 0f, endedAt = -1f;
                    Action frame = () =>
                    {
                        if (wolf.State == WolfState.Stunned) drift = Mathf.Max(drift, Flat(anchor, wolfGo.transform.position));
                        else if (endedAt < 0f) endedAt = Time.time;
                        if (wolf.State == WolfState.Stunned && Time.time - stunnedAt > .1f) Assert.IsTrue(view.PlayingStunned, label + " stunned clip");
                    };
                    if (gif != null) yield return Record(wolfGo.transform, actor.transform, gif, 200, frame, 1.8f);
                    yield return Frames(Mathf.Max(0f, 3.3f - (Time.time - stunnedAt)), frame);
                    result(drift, endedAt - stunnedAt);
                }

                // 1) Stunned at full chase speed (the same authoritative transition the Medic pistol calls).
                Assert.IsTrue(agent.Warp(new Vector3(0f, 0f, 3f)), "wolf warp");
                float deadline = Time.time + 4f;
                while (!(wolf.State == WolfState.Chase && Flat(agent.velocity, Vector3.zero) > 4.3f) && Time.time < deadline) { Heal(); yield return null; }
                float runSpeed = Flat(agent.velocity, Vector3.zero);
                Assert.Greater(runSpeed, 4.3f, "running at chase speed");
                Assert.IsTrue(wolf.TryStun(weapon.Definition.stunDuration), "running stun");
                float runStun = Time.time, runDrift = 0f, runLength = 0f;
                yield return MeasureStun("running", runStun, (d, l) => { runDrift = d; runLength = l; }, record ? "Wolf_Stun_NoSliding" : null);
                Assert.Less(runDrift, .03f, "no sliding after a running stun");
                Assert.That(runLength, Is.InRange(2.98f, 3.1f), "3 s stun");
                Assert.IsFalse(wolf.TryStun(3f), "post-stun immunity");
                Assert.AreEqual(acceleration, agent.acceleration, 1e-4f, "acceleration untouched");
                // Recovery: chases again.
                Vector3 recoveredAt = wolfGo.transform.position;
                float resumedSpeed = 0f;
                bool reached = false;
                yield return Frames(2f, () =>
                {
                    resumedSpeed = Mathf.Max(resumedSpeed, Flat(agent.velocity, Vector3.zero));
                    reached |= wolf.State == WolfState.Attack || Flat(recoveredAt, wolfGo.transform.position) > .5f;
                });
                Assert.IsTrue(reached, "wolf resumes chasing");

                // 2) Stunned while standing still, by a real Medic pistol hit.
                deadline = Time.time + 6f;
                while (Time.time < deadline && !(wolf.State == WolfState.Chase && Flat(agent.velocity, Vector3.zero) < .05f && Time.time > runStun + 5.1f))
                { Heal(); yield return null; }
                float stillStun = -1f;
                for (int shot = 0; shot < 8 && stillStun < 0f; shot++)
                {
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    Vector3 p = wolfGo.transform.position; p.y = 0f;
                    if (weapon.Magazine == 0) { weapon.TryReload(); yield return Frames(weapon.Definition.reloadDuration + .2f); }
                    if (weapon.AimAtScreen(camera.WorldToScreenPoint(p)) && weapon.TryFire() && wolf.State == WolfState.Stunned) stillStun = Time.time;
                    else yield return Frames(.3f);
                }
                Assert.Greater(stillStun, 0f, "Medic stun on a standing wolf");
                float stillDrift = 0f, stillLength = 0f;
                yield return MeasureStun("standing", stillStun, (d, l) => { stillDrift = d; stillLength = l; }, null);
                Assert.Less(stillDrift, .03f, "no drift on a standing stun");
                Assert.That(stillLength, Is.InRange(2.98f, 3.1f), "3 s stun");
                wolfGo.GetComponent<Health>().ApplyDamage(wolfGo.GetComponent<Health>().Maximum);
                yield return Frames(.5f);

                // ===================== Acid Spitter melee =====================
                Place(new Vector3(0f, 1f, -7f));
                yield return Frames(.4f);
                GameObject spitterGo = null;
                yield return Spawn(typeof(AcidSpitterAI), g => spitterGo = g);
                var spitter = spitterGo.GetComponent<AcidSpitterAI>();
                var sAgent = spitterGo.GetComponent<NavMeshAgent>();
                var sAnimator = spitterGo.GetComponentInChildren<Animator>();
                Assert.AreEqual(1.85f, Private<float>(spitter, "meleeReach"), 1e-4f); Assert.AreEqual(11f, Private<float>(spitter, "swipeDamage"), 1e-4f);
                Assert.AreEqual(1f, Private<float>(spitter, "swipeCooldown"), 1e-4f); Assert.AreEqual(23f / 42f, Private<float>(spitter, "contactFrame"), 1e-4f);
                Assert.AreEqual(8f / 24f, Private<float>(spitter, "launchFrame"), 1e-4f); Assert.AreEqual(14f, Private<float>(spitter, "spitDamage"), 1e-4f);
                Assert.AreEqual(23f / 30f, spitter.MeleeContactTime, .002f, "melee contact still frame 23 at 30 fps");

                float meleeStart = -1f, contactAt = -1f, contactPose = -1f, hpBefore = 0f, hpAfter = 0f;
                SpitterState last = spitter.State;
                Action watch = () =>
                {
                    Heal();
                    if (spitter.State != last) { if (spitter.State == SpitterState.MeleeSwipe) meleeStart = Time.time; last = spitter.State; }
                };
                spitter.SwipeContact += () =>
                {
                    if (contactAt >= 0f) return;
                    contactAt = Time.time - meleeStart;
                    var info = sAnimator.GetCurrentAnimatorStateInfo(0);
                    contactPose = info.IsName("MeleeSwipe") ? info.normalizedTime : -2f;
                    hpBefore = playerHealth.Current;
                };
                // Survivor right in front of the spitter, inside melee reach.
                Assert.IsTrue(sAgent.Warp(new Vector3(0f, 0f, -5.7f)), "spitter warp");
                yield return Frames(.1f);
                Action keepClose = () =>
                {
                    watch();
                    if (contactAt < 0f && spitter.State != SpitterState.MeleeSwipe)
                        Place(spitterGo.transform.position + spitterGo.transform.forward * 1.3f + Vector3.up);
                };
                if (record) yield return Record(spitterGo.transform, actor.transform, "Spitter_Melee", 120, keepClose, 1.7f);
                deadline = Time.time + 6f;
                while (contactAt < 0f && Time.time < deadline) { keepClose(); yield return null; }
                yield return null;
                hpAfter = playerHealth.Current;
                Assert.Greater(contactAt, 0f, "melee contact");
                Assert.AreEqual(spitter.MeleeContactTime, contactAt, 1.5f / 60f + .06f, "melee contact time unchanged");
                Assert.AreEqual(spitter.MeleeImpactPose, contactPose, 1.5f / 42f, "claw sweeps through on contact");
                Assert.AreEqual(11f, hpBefore - hpAfter, .01f, "melee damage once");

                // Spit still releases on its approved mouth pose.
                float launchPose = -1f;
                spitter.SpitLaunched += () =>
                {
                    if (launchPose >= 0f) return;
                    var info = sAnimator.GetCurrentAnimatorStateInfo(0);
                    launchPose = info.IsName("SpitAttack") ? info.normalizedTime : -2f;
                };
                Place(spitterGo.transform.position + spitterGo.transform.forward * 5.5f + Vector3.up);
                deadline = Time.time + 8f;
                while (launchPose < 0f && Time.time < deadline) { Heal(); yield return null; }
                Assert.AreEqual(8f / 24f, launchPose, 1.5f / 24f, "spit release unchanged");
                Debug.Log($"Wolf: running stun at {runSpeed:F2} m/s drift {runDrift:F3} m (was 0.54 m), standing drift {stillDrift:F3} m, " +
                          $"stun {runLength:F2}/{stillLength:F2}s, resumed {resumedSpeed:F2} m/s. Spitter melee contact {contactAt:F3}s pose {contactPose:F3}, spit pose {launchPose:F3}.");
            }
            finally
            {
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
            }
        }

        static IEnumerator Record(Transform monster, Transform player, string name, int frames, Action perFrame, float size)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(480, 360, 24);
            var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Enemies/MonsterPolishReview/" + name);
            Directory.CreateDirectory(folder);
            try
            {
                for (int i = 0; i < frames; i++)
                {
                    yield return new WaitForEndOfFrame();
                    perFrame?.Invoke();
                    if (i % 2 != 0) continue;
                    var oldTarget = camera.targetTexture;
                    var oldActive = RenderTexture.active;
                    var oldPosition = camera.transform.position;
                    var oldRotation = camera.transform.rotation;
                    float oldSize = camera.orthographicSize;
                    try
                    {
                        camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                        Vector3 focus = (monster.position + player.position) * .5f;
                        camera.transform.position = focus + Vector3.up * .6f - camera.transform.forward * 30f;
                        camera.orthographicSize = size;
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                        File.WriteAllBytes(Path.Combine(folder, $"{i / 2:D3}.png"), pixels.EncodeToPNG());
                    }
                    finally
                    {
                        camera.targetTexture = oldTarget;
                        camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                        camera.orthographicSize = oldSize;
                        RenderTexture.active = oldActive;
                    }
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
#endif
