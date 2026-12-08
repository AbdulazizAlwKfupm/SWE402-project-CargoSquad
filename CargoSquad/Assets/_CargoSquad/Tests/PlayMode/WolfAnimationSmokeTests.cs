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
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// Animation Task 6: production Mutated Wolf locomotion, bite sync, 3 s stun hold and recovery.
    public sealed class WolfAnimationSmokeTests
    {
        [UnityTest]
        public IEnumerator WolfChaseBiteStunAndRecovery()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            bool record = File.Exists("Temp/CharacterArt/wolf-record");
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Wolf-" + Guid.NewGuid() + ".json");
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
                IEnumerator Frames(float seconds, Action each = null)
                {
                    float until = Time.time + seconds;
                    while (Time.time < until) { yield return new WaitForEndOfFrame(); each?.Invoke(); }
                }
                Place(new Vector3(0f, 1f, -7f));
                yield return Frames(.5f);

                // ---- Spawn the production wolf through the director.
                var entry = director.Entries.First(e => e.prefab && e.prefab.GetComponent<MutatedWolfAI>());
                entry.weight = 1;
                bool spawned = false;
                for (int attempt = 0; attempt < 25 && !spawned; attempt++) { spawned = director.TrySpawnOne(); if (!spawned) yield return null; }
                entry.weight = 0;
                Assert.IsTrue(spawned, "wolf spawned");
                var enemy = director.ActiveEnemies.Last();
                var wolf = enemy.GetComponent<MutatedWolfAI>();
                var view = enemy.GetComponent<PixelWolfAnimation>();
                var agent = enemy.GetComponent<NavMeshAgent>();
                var wolfHealth = enemy.GetComponent<Health>();
                var animator = enemy.GetComponentInChildren<Animator>();
                var effects = enemy.GetComponent<MonsterAttackEffects>();
                Assert.IsNotNull(wolf); Assert.IsNotNull(view); Assert.IsNotNull(effects);
                var slashes = (LineRenderer[])typeof(MonsterAttackEffects).GetField("slashes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(effects);
                bool SlashVisible() => slashes.Any(s => s && s.enabled);
                var paws = animator.GetComponentsInChildren<Transform>().Where(t => t.name is "FrontToesL" or "FrontToesR" or "HindToesL" or "HindToesR").ToArray();
                Assert.AreEqual(4, paws.Length, "paw bones");

                // Unchanged combat values.
                Assert.AreEqual(1.65f, wolf.AttackRange, 1e-4f, "attack range");
                Assert.AreEqual(1.4f, wolf.AttackCooldown, 1e-4f, "cooldown");
                Assert.AreEqual(15f, wolf.BiteDamage, 1e-4f, "bite damage");
                Assert.AreEqual(1f, wolf.BiteDuration, 1e-4f, "bite duration");
                Assert.AreEqual(.45f, wolf.BiteImpactTime, 1e-4f, "contact time");
                Assert.AreEqual(view.BiteSnapAfterStart, wolf.BiteImpactTime, .005f, "jaw snap scheduled on contact");

                // ---- Chase, then stop near the survivor without running in place.
                Assert.IsTrue(agent.Warp(new Vector3(0f, 0f, 0f)), "warp");
                float runningChase = 0f, standingChase = 0f, standingRun = 0f, wrongGait = 0f;
                Action chaseFrame = () =>
                {
                    if (playerHealth.Current < 60f) playerHealth.Restore(playerHealth.Maximum);
                    if (wolf.State != WolfState.Chase) return;
                    float v = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
                    if (v > 3.5f) { runningChase += Time.deltaTime; if (!view.PlayingRun) wrongGait += Time.deltaTime; }
                    if (v < .05f && view.LocomotionSpeed < .15f) { standingChase += Time.deltaTime; if (view.PlayingRun) standingRun += Time.deltaTime; }
                };
                if (record) yield return Record(enemy.transform, actor.transform, "Wolf_Chase_Stop", 200, chaseFrame, 2.4f);
                yield return Frames(4f, chaseFrame);
                Assert.Greater(runningChase, .3f, "wolf chased");
                Assert.Less(wrongGait, .12f, "runs while actually chasing");
                Assert.Greater(standingChase, .15f, "wolf stood waiting near the survivor");
                Assert.Less(standingRun, .05f, "no running in place");

                // ---- Bite: jaw shut on the contact frame, confirmed VFX on a hit.
                playerHealth.Restore(playerHealth.Maximum);
                float contactClipTime = -1f, hpAtStart = 0f;
                bool hitConfirmed = false, contactSeen = false;
                Action onContact = () =>
                {
                    var info = animator.GetCurrentAnimatorStateInfo(0);
                    contactClipTime = info.IsName("Bite") ? info.normalizedTime * info.length : -1f;
                    contactSeen = true;
                };
                wolf.BiteContact += onContact;
                float deadline = Time.time + 4f;
                while (wolf.State == WolfState.Attack && Time.time < deadline) yield return null;
                while (wolf.State != WolfState.Attack && Time.time < deadline) { if (playerHealth.Current < 60f) playerHealth.Restore(playerHealth.Maximum); yield return null; }
                Assert.AreEqual(WolfState.Attack, wolf.State, "bite started");
                hpAtStart = playerHealth.Current;
                Action biteFrame = () =>
                {
                    if (contactSeen && !hitConfirmed) hitConfirmed = playerHealth.Current < hpAtStart && SlashVisible();
                    Assert.IsTrue(wolf.State != WolfState.Attack || view.PlayingBite, "bite clip during attack");
                };
                if (record) yield return Record(enemy.transform, actor.transform, "Wolf_Bite", 70, biteFrame, 1.6f);
                yield return Frames(1.1f, biteFrame);
                Assert.IsTrue(contactSeen, "contact fired");
                Assert.AreEqual(.4667f, contactClipTime, 1.6f / 60f, "jaw shut at contact (clip time)");
                Assert.IsTrue(hitConfirmed, "confirmed bite shows crimson VFX");

                // ---- Missed bite: contact cue, no damage, no hit VFX.
                contactSeen = false;
                deadline = Time.time + 4f;
                while (wolf.State == WolfState.Attack && Time.time < deadline) yield return null;
                contactSeen = false;
                while (wolf.State != WolfState.Attack && Time.time < deadline) { if (playerHealth.Current < 60f) playerHealth.Restore(playerHealth.Maximum); yield return null; }
                Assert.AreEqual(WolfState.Attack, wolf.State, "second bite started");
                float hpMiss = playerHealth.Current;
                Place(actor.transform.position + (actor.transform.position - enemy.transform.position).normalized * 3f);
                bool missVfx = false;
                yield return Frames(.7f, () => missVfx |= SlashVisible());
                Assert.IsTrue(contactSeen, "miss still reaches the contact frame");
                Assert.AreEqual(hpMiss, playerHealth.Current, .001f, "miss deals no damage");
                Assert.IsFalse(missVfx, "no contact VFX on a miss");
                wolf.BiteContact -= onContact;
                yield return Frames(.5f);

                // ---- Hurt reaction still plays.
                wolfHealth.ApplyDamage(1f);
                yield return Frames(.05f);
                Assert.IsTrue(view.PlayingHurt || wolf.State == WolfState.Attack, "hurt reaction");

                // ---- Medic stun: visibly stunned for the full 3 s, sway loops, paws grounded, smooth recovery.
                float stunnedAt = -1f;
                for (int shot = 0; shot < 8 && stunnedAt < 0f; shot++)
                {
                    if (playerHealth.Current < 60f) playerHealth.Restore(playerHealth.Maximum);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                    Vector3 p = enemy.transform.position; p.y = 0f;
                    if (weapon.Magazine == 0) { weapon.TryReload(); yield return Frames(weapon.Definition.reloadDuration + .2f); }
                    if (weapon.AimAtScreen(camera.WorldToScreenPoint(p)) && weapon.TryFire() && wolf.State == WolfState.Stunned) stunnedAt = Time.time;
                    else yield return Frames(.5f);
                }
                Assert.Greater(stunnedAt, 0f, "Medic stun landed");
                float holdMin = float.MaxValue, holdMax = float.MinValue, maxPaw = 0f, endedAt = -1f, recoveredVisual = -1f;
                bool notStunnedVisual = false;
                float coast = 0f;
                Vector3 anchor = enemy.transform.position;
                Action stunFrame = () =>
                {
                    float t = Time.time - stunnedAt;
                    if (wolf.State == WolfState.Stunned)
                    {
                        if (t > .1f && !view.PlayingStunned) notStunnedVisual = true;
                        if (view.StunHoldLooping)
                        {
                            var info = animator.GetCurrentAnimatorStateInfo(0);
                            holdMin = Mathf.Min(holdMin, info.normalizedTime); holdMax = Mathf.Max(holdMax, info.normalizedTime);
                        }
                        foreach (var paw in paws) maxPaw = Mathf.Max(maxPaw, paw.position.y - enemy.transform.position.y);
                        // Unchanged AI: a wolf stunned mid-stride coasts while the agent decelerates; it is held after that.
                        if (t < .4f) { coast += Vector3.ProjectOnPlane(enemy.transform.position - anchor, Vector3.up).magnitude; anchor = enemy.transform.position; }
                        else Assert.Less(Vector3.ProjectOnPlane(anchor - enemy.transform.position, Vector3.up).magnitude, .03f, "held in place");
                    }
                    else
                    {
                        if (endedAt < 0f) endedAt = Time.time;
                        if (recoveredVisual < 0f && !view.PlayingStunned) recoveredVisual = Time.time;
                    }
                };
                if (record) yield return Record(enemy.transform, actor.transform, "Wolf_Stun_Recovery", 230, stunFrame, 1.6f);
                yield return Frames(Mathf.Max(0f, 3.8f - (Time.time - stunnedAt)), stunFrame);
                Assert.IsFalse(notStunnedVisual, "stunned clip held for the whole stun");
                Assert.That(endedAt - stunnedAt, Is.InRange(2.98f, 3.1f), "stun length unchanged");
                Assert.Greater(holdMax - holdMin, .3f, "held stun keeps moving instead of freezing on the last frame");
                Assert.Less(maxPaw, .2f, "paws stay grounded");
                Assert.That(recoveredVisual - endedAt, Is.InRange(0f, .05f), "visual recovery follows the real stun end");
                Assert.IsFalse(wolf.TryStun(3f), "post-stun immunity kept");

                // ---- Death animation unchanged.
                wolfHealth.ApplyDamage(wolfHealth.Maximum);
                yield return Frames(.2f);
                Assert.IsTrue(view.PlayingDeath, "death clip");
                Assert.AreEqual(1f, animator.speed, 1e-4f, "death at authored rate");
                Debug.Log($"Wolf: chased {runningChase:F2}s, stood {standingChase:F2}s (run-in-place {standingRun:F2}s), contact clip time {contactClipTime:F3}s, stun {endedAt - stunnedAt:F2}s, hold range {holdMin:F2}-{holdMax:F2}, max paw {maxPaw:F2} m, stun coast {coast:F2} m.");
            }
            finally
            {
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
            }
        }

        static IEnumerator Record(Transform wolf, Transform player, string name, int frames, Action perFrame, float size)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(480, 360, 24);
            var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Enemies/WolfAnimationReview/" + name);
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
                        Vector3 focus = (wolf.position + player.position) * .5f;
                        camera.transform.position = focus + Vector3.up * .5f - camera.transform.forward * 30f;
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
