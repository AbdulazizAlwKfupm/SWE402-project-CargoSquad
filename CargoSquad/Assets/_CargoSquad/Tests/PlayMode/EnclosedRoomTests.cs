#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    public sealed class EnclosedRoomTests
    {
        Keyboard keyboard;
        string previousSave;
        [SetUp] public void Setup() { previousSave = BunkerRepository.FilePathOverride; BunkerRepository.FilePathOverride = System.IO.Path.Combine(Application.temporaryCachePath, "Room-validation-" + System.Guid.NewGuid() + ".json"); }
        [UnityTearDown] public IEnumerator Cleanup() { BunkerRepository.FilePathOverride = previousSave; if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard); Time.timeScale = 1; yield return null; }
        [UnityTest] public IEnumerator AllSurvivorsRevealOnlyOccupiedRoomAndRestoreOnExit()
        {
            DeploymentSeeds.ResetSession();
            keyboard = InputSystem.AddDevice<Keyboard>();
            for (int role = 0; role < 4; role++)
            {
                DeploymentSeeds.ReplayNextForDebug(101 + role * 101);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity", new LoadSceneParameters());
                yield return null; yield return null;
                var generator = Object.FindFirstObjectByType<SeededMapGenerator>();
                Assert.That(generator.NavigationReady, Is.True);
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                selection.SelectCharacter(role); selection.StartSelectedCharacter();
                Object.FindFirstObjectByType<CargoInteractor>().GetComponent<CargoSquad.Combat.Health>().ResetMaximum(100000);
                var body = Object.FindFirstObjectByType<CargoInteractor>().GetComponent<Rigidbody>();
                body.GetComponent<PlayerController>().enabled = false; body.isKinematic = true;
                var carrier = body.GetComponent<CargoInteractor>();
                var cargo = generator.MissionCargo;
                var pickup = cargo.transform.position + Vector3.back * 1.1f; pickup.y = 1;
                body.position = pickup; body.transform.position = pickup; Physics.SyncTransforms();
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E)); yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
                Assert.That(carrier.CarriedCargo, Is.SameAs(cargo));
                var roofs = Object.FindObjectsByType<FadeableWall>(FindObjectsSortMode.None).Where(w => w.roof).ToArray();
                Assert.That(roofs.Length, Is.GreaterThanOrEqualTo(3));
                foreach (var roof in roofs)
                {
                    var colliders = roof.room.GetComponentsInChildren<Collider>().ToDictionary(c => c, c => (c.enabled, c.isTrigger, c.bounds));
                    var camera = Camera.main; camera.GetComponent<TopDownCameraFollow>().enabled = false;
                    var inside = roof.room.TransformPoint(new Vector3(0, 1, 0));
                    Assert.That(NavMesh.SamplePosition(inside, out var destination, 1.5f, NavMesh.AllAreas), Is.True);
                    Assert.That(NavMesh.SamplePosition(new Vector3(-24,0,-17), out var start, .65f, NavMesh.AllAreas), Is.True);
                    var path = new NavMeshPath();
                    Assert.That(NavMesh.CalculatePath(start.position, destination.position, NavMesh.AllAreas, path), Is.True);
                    Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete), roof.room.name + " entrance is reachable");
                    var outside = roof.room.TransformPoint(new Vector3(0,1,roof.room.GetComponent<EnvironmentModule>().ModuleId.Contains("extraction-support") ? -3.6f : -7));
                    camera.transform.SetPositionAndRotation(inside + new Vector3(0, 12, -12), Quaternion.Euler(45,0,0)); camera.orthographicSize = 7;
                    void Move(Vector3 p) { body.position = p; body.transform.position = p; Physics.SyncTransforms(); }
                    Move(outside);
                    yield return new WaitForSecondsRealtime(.7f);
                    if (role == 0 && roof.room.GetComponent<EnvironmentModule>().ModuleId.Contains("extraction-support"))
                        yield return IndustrialExpansionScreenshots.Capture("air-operations-outside");
                    Move(inside); yield return new WaitForSecondsRealtime(.7f);
                    var block = new MaterialPropertyBlock(); roof.GetComponent<Renderer>().GetPropertyBlock(block, 0);
                    Assert.That(block.GetColor("_BaseColor").a, Is.LessThan(.01f));
                    foreach (var other in roofs.Where(r => r.room != roof.room))
                        Assert.That(other.GetComponent<Renderer>().sharedMaterial.renderQueue, Is.LessThan(3000), "Unoccupied roof stays complete");
                    if (role == 0 && roof.room.GetComponent<EnvironmentModule>().ModuleId.Contains("extraction-support"))
                        yield return IndustrialExpansionScreenshots.Capture("air-operations-inside");
                    Move(outside); yield return new WaitForSecondsRealtime(.7f);
                    Assert.That(roof.GetComponent<Renderer>().sharedMaterial.renderQueue, Is.LessThan(3000));
                    foreach (var pair in colliders)
                    {
                        Assert.That(pair.Key.enabled, Is.EqualTo(pair.Value.Item1));
                        Assert.That(pair.Key.isTrigger, Is.EqualTo(pair.Value.Item2));
                        Assert.That(pair.Key.bounds, Is.EqualTo(pair.Value.Item3));
                    }
                    if (role == 0 && roof.room.GetComponent<EnvironmentModule>().ModuleId.Contains("extraction-support"))
                        yield return IndustrialExpansionScreenshots.Capture("air-operations-restored");
                }
                Assert.That(Object.FindObjectsByType<RoomWallOcclusion>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            }
        }
    }
}
#endif
