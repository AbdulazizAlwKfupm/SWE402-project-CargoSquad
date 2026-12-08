#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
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
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Phase = CargoSquad.Visuals.ScoutReconVisual.LoadPhase;

namespace CargoSquad.Tests
{
    public sealed class LocomotionCarrySmokeTests
    {
        [UnityTest]
        public IEnumerator FourProductionSurvivorsKeepTheirSpeedsAndCarryGrips()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Gait-" + Guid.NewGuid() + ".json");
                foreach (SurvivorKind kind in Enum.GetValues(typeof(SurvivorKind)))
                {
                    DeploymentSeeds.ResetSession();
                    DeploymentSeeds.ReplayNextForDebug(101);
                    EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    yield return null;
                    yield return null;
                    var selection = Object.FindFirstObjectByType<CharacterSelection>();
                    selection.SelectCharacter((int)kind);
                    selection.StartSelectedCharacter();
                    yield return null;
                    yield return null;
                    Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                    var rig = selection.ActiveVisual.GetComponent<ScoutReconVisual>();
                    var rigAnimator = rig.Animator;
                    var actor = rig.GetComponentInParent<PlayerController>();
                    var body = actor.GetComponent<Rigidbody>();
                    var stats = actor.GetComponent<PlayerStamina>().Definition;
                    var health = actor.GetComponent<Health>();
                    var weapon = actor.GetComponent<PlayerWeapon>();
                    var carrier = actor.GetComponent<CargoInteractor>();
                    var camera = Camera.main;
                    var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    var weight = kind == SurvivorKind.Heavy || kind == SurvivorKind.Scout ? CargoWeight.Heavy : CargoWeight.Light;
                    var definition = Object.Instantiate(crate.Definition);
                    using (var load = new SerializedObject(definition))
                    {
                        load.FindProperty("weight").enumValueIndex = (int)weight;
                        load.ApplyModifiedPropertiesWithoutUndo();
                    }
                    using (var cargoConfig = new SerializedObject(crate.Condition))
                    {
                        cargoConfig.FindProperty("definition").objectReferenceValue = definition;
                        cargoConfig.ApplyModifiedPropertiesWithoutUndo();
                    }

                    void Keys(params Key[] keys)
                    {
                        keyboard.MakeCurrent();
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                    }
                    void MoveToStart()
                    {
                        body.position = new Vector3(0f, 1f, -7f);
                        body.transform.position = body.position;
                        body.linearVelocity = Vector3.zero;
                        Physics.SyncTransforms();
                    }
                    // Samples are post-physics; floor friction is up to about 0.12 m/s per step on this lane.
                    float TravelSpeed() => Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude;
                    IEnumerator State(string state, bool includeTransition = false)
                    {
                        float deadline = Time.realtimeSinceStartup + 10f;
                        bool Active() => rigAnimator.GetCurrentAnimatorStateInfo(0).IsName(state) ||
                            includeTransition && rigAnimator.IsInTransition(0) && rigAnimator.GetNextAnimatorStateInfo(0).IsName(state);
                        while (!Active() && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.IsTrue(Active(), kind + " " + state);
                    }

                    MoveToStart();
                    Keys(Key.W);
                    yield return State("Walk");
                    yield return new WaitForSeconds(.14f);
                    float walk = TravelSpeed();
                    Assert.AreEqual(stats.WalkSpeed, walk, .16f, kind.ToString());
                    bool record = kind == SurvivorKind.Heavy && File.Exists("Temp/CharacterArt/locomotion-record");
                    if (record) yield return Record(rig, "Walk");
                    Keys(Key.W, Key.LeftShift);
                    yield return State("Run", true);
                    VerifyPhase(rigAnimator, kind + " walk to sprint");
                    yield return State("Run");
                    float sprint = TravelSpeed();
                    Assert.AreEqual(stats.RunSpeed, sprint, .16f, kind.ToString());
                    Keys(Key.W);
                    yield return State("Walk", true);
                    VerifyPhase(rigAnimator, kind + " sprint to walk");

                    // Arm the real production mouse aim, then move against that aim.
                    Keys();
                    MoveToStart();
                    yield return new WaitForSeconds(.45f);
                    var cursor = (Vector2)camera.WorldToScreenPoint(body.position + Vector3.forward * 5f);
                    mouse.MakeCurrent();
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor });
                    yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor }.WithButton(MouseButton.Left));
                    yield return null;
                    Keys(Key.W);
                    yield return State("Walk");
                    Keys(Key.S);
                    yield return new WaitForSeconds(.26f);
                    Assert.IsTrue(rigAnimator.GetCurrentAnimatorStateInfo(0).IsName("Walk"), kind + " reverse walk");
                    Assert.Less(rigAnimator.GetFloat("GaitRate"), 0f);
                    Keys(Key.S, Key.LeftShift);
                    yield return new WaitForSeconds(.24f);
                    Assert.IsTrue(weapon.IsAiming, kind.ToString());
                    Assert.IsTrue(rigAnimator.GetCurrentAnimatorStateInfo(0).IsName("Walk"), kind + " backpedal clip");
                    Assert.Less(rigAnimator.GetFloat("GaitRate"), 0f);
                    Assert.AreEqual(stats.RunSpeed, TravelSpeed(), .16f, kind + " reverse sprint");
                    Assert.Greater(Vector3.Dot(rig.transform.forward, weapon.AimDirection), .6f);
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor });
                    Keys();
                    yield return null;
                    MoveToStart();
                    crate.transform.position = body.position + rig.transform.forward * 1.1f - Vector3.up * .75f;
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    Keys(Key.E);
                    yield return null;
                    Keys();
                    Assert.AreSame(crate, carrier.CarriedCargo);
                    yield return State("CarryIdle");
                    Keys(Key.W);
                    yield return State("CarryWalk");
                    float loaded = TravelSpeed();
                    Assert.AreEqual(stats.WalkSpeed * definition.SpeedMultiplier(stats.CarryStrength), loaded, .16f, kind.ToString());
                    float cadence = rigAnimator.GetFloat("GaitRate") * ScoutReconVisual.CarryRate / loaded;
                    float weightScale = weight == CargoWeight.Heavy ? .96f : 1f;
                    float expectedCadence = Mathf.Min(.80f, 2.75f * (26f / 24f) * ScoutReconVisual.CarryRate / loaded) * weightScale;
                    Assert.AreEqual(expectedCadence, cadence, .015f, kind.ToString());

                    health.ApplyDamageFrom(4f, Vector3.right, true);
                    yield return new WaitForEndOfFrame();
                    var local = crate.transform.localPosition;
                    var rotation = crate.transform.localRotation;
                    for (int frame = 0; frame < 5; frame++)
                    {
                        yield return new WaitForEndOfFrame();
                        Assert.AreEqual(Phase.Carry, rig.Phase);
                        Assert.IsTrue(rigAnimator.GetCurrentAnimatorStateInfo(0).IsName("CarryWalk"));
                        Assert.AreSame(rig.CargoSocket.transform, crate.transform.parent);
                        Assert.That(Vector3.Distance(local, crate.transform.localPosition), Is.LessThan(.001f));
                        Assert.That(Quaternion.Angle(rotation, crate.transform.localRotation), Is.LessThan(.1f));
                        var offset = new Vector3(crate.Size.x * .5f + .008f, -.015f, -crate.Size.z * .5f + .07f);
                        CheckHand(rig, crate, "rightHand", offset);
                        offset.x = -offset.x;
                        CheckHand(rig, crate, "leftHand", offset);
                    }
                    if (record) yield return Record(rig, "Carry");
                    Keys();
                    yield return State("CarryIdle");
                    Assert.Less(TravelSpeed(), .12f);
                    Debug.Log($"{kind}: walk {walk:F2}, sprint {sprint:F2}, {weight} carry {loaded:F2} m/s, carry animation {cadence:F3}x prior rate.");
                    Object.Destroy(definition);
                }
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

        static void VerifyPhase(Animator animator, string label)
        {
            Assert.IsTrue(animator.IsInTransition(0), label);
            float prior = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            float next = animator.GetNextAnimatorStateInfo(0).normalizedTime;
            float phaseJump = Mathf.Abs(Mathf.DeltaAngle(prior * 360f, next * 360f)) / 360f;
            Assert.That(phaseJump, Is.LessThan(.22f), $"{label}: source {prior:F3}, destination {next:F3}");
        }

        static void CheckHand(ScoutReconVisual rig, CargoItem crate, string joint, Vector3 offset)
        {
            var hand = (Transform)typeof(ScoutReconVisual).GetField(joint, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);
            Assert.That(Vector3.Distance(hand.position, crate.transform.position + crate.transform.rotation * offset),
                Is.LessThan(.035f), rig.name + " " + joint);
        }

        static IEnumerator Record(ScoutReconVisual rig, string pose)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(640, 360, 24);
            var pixels = new Texture2D(640, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Survivors/LocomotionCarryReview");
            Directory.CreateDirectory(folder);
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    yield return new WaitForEndOfFrame();
                    var oldTarget = camera.targetTexture;
                    var oldActive = RenderTexture.active;
                    var oldPosition = camera.transform.position;
                    var oldRotation = camera.transform.rotation;
                    float oldSize = camera.orthographicSize;
                    try
                    {
                        camera.transform.rotation = Quaternion.Euler(45f, 135f, 0f);
                        camera.transform.position = rig.transform.position + Vector3.up * .8f - camera.transform.forward * 30f;
                        camera.orthographicSize = 1.75f;
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                        File.WriteAllBytes(Path.Combine(folder, $"{pose}_{i + 1}.png"), pixels.EncodeToPNG());
                    }
                    finally
                    {
                        camera.targetTexture = oldTarget;
                        camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                        camera.orthographicSize = oldSize;
                        RenderTexture.active = oldActive;
                    }
                    for (int frame = 0; frame < 3; frame++) yield return null;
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
