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
    /// Animation Task 7: production Armored Creature and Acid Spitter gait, attack sync, 3 s stun hold and recovery.
    public sealed class MonsterAnimationSmokeTests
    {
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Stunned = Animator.StringToHash("Base Layer.Stunned");
        static readonly int Hurt = Animator.StringToHash("Base Layer.Hurt");
        static readonly int Death = Animator.StringToHash("Base Layer.Death");
        const float Frame = 1f / 30f;

        static T Private<T>(object target, string field) =>
            (T)target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);

        [UnityTest]
        public IEnumerator ArmoredAndSpitterAnimationSync()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            bool record = File.Exists("Temp/CharacterArt/monster-record");
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Monsters-" + Guid.NewGuid() + ".json");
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
                // Medic stun via a real pistol shot. Returns the time the stun landed.
                IEnumerator Stun(GameObject enemy, Func<bool> stunned, Action<float> landed)
                {
                    float at = -1f;
                    for (int shot = 0; shot < 10 && at < 0f; shot++)
                    {
                        yield return new WaitForFixedUpdate();
                        yield return null;
                        Vector3 p = enemy.transform.position; p.y = 0f;
                        if (Vector3.Distance(Vector3.ProjectOnPlane(actor.transform.position, Vector3.up), p) > 3.2f)
                            Place(p + (Vector3.ProjectOnPlane(actor.transform.position, Vector3.up) - p).normalized * 2.6f + Vector3.up);
                        if (weapon.Magazine == 0) { weapon.TryReload(); yield return Frames(weapon.Definition.reloadDuration + .2f); }
                        yield return new WaitForFixedUpdate();
                        if (weapon.AimAtScreen(camera.WorldToScreenPoint(p)) && weapon.TryFire() && stunned()) at = Time.time;
                        else yield return Frames(.4f);
                    }
                    Assert.Greater(at, 0f, enemy.name + " stunned by Medic");
                    landed(at);
                }
                // Shared stun / recovery checks on the visual.
                IEnumerator CheckStun(string label, GameObject enemy, MonsterPresentation view, Animator animator, Func<bool> stunned,
                    Transform[] feet, float stunnedAt, string gif)
                {
                    float holdMin = float.MaxValue, holdMax = float.MinValue, foot = 0f, endedAt = -1f, recovered = -1f;
                    bool wrong = false;
                    Action frame = () =>
                    {
                        float t = Time.time - stunnedAt;
                        if (stunned())
                        {
                            if (t > .1f && view.Shown != Stunned) wrong = true;
                            if (view.StunLooping)
                            {
                                float n = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                                holdMin = Mathf.Min(holdMin, n); holdMax = Mathf.Max(holdMax, n);
                            }
                            foreach (var f in feet) foot = Mathf.Max(foot, f.position.y - enemy.transform.position.y);
                        }
                        else
                        {
                            if (endedAt < 0f) endedAt = Time.time;
                            if (recovered < 0f && view.Shown != Stunned) recovered = Time.time;
                        }
                    };
                    if (record) yield return Record(enemy.transform, actor.transform, gif, 230, frame, 2.1f);
                    yield return Frames(Mathf.Max(0f, 3.6f - (Time.time - stunnedAt)), frame);
                    Assert.IsFalse(wrong, label + " stunned clip shown for the whole stun");
                    Assert.That(endedAt - stunnedAt, Is.InRange(2.98f, 3.1f), label + " stun length unchanged");
                    Assert.Greater(holdMax - holdMin, .25f, label + " held stun keeps moving");
                    Assert.Less(foot, .3f, label + " feet stay grounded");
                    Assert.That(recovered - endedAt, Is.InRange(0f, .05f), label + " recovers at the real stun end");
                    Debug.Log($"{label}: stun {endedAt - stunnedAt:F2}s, hold {holdMin:F2}-{holdMax:F2}, foot {foot:F2} m.");
                }
                // Moving vs standing: never a gait clip while the agent is still, and the fast gait while moving fast.
                IEnumerator CheckGait(string label, NavMeshAgent agent, MonsterPresentation view, Func<bool> locomotion,
                    int slow, int fast, float fastSpeed, float seconds, Action extra, Func<Action, IEnumerator> recorder)
                {
                    float moving = 0f, still = 0f, inPlace = 0f, wrongFast = 0f;
                    Action frame = () =>
                    {
                        extra?.Invoke();
                        if (!locomotion()) return;
                        float v = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
                        if (v > fastSpeed) { moving += Time.deltaTime; if (view.Shown != fast) wrongFast += Time.deltaTime; }
                        if (v < .03f && view.Speed < .08f) { still += Time.deltaTime; if (view.Shown == slow || view.Shown == fast) inPlace += Time.deltaTime; }
                    };
                    if (recorder != null) yield return recorder(frame);
                    yield return Frames(seconds, frame);
                    Assert.Greater(moving, .3f, label + " moved");
                    Assert.Less(wrongFast, .3f, label + " fast gait while moving fast");
                    Assert.Less(inPlace, .05f, label + " no walking in place");
                    Debug.Log($"{label}: moving {moving:F2}s, still {still:F2}s, in-place {inPlace:F2}s.");
                }

                // ===================== Armored Creature =====================
                Place(new Vector3(0f, 1f, -7f));
                yield return Frames(.4f);
                GameObject armoredGo = null;
                yield return Spawn(typeof(ArmoredCreatureAI), g => armoredGo = g);
                var armored = armoredGo.GetComponent<ArmoredCreatureAI>();
                var aAgent = armoredGo.GetComponent<NavMeshAgent>();
                var aHealth = armoredGo.GetComponent<Health>();
                var aAnimator = armoredGo.GetComponentInChildren<Animator>();
                var aView = armored.Presentation;
                var aFeet = aAnimator.GetComponentsInChildren<Transform>().Where(t => t.name is "Foot.L" or "Foot.R").ToArray();
                Assert.AreEqual(2, aFeet.Length);
                // Unchanged combat values.
                Assert.AreEqual(2.1f, armored.AttackReach, 1e-4f); Assert.AreEqual(62f, armored.AttackHalfAngle, 1e-4f);
                Assert.AreEqual(27.5f, Private<float>(armored, "swipeDamage"), 1e-4f); Assert.AreEqual(40f, Private<float>(armored, "smashDamage"), 1e-4f);
                Assert.AreEqual(.65f, Private<float>(armored, "attackRecovery"), 1e-4f); Assert.AreEqual(2.04f, Private<float>(armored, "pursuitSpeed"), 1e-4f);
                Assert.AreEqual(23f / 30f, armored.SwipeContactTime, .002f, "swipe contact still frame 23 at 30 fps");
                Assert.AreEqual(32f / 30f, armored.SmashContactTime, .002f, "smash contact still frame 32 at 30 fps");

                Assert.IsTrue(aAgent.Warp(new Vector3(0f, 0f, 0f)), "armored warp");
                int charge = Animator.StringToHash("Base Layer.Charge"), walk = Animator.StringToHash("Base Layer.Walk");
                float swipeStart = -1f, smashStart = -1f, swipeAt = -1f, smashAt = -1f, swipePose = -1f, smashPose = -1f;
                ArmoredState lastState = armored.State;
                Action attackWatch = () =>
                {
                    if (armored.State != lastState)
                    {
                        if (armored.State == ArmoredState.HeavySwipe) swipeStart = Time.time;
                        if (armored.State == ArmoredState.GroundSmash) smashStart = Time.time;
                        lastState = armored.State;
                    }
                };
                armored.SwipeContact += () => { if (swipeAt < 0f) { swipeAt = Time.time - swipeStart; swipePose = aAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime; } };
                armored.GroundSmashContact += () => { if (smashAt < 0f) { smashAt = Time.time - smashStart; smashPose = aAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime; } };
                yield return CheckGait("Armored", aAgent, aView,
                    () => armored.State is ArmoredState.Idle or ArmoredState.Walk or ArmoredState.Charge,
                    walk, charge, 1.7f, 6.5f, attackWatch,
                    record ? f => Record(armoredGo.transform, actor.transform, "Armored_Movement_Attack", 300, () => { Heal(); f(); }, 2.3f) : null);
                float deadline = Time.time + 8f;
                while ((swipeAt < 0f || smashAt < 0f) && Time.time < deadline) { attackWatch(); Heal(); yield return null; }
                Assert.Greater(swipeAt, 0f, "swipe contact"); Assert.Greater(smashAt, 0f, "smash contact");
                // Contact seconds unchanged; the visible impact pose lands on contact (animator read is one frame old).
                Assert.AreEqual(armored.SwipeContactTime, swipeAt, 1.5f / 60f + .065f, "swipe contact time");
                Assert.AreEqual(armored.SmashContactTime, smashAt, 1.5f / 60f + .065f, "smash contact time");
                Assert.AreEqual(armored.SwipeImpactPose, swipePose, 1.5f / 42f, "claw sweep on contact");
                Assert.AreEqual(armored.SmashImpactPose, smashPose, 1.5f / 54f, "fists on the ground at impact");

                // Stun.
                // Setup (AI Task 0): spawns no longer home on the survivor, so stand the survivor inside the creature's reach
                // and let it settle between attacks. The stun then lands on a standing creature, as before Task 0.
                {
                    Vector3 c = Vector3.ProjectOnPlane(armoredGo.transform.position, Vector3.up);
                    Vector3 away = Vector3.ProjectOnPlane(actor.transform.position, Vector3.up) - c;
                    Place(c + (away.sqrMagnitude > .01f ? away.normalized : armoredGo.transform.forward) * 1.7f + Vector3.up);
                    float settle = Time.time + 4f;
                    while (Time.time < settle && !(armored.State == ArmoredState.Idle && aAgent.velocity.magnitude < .05f)) { Heal(); yield return null; }
                }
                float aStun = -1f;
                yield return Stun(armoredGo, () => armored.State == ArmoredState.Stunned, t => aStun = t);
                yield return CheckStun("Armored", armoredGo, aView, aAnimator, () => armored.State == ArmoredState.Stunned, aFeet, aStun, "Armored_Stun_Recovery");
                Vector3 aAnchor = armoredGo.transform.position;
                bool aResumed = false;
                yield return Frames(1.5f, () => aResumed |= Vector3.Distance(aAnchor, armoredGo.transform.position) > .15f ||
                    armored.State is ArmoredState.HeavySwipe or ArmoredState.GroundSmash);
                Assert.IsTrue(aResumed, "armored resumed");
                // Hurt and death.
                deadline = Time.time + 4f;
                while (armored.State is ArmoredState.HeavySwipe or ArmoredState.GroundSmash && Time.time < deadline) yield return null;
                aHealth.ApplyDamage(1f);
                yield return null;
                Assert.AreEqual(ArmoredState.Hurt, armored.State, "armored hurt");
                Assert.AreEqual(Hurt, aView.Shown, "armored hurt clip");
                aHealth.ApplyDamage(aHealth.Maximum);
                yield return Frames(.2f);
                Assert.AreEqual(ArmoredState.Death, armored.State);
                Assert.AreEqual(Death, aView.Shown, "armored death clip");
                Assert.AreEqual(1f, aAnimator.speed, 1e-4f, "armored death at authored rate");
                yield return Frames(.5f);

                // ===================== Acid Spitter =====================
                Place(new Vector3(0f, 1f, -7f));
                yield return Frames(.4f);
                GameObject spitterGo = null;
                yield return Spawn(typeof(AcidSpitterAI), g => spitterGo = g);
                var spitter = spitterGo.GetComponent<AcidSpitterAI>();
                var sAgent = spitterGo.GetComponent<NavMeshAgent>();
                var sHealth = spitterGo.GetComponent<Health>();
                var sAnimator = spitterGo.GetComponentInChildren<Animator>();
                var sView = spitter.Presentation;
                var sFeet = sAnimator.GetComponentsInChildren<Transform>().Where(t => t.name is "Foot.L" or "Foot.R").ToArray();
                Assert.AreEqual(7f, Private<float>(spitter, "projectileSpeed"), 1e-4f); Assert.AreEqual(14f, Private<float>(spitter, "spitDamage"), 1e-4f);
                Assert.AreEqual(1.75f, Private<float>(spitter, "spitCooldown"), 1e-4f); Assert.AreEqual(8f / 24f, Private<float>(spitter, "launchFrame"), 1e-4f);
                Assert.AreEqual(13f, Private<float>(spitter, "detectionRange"), 1e-4f); Assert.AreEqual(3.1f, Private<float>(spitter, "moveSpeed"), 1e-4f);
                var glob = Private<AcidGlob>(spitter, "projectile");
                Assert.AreEqual(8f, Private<float>(glob, "cargoAcidDamage"), 1e-4f, "cargo acid damage unchanged");

                // Setup (AI Task 0): no forced pursuit any more. Start inside its 13 m detection range (12 m, same open line)
                // so it legitimately sees the survivor and runs in to its 7 m firing distance.
                Assert.IsTrue(sAgent.Warp(new Vector3(0f, 0f, 5f)), "spitter warp");
                int run = Animator.StringToHash("Base Layer.Run"), sWalk = Animator.StringToHash("Base Layer.Walk");
                int launches = 0, globsAtLaunch = 0; float launchPose = -1f; Vector3 mouthAtLaunch = default;
                int before = Object.FindObjectsByType<AcidGlob>(FindObjectsSortMode.None).Length;
                spitter.SpitLaunched += () =>
                {
                    launches++;
                    if (launchPose < 0f)
                    {
                        var info = sAnimator.GetCurrentAnimatorStateInfo(0);
                        launchPose = info.IsName("SpitAttack") ? info.normalizedTime : -2f;
                        mouthAtLaunch = spitter.Mouth.position;
                        globsAtLaunch = Object.FindObjectsByType<AcidGlob>(FindObjectsSortMode.None).Length - before;
                    }
                };
                yield return CheckGait("Spitter", sAgent, sView,
                    () => spitter.State is SpitterState.Idle or SpitterState.Walk or SpitterState.Run,
                    sWalk, run, 2.7f, 6f, null,
                    record ? f => Record(spitterGo.transform, actor.transform, "Spitter_Movement_Spit", 300, () => { Heal(); f(); }, 2.8f) : null);
                deadline = Time.time + 6f;
                while (launches == 0 && Time.time < deadline) { Heal(); yield return null; }
                Assert.Greater(launches, 0, "spit launched");
                Assert.AreEqual(1, globsAtLaunch, "exactly one glob per spit");
                Assert.AreEqual(8f / 24f, launchPose, 1.5f / 24f, "mouth at firing pose on release");

                // Stun, recovery, hurt and death.
                float sStun = -1f;
                yield return Stun(spitterGo, () => spitter.State == SpitterState.Stunned, t => sStun = t);
                yield return CheckStun("Spitter", spitterGo, sView, sAnimator, () => spitter.State == SpitterState.Stunned, sFeet, sStun, "Spitter_Stun_Recovery");
                Vector3 sAnchor = spitterGo.transform.position;
                bool sResumed = false;
                yield return Frames(1.8f, () => sResumed |= Vector3.Distance(sAnchor, spitterGo.transform.position) > .15f ||
                    spitter.State is SpitterState.SpitWindup or SpitterState.SpitAttack or SpitterState.MeleeSwipe);
                Assert.IsTrue(sResumed, "spitter resumed");
                deadline = Time.time + 4f;
                while (spitter.State is SpitterState.SpitWindup or SpitterState.SpitAttack or SpitterState.MeleeSwipe && Time.time < deadline) yield return null;
                sHealth.ApplyDamage(1f);
                yield return null;
                Assert.AreEqual(SpitterState.Hurt, spitter.State, "spitter hurt");
                Assert.AreEqual(Hurt, sView.Shown, "spitter hurt clip");
                sHealth.ApplyDamage(sHealth.Maximum);
                yield return Frames(.2f);
                Assert.AreEqual(SpitterState.Death, spitter.State);
                Assert.AreEqual(Death, sView.Shown, "spitter death clip");
                Assert.AreEqual(1f, sAnimator.speed, 1e-4f, "spitter death at authored rate");
                Debug.Log($"Armored swipe contact {swipeAt:F3}s pose {swipePose:F3}, smash contact {smashAt:F3}s pose {smashPose:F3}; spit pose {launchPose:F3}, globs {globsAtLaunch}.");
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
            string folder = Path.GetFullPath("../ArtSource/Enemies/MonsterAnimationReview/" + name);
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
