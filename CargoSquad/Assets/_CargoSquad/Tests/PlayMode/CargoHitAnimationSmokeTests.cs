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
using Phase = CargoSquad.Visuals.ScoutReconVisual.LoadPhase;

namespace CargoSquad.Tests
{
    public sealed class CargoHitAnimationSmokeTests
    {
        [UnityTest]
        public IEnumerator FourSurvivorsKeepCargoAndTransferPosesOnHit()
        {
            string previousSave = BunkerRepository.FilePathOverride;
            int previousRate = Time.captureFramerate;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "CargoHit-" + Guid.NewGuid() + ".json");
                Time.captureFramerate = 60;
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
                    Assert.IsTrue(selection.HasStarted);
                    Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
                    var active = selection.ActiveVisual;
                    var rig = active.GetComponent<ScoutReconVisual>();
                    var player = active.GetComponentInParent<PlayerController>();
                    var carrier = player.GetComponent<CargoInteractor>();
                    var health = player.GetComponent<Health>();
                    var body = player.GetComponent<Rigidbody>();
                    var crate = Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;
                    Transform receiver = rig.WeaponPivot.parent;
                    Assert.IsTrue(Field<Transform>(rig, "head"), kind + " head joint");
                    var right = Field<Transform>(rig, "rightHand");
                    var left = Field<Transform>(rig, "leftHand");
                    int presented = 0, changes = 0;
                    rig.HitPresented += () => presented++;
                    carrier.CarriedCargoChanged += _ => changes++;
                    body.position = new Vector3(0f, 1f, -7f);
                    body.transform.position = body.position;
                    body.linearVelocity = Vector3.zero;
                    crate.transform.position = body.position + active.transform.forward * 1.1f - Vector3.up * .75f;
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    yield return PressE(keyboard);
                    Assert.AreSame(crate, carrier.CarriedCargo, kind.ToString());

                    yield return CheckTransfer(rig, health, Phase.Holster);
                    yield return CheckTransfer(rig, health, Phase.Pickup);
                    if (kind == SurvivorKind.Navy) Capture("Navy_PickupHit", rig.transform.position);
                    yield return WaitFor(rig, Phase.Carry);
                    yield return new WaitForSeconds(.25f);
                    Assert.AreSame(rig.CargoSocket.transform, crate.transform.parent);
                    var size = crate.Size;
                    Vector3 rightGrip = new Vector3(size.x * .5f + .008f, -.015f, -size.z * .5f + .07f);
                    Vector3 leftGrip = new Vector3(-rightGrip.x, rightGrip.y, rightGrip.z);
                    float rightBefore = Error(right, rightGrip);
                    float leftBefore = Error(left, leftGrip);
                    Vector3 attached = crate.transform.localPosition;
                    health.ApplyDamageFrom(4f, Vector3.right, true);
                    for (int i = 0; i < 13; i++)
                    {
                        yield return new WaitForEndOfFrame();
                        Assert.AreEqual(Phase.Carry, rig.Phase, kind.ToString());
                        Assert.AreSame(rig.CargoSocket.transform, crate.transform.parent);
                        Assert.That(Vector3.Distance(crate.transform.localPosition, attached), Is.LessThan(.001f));
                        Assert.That(Error(right, rightGrip), Is.LessThan(Mathf.Max(.023f, rightBefore + .023f)), kind + " right grip");
                        Assert.That(Error(left, leftGrip), Is.LessThan(Mathf.Max(.023f, leftBefore + .023f)), kind + " left grip");
                        var state = rig.Animator.GetCurrentAnimatorStateInfo(0);
                        Assert.IsTrue(state.IsName("CarryIdle") || state.IsName("CarryWalk"));
                        if (i == 3)
                        {
                            Assert.AreSame(rig.DamageRecoilChest, Field<Transform>(rig, "flinchBone"));
                            if (kind == SurvivorKind.Heavy) Capture("Heavy_CarryHit", rig.transform.position);
                        }
                    }
                    yield return PressE(keyboard);
                    Assert.IsNull(carrier.CarriedCargo, kind.ToString());
                    var landing = crate.transform.position;
                    yield return CheckTransfer(rig, health, Phase.Drop);
                    yield return CheckTransfer(rig, health, Phase.Unholster);
                    yield return WaitFor(rig, Phase.Ready);
                    yield return new WaitForSeconds(.28f);
                    Assert.IsNull(Field<Transform>(rig, "flinchBone"));
                    Assert.AreSame(receiver, rig.WeaponPivot.parent);
                    Assert.That(Vector3.Distance(landing, crate.transform.position), Is.LessThan(.001f));
                    Assert.AreEqual(2, changes);
                    Assert.AreEqual(5, presented, kind.ToString());
                    Assert.IsTrue(rig.Animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
                    Debug.Log($"{kind}: hit during each transfer stage and carry; right/left neutral grip errors {rightBefore:F3}/{leftBefore:F3} m.");
                    float Error(Transform hand, Vector3 grip) =>
                        Vector3.Distance(hand.position, crate.transform.position + crate.transform.rotation * grip);
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                Time.captureFramerate = previousRate;
                BunkerRepository.FilePathOverride = previousSave;
                Time.timeScale = 1f;
            }
        }

        static IEnumerator PressE(Keyboard keyboard)
        {
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, default(KeyboardState));
            yield return null;
        }

        static IEnumerator WaitFor(ScoutReconVisual rig, Phase phase)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (rig.Phase != phase && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(phase, rig.Phase, rig.name);
        }

        static IEnumerator CheckTransfer(ScoutReconVisual rig, Health health, Phase phase)
        {
            yield return WaitFor(rig, phase);
            var parent = rig.WeaponPivot.parent;
            health.ApplyDamageFrom(4f, Vector3.right, true);
            yield return null;
            yield return new WaitForEndOfFrame();
            Assert.AreEqual(phase, rig.Phase);
            Assert.AreSame(parent, rig.WeaponPivot.parent);
            var bone = Field<Transform>(rig, "flinchBone");
            Assert.IsTrue(bone && string.Equals(bone.name, "Head", StringComparison.OrdinalIgnoreCase), rig.name + " " + phase);
            if (phase == Phase.Holster || phase == Phase.Unholster)
                Assert.That(Vector3.Distance(Field<Transform>(rig, "rightHand").position,
                    Field<Transform>(rig, "rightGrip").position), Is.LessThan(.005f));
            Assert.IsFalse(rig.Animator.GetCurrentAnimatorStateInfo(0).IsName("Hit"));
        }

        static T Field<T>(ScoutReconVisual rig, string name) =>
            (T)typeof(ScoutReconVisual).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig);

        static void Capture(string label, Vector3 position)
        {
            if (!File.Exists("Temp/CharacterArt/cargo-hit-record")) return;
            var camera = Camera.main;
            var oldPosition = camera.transform.position;
            var oldRotation = camera.transform.rotation;
            float zoom = camera.orthographicSize;
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.orthographicSize = 2.3f;
                camera.transform.rotation = Quaternion.Euler(45f, 145f, 0f);
                camera.transform.position = position + Vector3.up * .7f - camera.transform.forward * 30f;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                string folder = Path.GetFullPath("../ArtSource/Survivors/CargoHitReview");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, label + "_Seed101.png"), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                camera.orthographicSize = zoom;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }
    }
}
#endif
