#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// Task 8: one light production pass over all four survivors and three monsters, checking that each
    /// has a single animation driver and that weapons, gestures, laser, carry, attacks and stuns still fire once.
    public sealed class AnimationIntegrationSmokeTests
    {
        static readonly string[] LegacyDrivers =
        {
            "HeavySoldierReview", "NavySoldierReviewInput", "ScoutReviewBurstWeapon", "ScoutReconPreview",
            "ReviewSurvivorAudio", "SurvivorDamageReviewHook"
        };

        static T Private<T>(object target, string field) =>
            (T)target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);

        IEnumerator Deploy(SurvivorKind kind, Action<CharacterSelection> done)
        {
            DeploymentSeeds.ResetSession();
            DeploymentSeeds.ReplayNextForDebug(101);
            EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
            foreach (var e in director.Entries) { e.weight = 0; e.unlockAfterSeconds = 0; }
            var selection = Object.FindFirstObjectByType<CharacterSelection>();
            selection.SelectCharacter((int)kind);
            selection.StartSelectedCharacter();
            yield return null;
            yield return null;
            done(selection);
        }

        [UnityTest]
        public IEnumerator SurvivorsAndMonstersUseOneDriverEach()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Integration-" + Guid.NewGuid() + ".json");
                string summary = "";
                foreach (SurvivorKind kind in new[] { SurvivorKind.Heavy, SurvivorKind.Medic, SurvivorKind.Scout, SurvivorKind.Navy })
                {
                    CharacterSelection selection = null;
                    yield return Deploy(kind, s => selection = s);
                    Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                    var rig = selection.ActiveVisual.GetComponent<ScoutReconVisual>();
                    var actor = selection.ActiveVisual.GetComponentInParent<PlayerController>();
                    var body = actor.GetComponent<Rigidbody>();
                    var weapon = actor.GetComponent<PlayerWeapon>();
                    var ability = actor.GetComponent<CharacterAbility>();
                    var audio = actor.GetComponentInChildren<PlayerAudio>();
                    var carrier = actor.GetComponent<CargoInteractor>();
                    var camera = Camera.main;
                    string label = kind.ToString();

                    // ---- One driver: the procedural rig; SurvivorVisual is only its facade; no review drivers live.
                    Assert.AreEqual(kind, ability.Kind, label);
                    Assert.IsNotNull(rig, label + " procedural rig");
                    Assert.IsTrue(rig.isActiveAndEnabled, label + " rig enabled");
                    Assert.AreSame(weapon.GetDefinition(kind), weapon.Definition, label + " production weapon");
                    Assert.IsTrue(weapon.UsesPixelMuzzle, label + " production pixel muzzle");
                    Assert.AreEqual(1, actor.GetComponentsInChildren<ScoutReconVisual>(false).Length, label + " exactly one active rig");
                    for (int i = 0; i < 4; i++)
                        if (selection.GetVisual(i) != selection.ActiveVisual)
                            Assert.IsFalse(selection.GetVisual(i).gameObject.activeInHierarchy, label + " other survivor visuals inactive");
                    foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                        Assert.IsFalse(behaviour.isActiveAndEnabled && LegacyDrivers.Contains(behaviour.GetType().Name),
                            $"{label}: legacy driver {behaviour.GetType().Name} running on {behaviour.name}");
                    Assert.IsNotNull(rig.MuzzlePoint, label + " muzzle socket");
                    Assert.IsTrue(rig.WeaponPivot.IsChildOf(rig.transform) || rig.WeaponPivot.IsChildOf(actor.transform), label + " weapon socket under the survivor");

                    Transform Field(string name) =>
                        (Transform)typeof(ScoutReconVisual).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);
                    Transform rightHand = Field("rightHand"), rightGrip = Field("rightGrip");
                    void Keys(params Key[] keys) { keyboard.MakeCurrent(); InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
                    void Cursor(bool held)
                    {
                        var state = new MouseState { position = (Vector2)camera.WorldToScreenPoint(body.position + Vector3.forward * 4f) };
                        mouse.MakeCurrent();
                        InputSystem.QueueStateEvent(mouse, held ? state.WithButton(MouseButton.Left) : state);
                    }
                    IEnumerator Frames(float seconds, Action each = null)
                    {
                        float until = Time.time + seconds;
                        while (Time.time < until) { yield return new WaitForEndOfFrame(); each?.Invoke(); }
                    }
                    body.position = new Vector3(0f, 1f, -7f); body.transform.position = body.position; body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                    Cursor(false);
                    yield return Frames(.6f);
                    Assert.Less(Vector3.Distance(rightHand.position, rightGrip.position), .03f, label + " hand IK on grip");
                    if (kind == SurvivorKind.Navy) Assert.IsFalse(weapon.LaserVisible, "Navy laser off at idle");

                    // ---- Fire once (Navy: a short hold). Fire events and fire sounds stay one-to-one (Scout: one per burst).
                    int fired = 0; weapon.Fired += () => fired++;
                    int cues = weapon.FireCuesPlayed;
                    LineRenderer discharge = kind == SurvivorKind.Medic
                        ? rig.GetComponentsInChildren<LineRenderer>(true).FirstOrDefault(l => l.name == "Stun discharge") : null;
                    bool dischargeShown = false, laserWhileFiring = false;
                    Cursor(true);
                    yield return Frames(kind == SurvivorKind.Navy ? .35f : .05f, () =>
                    {
                        dischargeShown |= discharge && discharge.enabled;
                        laserWhileFiring |= weapon.LaserVisible;
                    });
                    Cursor(false);
                    yield return Frames(.6f, () => dischargeShown |= discharge && discharge.enabled);
                    int expectedShots = kind == SurvivorKind.Scout ? 3 : 1;
                    if (kind == SurvivorKind.Navy) Assert.GreaterOrEqual(fired, 2, "Navy automatic fire");
                    else Assert.AreEqual(expectedShots, fired, label + " shots per click");
                    int expectedCues = kind == SurvivorKind.Scout ? 1 : fired;
                    Assert.AreEqual(cues + expectedCues, weapon.FireCuesPlayed, label + " fire sounds not duplicated");
                    if (kind == SurvivorKind.Navy)
                    {
                        Assert.IsTrue(laserWhileFiring, "Navy laser on while firing");
                        Assert.IsFalse(weapon.LaserVisible, "Navy laser off after release");
                    }

                    // ---- Reload once.
                    int reloads = rig.ReloadGestures;
                    Keys(Key.R); yield return null; Keys();
                    Assert.IsTrue(weapon.Reloading, label + " reloading");
                    yield return Frames(weapon.Definition.type == WeaponType.Shotgun ? 3.5f : weapon.Definition.reloadDuration + .4f);
                    if (weapon.Definition.type != WeaponType.Shotgun) Assert.AreEqual(reloads + 1, rig.ReloadGestures, label + " one reload gesture");
                    Assert.IsFalse(rig.ReloadGestureActive, label + " reload gesture finished");

                    // ---- Q once: one ability, one audio cue, one gesture (Heavy: its bash charge).
                    int gestures = rig.RestoreGestures, abilityCues = audio.AbilityCuesPlayed;
                    Keys(Key.Q); yield return null; Keys();
                    yield return Frames(.8f);
                    Assert.AreEqual(abilityCues + 1, audio.AbilityCuesPlayed, label + " ability audio once");
                    if (kind != SurvivorKind.Heavy) Assert.AreEqual(gestures + 1, rig.RestoreGestures, label + " Q gesture once");
                    yield return Frames(.6f);

                    // ---- Carry round trip restores the ready pose.
                    var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    crate.transform.position = body.position + rig.transform.forward * 1.1f - Vector3.up * .75f;
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    Keys(Key.E); yield return null; Keys();
                    Assert.AreSame(crate, carrier.CarriedCargo, label + " pickup");
                    float deadline = Time.realtimeSinceStartup + 10f;
                    while (rig.Phase != ScoutReconVisual.LoadPhase.Carry && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.AreEqual(ScoutReconVisual.LoadPhase.Carry, rig.Phase, label + " carry pose");
                    if (kind == SurvivorKind.Navy)
                    {
                        Cursor(true); yield return Frames(.2f);
                        Assert.IsFalse(weapon.LaserVisible, "Navy laser off while carrying");
                        Cursor(false);
                    }
                    Keys(Key.E); yield return null; Keys();
                    deadline = Time.realtimeSinceStartup + 10f;
                    while (rig.Phase != ScoutReconVisual.LoadPhase.Ready && Time.realtimeSinceStartup < deadline) yield return null;
                    yield return Frames(.5f);
                    Assert.AreEqual(ScoutReconVisual.LoadPhase.Ready, rig.Phase, label + " ready pose restored");
                    Assert.Less(Vector3.Distance(rightHand.position, rightGrip.position), .03f, label + " hand IK restored");
                    if (kind == SurvivorKind.Navy)
                    {
                        Cursor(true); yield return Frames(.15f);
                        Assert.IsTrue(weapon.LaserVisible, "Navy laser on while aiming after unholster");
                        rig.Die(); yield return Frames(.1f);
                        Assert.IsFalse(weapon.LaserVisible, "Navy laser off on death");
                        Cursor(false);
                    }
                    summary += $"{label}: shots {fired}, fire cues {weapon.FireCuesPlayed - cues}" +
                               (kind == SurvivorKind.Medic ? $", review discharge arc shown {dischargeShown}" : "") + ". ";
                }

                // ===================== Monsters =====================
                CharacterSelection monsterSelection = null;
                yield return Deploy(SurvivorKind.Medic, s => monsterSelection = s);
                var player = monsterSelection.ActiveVisual.GetComponentInParent<PlayerController>();
                var pBody = player.GetComponent<Rigidbody>();
                var pHealth = player.GetComponent<Health>();
                var director2 = Object.FindFirstObjectByType<EnemySpawnDirector>();
                pBody.position = new Vector3(0f, 1f, -7f); pBody.transform.position = pBody.position; Physics.SyncTransforms();
                IEnumerator Wait(float seconds, Action each = null)
                {
                    float until = Time.time + seconds;
                    while (Time.time < until) { yield return null; if (pHealth.Current < 70f) pHealth.Restore(pHealth.Maximum); each?.Invoke(); }
                }
                yield return Wait(.3f);
                foreach (var type in new[] { typeof(MutatedWolfAI), typeof(ArmoredCreatureAI), typeof(AcidSpitterAI) })
                {
                    var entry = director2.Entries.First(e => e.prefab && e.prefab.GetComponent(type));
                    entry.weight = 1;
                    bool ok = false;
                    for (int i = 0; i < 25 && !ok; i++) { ok = director2.TrySpawnOne(); if (!ok) yield return null; }
                    entry.weight = 0;
                    Assert.IsTrue(ok, type.Name + " spawned");
                    var enemy = director2.ActiveEnemies.Last();
                    var animators = enemy.GetComponentsInChildren<Animator>();
                    Assert.AreEqual(1, animators.Length, type.Name + " one animator");
                    Assert.IsNotNull(animators[0].runtimeAnimatorController, type.Name + " controller assigned");
                    Assert.IsNotNull(enemy.GetComponent<MonsterAttackEffects>(), type.Name + " attack VFX");
                    var agent = enemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    Assert.IsTrue(agent.Warp(new Vector3(0f, 0f, -5f)), type.Name + " warp");
                    int contacts = 0, launches = 0, attacks = 0;
                    Func<bool> attacking, stunned; Func<bool> stunShown; IStunnable stunnable = enemy.GetComponent<IStunnable>();
                    float meleeError = -1f;
                    if (type == typeof(MutatedWolfAI))
                    {
                        var wolf = enemy.GetComponent<MutatedWolfAI>();
                        var view = enemy.GetComponent<PixelWolfAnimation>();
                        Assert.IsTrue(view && view.enabled, "wolf presentation driver");
                        Assert.IsNull(Private<Animator>(wolf, "animator"), "wolf AI does not also drive the animator");
                        wolf.BiteContact += () => contacts++;
                        attacking = () => wolf.State == WolfState.Attack; stunned = () => wolf.State == WolfState.Stunned; stunShown = () => view.PlayingStunned;
                    }
                    else if (type == typeof(ArmoredCreatureAI))
                    {
                        var armored = enemy.GetComponent<ArmoredCreatureAI>();
                        Assert.IsNull(enemy.GetComponent<PixelWolfAnimation>());
                        Assert.AreSame(animators[0], Private<Animator>(armored, "animator"), "armored AI owns its animator");
                        armored.SwipeContact += () => contacts++; armored.GroundSmashContact += () => contacts++;
                        attacking = () => armored.State is ArmoredState.HeavySwipe or ArmoredState.GroundSmash;
                        stunned = () => armored.State == ArmoredState.Stunned;
                        stunShown = () => armored.Presentation.Shown == Animator.StringToHash("Base Layer.Stunned");
                    }
                    else
                    {
                        var spitter = enemy.GetComponent<AcidSpitterAI>();
                        Assert.IsNull(enemy.GetComponent<PixelWolfAnimation>());
                        Assert.AreSame(animators[0], Private<Animator>(spitter, "animator"), "spitter AI owns its animator");
                        spitter.SwipeContact += () =>
                        {
                            contacts++;
                            // Exact measurement from the AI's own swipe start (no test-side latency).
                            float elapsed = Time.time - Private<float>(spitter, "meleeStarted");
                            if (meleeError < 0f) meleeError = Mathf.Abs(elapsed - spitter.MeleeContactTime);
                        };
                        spitter.SpitLaunched += () => launches++;
                        attacking = () => spitter.State is SpitterState.MeleeSwipe or SpitterState.SpitAttack;
                        stunned = () => spitter.State == SpitterState.Stunned;
                        stunShown = () => spitter.Presentation.Shown == Animator.StringToHash("Base Layer.Stunned");
                    }
                    bool wasAttacking = false;
                    float until = Time.time + 8f;
                    while (Time.time < until && attacks < 2)
                    {
                        // Keep the survivor in melee reach so every monster attacks at close range.
                        if (!attacking()) { pBody.position = enemy.transform.position + enemy.transform.forward * 1.3f + Vector3.up; pBody.transform.position = pBody.position; Physics.SyncTransforms(); }
                        bool now = attacking();
                        if (now && !wasAttacking) attacks++;
                        wasAttacking = now;
                        if (pHealth.Current < 70f) pHealth.Restore(pHealth.Maximum);
                        yield return null;
                    }
                    yield return Wait(1.6f);
                    Assert.GreaterOrEqual(attacks, 1, type.Name + " attacked");
                    Assert.AreEqual(attacks, contacts + launches, type.Name + " one contact or launch per attack");
                    if (meleeError >= 0f) Assert.Less(meleeError, 1.5f / 60f, "spitter melee contact on its authored time");
                    Assert.IsTrue(stunnable.TryStun(3f), type.Name + " stun");
                    yield return Wait(.3f);
                    Assert.IsTrue(stunned() && stunShown(), type.Name + " stunned animation");
                    yield return Wait(2.9f);
                    Assert.IsFalse(stunned(), type.Name + " recovered");
                    Assert.IsFalse(stunShown(), type.Name + " stun visual cleared");
                    var health = enemy.GetComponent<Health>();
                    health.ApplyDamage(health.Maximum);
                    yield return Wait(.4f);
                    summary += $"{type.Name}: attacks {attacks}, contacts {contacts}, launches {launches}" +
                               (meleeError >= 0f ? $", melee contact error {meleeError * 1000f:F1} ms" : "") + ". ";
                }
                Debug.Log("Integration: " + summary);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
            }
        }
    }
}
#endif
