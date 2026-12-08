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
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// Animation Task 4: standing step-turns, moving turns and loaded pivots for all four survivors.
    public sealed class StandingTurnSmokeTests
    {
        const float MaxLag = 62f, Settle = 20f;

        [UnityTest]
        public IEnumerator FourSurvivorsStepThroughLargeTurnsAndKeepGameplay()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            bool record = File.Exists("Temp/CharacterArt/turn-record");
            try
            {
                Time.captureFramerate = 60;
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Turn-" + Guid.NewGuid() + ".json");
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
                    var animator = rig.Animator;
                    var actor = rig.GetComponentInParent<PlayerController>();
                    var body = actor.GetComponent<Rigidbody>();
                    var stats = actor.GetComponent<PlayerStamina>().Definition;
                    var weapon = actor.GetComponent<PlayerWeapon>();
                    var carrier = actor.GetComponent<CargoInteractor>();
                    var camera = Camera.main;
                    var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    Transform Field(string name) =>
                        (Transform)typeof(ScoutReconVisual).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);
                    Transform rightHand = Field("rightHand"), rightGrip = Field("rightGrip");
                    Transform leftHand = Field("leftHand"), leftGrip = Field("leftGrip");
                    Transform rightBoot = Field("rightBoot"), leftBoot = Field("leftBoot");

                    void Keys(params Key[] keys)
                    {
                        keyboard.MakeCurrent();
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                    }
                    void Aim(float yaw, bool hold = true)
                    {
                        var point = body.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 5f;
                        var state = new MouseState { position = (Vector2)camera.WorldToScreenPoint(point) };
                        mouse.MakeCurrent();
                        InputSystem.QueueStateEvent(mouse, hold ? state.WithButton(MouseButton.Left) : state);
                    }
                    void MoveToStart()
                    {
                        body.position = new Vector3(0f, 1f, -7f);
                        body.transform.position = body.position;
                        body.linearVelocity = Vector3.zero;
                        Physics.SyncTransforms();
                    }
                    float TravelSpeed() => Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude;
                    int Steps() => rig.RightTurnSteps + rig.LeftTurnSteps;
                    void CheckWeaponHands(string label)
                    {
                        Assert.That(Vector3.Distance(rightHand.position, rightGrip.position), Is.LessThan(.03f), $"{kind} {label} right grip");
                        Assert.That(Vector3.Distance(leftHand.position, leftGrip.position), Is.LessThan(.03f), $"{kind} {label} left grip");
                    }
                    IEnumerator Hold(float seconds, Action perFrame = null)
                    {
                        float until = Time.time + seconds;
                        while (Time.time < until)
                        {
                            yield return new WaitForEndOfFrame();
                            perFrame?.Invoke();
                        }
                    }
                    float ground = 0f;
                    void CheckFeet(string label)
                    {
                        Assert.That(rig.StandingFootLag, Is.LessThanOrEqualTo(MaxLag + 1f), $"{kind} {label} sole lag");
                        Assert.That(Mathf.Min(rightBoot.position.y, leftBoot.position.y), Is.GreaterThan(ground - .03f), $"{kind} {label} sole below floor");
                    }

                    // Establish the standing aim pose facing +Z.
                    MoveToStart();
                    yield return new WaitForSeconds(.45f);
                    Aim(0f);
                    yield return Hold(.7f);
                    Assert.IsTrue(weapon.IsAiming, kind + " aiming");
                    Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), kind + " idle");
                    ground = Mathf.Min(rightBoot.position.y, leftBoot.position.y);
                    Assert.That(rig.StandWeight, Is.EqualTo(1f).Within(.01f));

                    // Small turn: planted, no step.
                    int before = Steps();
                    Aim(18f);
                    yield return Hold(.6f, () => CheckFeet("small turn"));
                    Assert.AreEqual(before, Steps(), kind + " small turn must not step");
                    Assert.Greater(rig.StandingFootLag, 8f, kind + " small turn twists on planted soles");
                    CheckWeaponHands("small turn");

                    // 90 and 180 degree standing turns: both soles reposition, alternating, then settle.
                    foreach (float yaw in new[] { 108f, 288f })
                    {
                        int right = rig.RightTurnSteps, left = rig.LeftTurnSteps;
                        Aim(yaw);
                        string clip = yaw > 200f ? "180" : "90";
                        if (record && clip == "180" && (kind == SurvivorKind.Heavy || kind == SurvivorKind.Scout))
                            yield return Record(rig, $"{kind}_StandingTurn180", 42, () => CheckFeet("turn"));
                        yield return Hold(.9f, () => CheckFeet(clip + " turn"));
                        Assert.Greater(rig.RightTurnSteps, right, $"{kind} {clip} right step");
                        Assert.Greater(rig.LeftTurnSteps, left, $"{kind} {clip} left step");
                        Assert.IsFalse(rig.TurnStepping, $"{kind} {clip} settled");
                        Assert.That(rig.StandingFootLag, Is.LessThanOrEqualTo(Settle + .5f), $"{kind} {clip} settled lag");
                        Assert.That(Vector3.Angle(rig.transform.forward, weapon.AimDirection), Is.LessThan(3f), $"{kind} {clip} facing");
                        CheckWeaponHands(clip + " turn");
                    }

                    // Continuous mouse rotation: feet never exceed the pivot limit or sink.
                    before = Steps();
                    float sweep = 288f;
                    yield return Hold(1.4f, () =>
                    {
                        sweep += 300f * Time.deltaTime;
                        Aim(sweep);
                        CheckFeet("continuous");
                    });
                    Assert.Greater(Steps(), before + 2, kind + " continuous turn steps");

                    // Moving turns: locomotion owns the feet, speeds unchanged.
                    Aim(0f);
                    yield return Hold(.6f);
                    Keys(Key.W);
                    yield return Hold(.5f);
                    before = Steps();
                    yield return Hold(.5f, () =>
                    {
                        Aim(Mathf.Sin(Time.time * 6f) * 60f);
                        Assert.That(rig.StandWeight, Is.EqualTo(0f), kind + " walking turn uses locomotion");
                    });
                    Assert.AreEqual(before, Steps(), kind + " no idle steps while walking");
                    Assert.AreEqual(stats.WalkSpeed, TravelSpeed(), .16f, kind + " walk speed");
                    Keys(Key.W, Key.LeftShift);
                    Aim(0f, false);
                    yield return Hold(.6f, () => { });
                    Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), kind + " sprint clip");
                    Assert.AreEqual(stats.RunSpeed, TravelSpeed(), .16f, kind + " sprint speed");
                    Assert.AreEqual(0f, rig.StandWeight, kind + " sprint uses locomotion");
                    // Aiming backward while sprinting keeps the approved walk backpedal.
                    Aim(180f);
                    yield return Hold(.5f);
                    Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Walk"), kind + " backpedal clip");
                    Assert.Less(animator.GetFloat("GaitRate"), 0f, kind + " backpedal");
                    Assert.AreEqual(stats.RunSpeed, TravelSpeed(), .16f, kind + " reverse sprint speed");
                    Assert.Greater(Vector3.Dot(rig.transform.forward, weapon.AimDirection), .6f, kind + " backward aim");
                    Assert.AreEqual(0f, rig.StandWeight, kind + " backpedal uses locomotion");
                    Keys();
                    Aim(180f, false);
                    yield return Hold(.5f);

                    // Loaded reversal: soles step around a pivot while the crate and grips stay fixed.
                    MoveToStart();
                    crate.transform.position = body.position + rig.transform.forward * 1.1f - Vector3.up * .75f;
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    Keys(Key.E);
                    yield return null;
                    Keys();
                    Assert.AreSame(crate, carrier.CarriedCargo, kind + " pickup");
                    float deadline = Time.realtimeSinceStartup + 10f;
                    while (!animator.GetCurrentAnimatorStateInfo(0).IsName("CarryIdle") && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("CarryIdle"), kind + " carry idle");
                    var local = crate.transform.localPosition;
                    var localRotation = crate.transform.localRotation;
                    // Face the W travel direction first, then reverse with S for a full loaded turn.
                    Keys(Key.W);
                    yield return Hold(.6f);
                    Keys(Key.S);
                    yield return null;
                    float heading = rig.transform.eulerAngles.y;
                    before = Steps();
                    float pivotWeight = 0f;
                    var previous = rig.transform.rotation;
                    Action carryFrame = () =>
                    {
                        Assert.AreSame(rig.CargoSocket.transform, crate.transform.parent, kind + " socket");
                        Assert.That(Vector3.Distance(local, crate.transform.localPosition), Is.LessThan(.001f), kind + " crate local");
                        Assert.That(Quaternion.Angle(localRotation, crate.transform.localRotation), Is.LessThan(.1f), kind + " crate rotation");
                        var offset = new Vector3(crate.Size.x * .5f + .008f, -.015f, -crate.Size.z * .5f + .07f);
                        Assert.That(Vector3.Distance(rightHand.position, crate.transform.position + crate.transform.rotation * offset), Is.LessThan(.035f), kind + " carry right hand");
                        offset.x = -offset.x;
                        Assert.That(Vector3.Distance(leftHand.position, crate.transform.position + crate.transform.rotation * offset), Is.LessThan(.035f), kind + " carry left hand");
                        // Gameplay turn rate is unchanged and the visual never rotates faster than it.
                        Assert.That(Quaternion.Angle(previous, rig.transform.rotation), Is.LessThanOrEqualTo(420f * Time.deltaTime + .5f), kind + " carry turn rate");
                        previous = rig.transform.rotation;
                        pivotWeight = Mathf.Max(pivotWeight, rig.StandWeight);
                    };
                    if (record && kind == SurvivorKind.Navy) yield return Record(rig, "Navy_CarryTurn", 42, carryFrame);
                    yield return Hold(.9f, carryFrame);
                    Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(heading, rig.transform.eulerAngles.y)), 150f, kind + " carry reversal");
                    Assert.Greater(pivotWeight, .3f, kind + " carry pivot presented");
                    Assert.Greater(Steps(), before, kind + " carry pivot steps");
                    Keys();
                    yield return Hold(.5f, carryFrame);
                    Debug.Log($"{kind}: steps R{rig.RightTurnSteps} L{rig.LeftTurnSteps}, walk/sprint speeds verified, carry pivot weight {pivotWeight:F2}.");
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

        // Writes a numbered PNG sequence from the gameplay 45° angle, one image every second frame.
        static IEnumerator Record(ScoutReconVisual rig, string name, int frames, Action perFrame)
        {
            var camera = Camera.main;
            var target = RenderTexture.GetTemporary(480, 360, 24);
            var pixels = new Texture2D(480, 360, TextureFormat.RGB24, false);
            string folder = Path.GetFullPath("../ArtSource/Survivors/TurnReview/" + name);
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
                        camera.transform.position = rig.transform.position + Vector3.up * .7f - camera.transform.forward * 30f;
                        camera.orthographicSize = 1.6f;
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 480, 360), 0, 0);
                        File.WriteAllBytes(Path.Combine(folder, $"{i / 2:D2}.png"), pixels.EncodeToPNG());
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
