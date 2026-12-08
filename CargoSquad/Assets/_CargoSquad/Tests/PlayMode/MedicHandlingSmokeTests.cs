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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// Animation Task 5A: production Medic reload and Q gestures, and the 3 s pistol stun on all three monsters.
    public sealed class MedicHandlingSmokeTests
    {
        [UnityTest]
        public IEnumerator MedicReloadRestoreAndThreeSecondStun()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool record = File.Exists("Temp/CharacterArt/medic-record");
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Medic-" + Guid.NewGuid() + ".json");
                DeploymentSeeds.ResetSession();
                DeploymentSeeds.ReplayNextForDebug(101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                yield return null;
                var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
                foreach (var entry in director.Entries) { entry.weight = 0; entry.unlockAfterSeconds = 0; }
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter((int)SurvivorKind.Medic);
                selection.StartSelectedCharacter();
                yield return null;
                yield return null;
                var rig = selection.ActiveVisual.GetComponent<ScoutReconVisual>();
                var actor = rig.GetComponentInParent<PlayerController>();
                var body = actor.GetComponent<Rigidbody>();
                var weapon = actor.GetComponent<PlayerWeapon>();
                var ability = actor.GetComponent<CharacterAbility>();
                var stamina = actor.GetComponent<PlayerStamina>();
                var playerHealth = actor.GetComponent<Health>();
                var camera = Camera.main;
                Assert.AreEqual(SurvivorKind.Medic, ability.Kind);
                Assert.AreEqual(3f, weapon.Definition.stunDuration, 1e-4f, "Inspector stun duration");
                Assert.AreEqual(45f, weapon.EffectiveConeAngle, 1e-4f, "cone unchanged");
                Assert.AreEqual(4f, weapon.EffectiveRange, 1e-4f, "range unchanged");
                Transform Field(string name) =>
                    (Transform)typeof(ScoutReconVisual).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);
                Transform rightHand = Field("rightHand"), rightGrip = Field("rightGrip");
                Transform leftHand = Field("leftHand"), leftGrip = Field("leftGrip");
                Transform pivot = rig.WeaponPivot;

                void Keys(params Key[] keys) { keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
                void Cursor(Vector3 world, bool held = false)
                {
                    var state = new MouseState { position = (Vector2)camera.WorldToScreenPoint(world) };
                    mouse.MakeCurrent();
                    InputSystem.QueueStateEvent(mouse, held ? state.WithButton(MouseButton.Left) : state);
                }
                void Place()
                {
                    body.position = new Vector3(0f, 1f, -7f);
                    body.transform.position = body.position;
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                }
                void Hands(string label, bool support = true)
                {
                    Assert.That(Vector3.Distance(rightHand.position, rightGrip.position), Is.LessThan(.03f), label + " right grip");
                    if (support) Assert.That(Vector3.Distance(leftHand.position, leftGrip.position), Is.LessThan(.03f), label + " left grip");
                }
                IEnumerator Frames(float seconds, Action each = null)
                {
                    float until = Time.time + seconds;
                    while (Time.time < until) { yield return new WaitForEndOfFrame(); each?.Invoke(); }
                }

                Place();
                Cursor(body.position + Vector3.forward * 4f);
                yield return Frames(.6f);
                var restPivot = pivot.localPosition;
                Hands("rest");

                // ---- Reload: one gesture on the real reload, ammo changes once.
                Assert.That(weapon.AimAtScreen(camera.WorldToScreenPoint(body.position + Vector3.forward * 4f)) && weapon.TryFire(), "spend a round");
                yield return Frames(.8f);
                int magazine = weapon.Magazine, reserve = weapon.Reserve, ammoChanges = 0, gestures = rig.ReloadGestures;
                int lastMagazine = magazine;
                weapon.Changed += () => { if (weapon.Magazine != lastMagazine) { ammoChanges++; lastMagazine = weapon.Magazine; } };
                Keys(Key.R);
                yield return null;
                Keys();
                Assert.IsTrue(weapon.Reloading, "reload started");
                float maxSupportTravel = 0f;
                Action reloadFrame = () =>
                {
                    if (!rig.ReloadGestureActive) return;
                    Hands("reload", false);
                    Assert.AreSame(rig.MuzzlePoint.root, pivot.root);
                    maxSupportTravel = Mathf.Max(maxSupportTravel, Vector3.Distance(leftHand.position, leftGrip.position));
                };
                if (record) yield return Record(rig, "Medic_Reload", 90, reloadFrame);
                yield return Frames(weapon.Definition.reloadDuration + .4f, reloadFrame);
                Assert.IsFalse(weapon.Reloading);
                Assert.AreEqual(gestures + 1, rig.ReloadGestures, "one reload gesture");
                Assert.IsFalse(rig.ReloadGestureActive, "reload gesture ended");
                Assert.AreEqual(1, ammoChanges, "ammo updated once");
                Assert.AreEqual(weapon.Definition.magazineCapacity, weapon.Magazine);
                Assert.AreEqual(reserve - (weapon.Definition.magazineCapacity - magazine), weapon.Reserve);
                Assert.Greater(maxSupportTravel, .1f, "support hand performs the cell change");
                Hands("after reload");
                Assert.That(Vector3.Distance(restPivot, pivot.localPosition), Is.LessThan(.002f), "pivot offset removed");
                Cursor(body.position + Vector3.forward * 4f, true);
                yield return Frames(.25f);
                Assert.IsTrue(weapon.IsAiming, "aim resumes");
                Hands("aim after reload");
                Cursor(body.position + Vector3.forward * 4f);
                yield return Frames(.8f);

                // ---- Q: one restore, one gesture, five motes, cooldown unchanged.
                stamina.Tick(true, 1f, 2f);
                Assert.Less(stamina.Current, stamina.Maximum);
                int restores = 0, restoreGestures = rig.RestoreGestures;
                stamina.Changed += (value, _) => { if (value >= stamina.Maximum - .001f) restores++; };
                Keys(Key.Q);
                yield return null;
                Keys();
                Assert.AreEqual(stamina.Maximum, stamina.Current, .001f, "restored");
                Assert.AreEqual(1, restores, "restored once");
                Assert.AreEqual(restoreGestures + 1, rig.RestoreGestures, "one Q gesture");
                Assert.AreEqual(ability.CooldownDuration, ability.CooldownRemaining, .05f, "cooldown");
                Assert.AreEqual(12f, ability.CooldownDuration, .001f, "Medic cooldown unchanged");
                var motes = actor.GetComponentsInChildren<ParticleSystem>().Where(p => p.name == "Stamina energy motes").ToArray();
                Assert.AreEqual(1, motes.Length, "one mote emitter");
                Assert.AreEqual(5, motes[0].particleCount, "five teal motes");
                float wristReach = 0f;
                Action restoreFrame = () =>
                {
                    Hands("restore", false);
                    wristReach = Mathf.Max(wristReach, Vector3.Distance(leftHand.position, leftGrip.position));
                };
                if (record) yield return Record(rig, "Medic_QRestore", 40, restoreFrame);
                yield return Frames(ScoutReconVisual.RestoreGestureDuration + .2f, restoreFrame);
                Assert.IsFalse(rig.RestoreGestureActive);
                Assert.Greater(wristReach, .08f, "wrist device gesture");
                Hands("after restore");
                Keys(Key.Q);
                yield return null;
                Keys();
                Assert.AreEqual(restoreGestures + 1, rig.RestoreGestures, "cooldown blocks a second gesture");
                Assert.AreEqual(1, restores);

                // Moving Q is not blocked by the gesture; movement stays responsive.
                Keys(Key.W);
                yield return Frames(.4f);
                Assert.Greater(body.linearVelocity.magnitude, 2f, "movement responsive");
                Keys();
                yield return Frames(.4f);

                // ---- Stun: each monster type, one confirmed hit, ~3 s without moving or attacking.
                foreach (var entry in director.Entries)
                {
                    Place();
                    yield return Frames(.8f);
                    entry.weight = 1;
                    bool spawned = false;
                    for (int attempt = 0; attempt < 25 && !spawned; attempt++)
                    {
                        spawned = director.TrySpawnOne();
                        if (!spawned) yield return null;
                    }
                    entry.weight = 0;
                    Assert.IsTrue(spawned, entry.name);
                    var enemy = director.ActiveEnemies.Last();
                    var agent = enemy.GetComponent<NavMeshAgent>();
                    var enemyHealth = enemy.GetComponent<Health>();
                    Assert.IsTrue(agent.Warp(new Vector3(0f, 0f, -4.1f)), entry.name + " warp");
                    var wolf = enemy.GetComponent<MutatedWolfAI>();
                    var armored = enemy.GetComponent<ArmoredCreatureAI>();
                    var spitter = enemy.GetComponent<AcidSpitterAI>();
                    var stunnable = enemy.GetComponent<IStunnable>();
                    bool Stunned() => wolf ? wolf.State == WolfState.Stunned :
                        armored ? armored.State == ArmoredState.Stunned : spitter.State == SpitterState.Stunned;
                    float hpBefore = playerHealth.Current;
                    float enemyHp = enemyHealth.Current;
                    if (weapon.Magazine < weapon.Definition.magazineCapacity && weapon.TryReload())
                        yield return Frames(weapon.Definition.reloadDuration + .2f);
                    float stunnedAt = -1f;
                    for (int shot = 0; shot < 4 && stunnedAt < 0f; shot++)
                    {
                        yield return new WaitForFixedUpdate();
                        yield return null;
                        Vector3 p = enemy.transform.position; p.y = 0f;
                        if (weapon.AimAtScreen(camera.WorldToScreenPoint(p)) && weapon.TryFire() && Stunned()) stunnedAt = Time.time;
                        else yield return Frames(.7f);
                    }
                    Assert.Greater(stunnedAt, 0f, entry.name + " stunned by a pistol hit");
                    Assert.AreEqual(enemyHp - weapon.Definition.damage, enemyHealth.Current, .01f, entry.name + " damage applied once");
                    Assert.IsFalse(stunnable.TryStun(3f), entry.name + " no stun refresh while stunned");
                    Vector3 anchor = enemy.transform.position;
                    float stunnedPlayerHp = playerHealth.Current;
                    float endedAt = -1f;
                    Action stunFrame = () =>
                    {
                        if (endedAt < 0f && !Stunned()) endedAt = Time.time;
                        if (Time.time - stunnedAt > 2.9f) return;
                        Assert.IsTrue(Stunned(), $"{entry.name} stunned at {Time.time - stunnedAt:F2}s");
                        Assert.That(Vector3.Distance(Vector3.ProjectOnPlane(anchor, Vector3.up),
                            Vector3.ProjectOnPlane(enemy.transform.position, Vector3.up)), Is.LessThan(.06f), entry.name + " holds position");
                        Assert.AreEqual(stunnedPlayerHp, playerHealth.Current, .001f, entry.name + " cannot attack");
                    };
                    bool recordStun = record && armored;
                    if (recordStun) yield return Record(enemy.transform, "Armored_Stun", 186, stunFrame, 6);
                    yield return Frames(Mathf.Max(0f, 3.25f - (Time.time - stunnedAt)), stunFrame);
                    Assert.IsFalse(Stunned(), entry.name + " recovered after ~3 s");
                    float recovered = endedAt - stunnedAt;
                    Assert.That(recovered, Is.InRange(3f, 3.3f), entry.name + " stun length");
                    Assert.AreEqual(enemyHp - weapon.Definition.damage, enemyHealth.Current, .01f, entry.name + " no repeated damage");
                    Assert.IsFalse(stunnable.TryStun(3f), entry.name + " post-stun immunity kept");
                    // Resumes its own AI: moves or acts within the next second and a half.
                    bool resumed = false;
                    yield return Frames(1.5f, () => resumed |= Vector3.Distance(anchor, enemy.transform.position) > .15f ||
                        (armored && armored.State is ArmoredState.HeavySwipe or ArmoredState.GroundSmash) ||
                        (spitter && spitter.State is SpitterState.SpitWindup or SpitterState.SpitAttack or SpitterState.MeleeSwipe) ||
                        (wolf && wolf.State == WolfState.Attack));
                    Assert.IsTrue(resumed, entry.name + " resumed behaviour");
                    Debug.Log($"{entry.name}: stunned {recovered:F2}s, player HP {hpBefore:F0}->{playerHealth.Current:F0}");
                    enemyHealth.ApplyDamage(enemyHealth.Maximum);
                    yield return Frames(.3f);
                    playerHealth.Restore(playerHealth.Maximum);
                }
                Hands("end");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator Record(ScoutReconVisual rig, string name, int frames, Action perFrame) =>
            Record(rig.transform, name, frames, perFrame, 2);

        static IEnumerator Record(Transform subject, string name, int frames, Action perFrame, int every)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(480, 360, 24);
            var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Survivors/MedicHandlingReview/" + name);
            Directory.CreateDirectory(folder);
            try
            {
                for (int i = 0; i < frames; i++)
                {
                    yield return new WaitForEndOfFrame();
                    perFrame?.Invoke();
                    if (i % every != 0) continue;
                    var oldTarget = camera.targetTexture;
                    var oldActive = RenderTexture.active;
                    var oldPosition = camera.transform.position;
                    var oldRotation = camera.transform.rotation;
                    float oldSize = camera.orthographicSize;
                    try
                    {
                        camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                        camera.transform.position = subject.position + Vector3.up * .8f - camera.transform.forward * 30f;
                        camera.orthographicSize = every > 2 ? 2.4f : 1.3f;
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                        File.WriteAllBytes(Path.Combine(folder, $"{i / every:D2}.png"), pixels.EncodeToPNG());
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
