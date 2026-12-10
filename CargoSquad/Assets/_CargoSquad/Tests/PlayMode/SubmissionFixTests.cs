#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
 public sealed class SubmissionFixTests
 {
  CharacterSelection selection;BunkerSession session;PlayerController player;SecretCargoPuzzle puzzle;Gamepad pad;
  [UnitySetUp]public IEnumerator Load(){BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Submission-"+Guid.NewGuid()+".json");yield return Scene(101);pad=InputSystem.AddDevice<Gamepad>();}
  IEnumerator Scene(int seed){DeploymentSeeds.ReplayNextForDebug(seed);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;selection=Object.FindFirstObjectByType<CharacterSelection>();session=selection.GetComponent<BunkerSession>();player=Object.FindFirstObjectByType<PlayerController>();puzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>();Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();}
  [UnityTearDown]public IEnumerator Cleanup(){if(pad!=null && pad.added)InputSystem.RemoveDevice(pad);Time.timeScale=1;yield return null;}
  IEnumerator Press(GamepadButton button){InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));yield return null;yield return null;InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;}
  void Touch(int index){var station=selection.BasePreview.Room.Find(selection.GetName(index)+" Hologram Bay");selection.BasePreview.View.transform.position=station.position+new Vector3(0,1.65f,1.05f);}
  [UnityTest]public IEnumerator RestartCancelKeepsSavedHealthAndSupplies()
  {
   var record=session.Record(1);record.health=0;record.storage.ammo=77;record.carried.healing=2;session.Repository.Save();Touch(1);yield return null;yield return null;Assert.That(session.RestartChoiceOpen,Is.True);Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("Cancel"));
   CompletionPresentationTests.Capture(selection.BasePreview.View,"defeated-survivor-choice.png",1280,800);yield return Press(GamepadButton.South);Assert.That(session.RestartChoiceOpen,Is.False);Assert.That(record.health,Is.Zero);Assert.That(record.storage.ammo,Is.EqualTo(77));Assert.That(record.carried.healing,Is.EqualTo(2));Assert.That(selection.HasStarted,Is.False);
  }
  [UnityTest]public IEnumerator HeavyCanResetAndPlayAgain()=>Restart(0);
  [UnityTest]public IEnumerator ReserveRoomKeepsRequiredRoutesAfterObstacleCarving()
  {
   foreach(int seed in new[]{-172967810,-799595095})
   {
    yield return Scene(seed);yield return new WaitForSecondsRealtime(.5f);
    var generator=Object.FindFirstObjectByType<SeededMapGenerator>();var points=generator.Planner.RequiredPoints(generator.Plan);
    Assert.That(NavMesh.SamplePosition(points[0],out var start,.65f,NavMesh.AllAreas),Is.True);
    foreach(var point in points.Skip(1))
    {
     Assert.That(NavMesh.SamplePosition(point,out var goal,.65f,NavMesh.AllAreas),Is.True);
     var route=new NavMeshPath();Assert.That(NavMesh.CalculatePath(start.position,goal.position,NavMesh.AllAreas,route),Is.True);
     var room=Object.FindFirstObjectByType<ReservePackageRoom>();
     Assert.That(route.status,Is.EqualTo(NavMeshPathStatus.PathComplete),"seed "+seed+" goal "+point+" reserve room "+(room?room.transform.position.ToString():"none"));
    }
   }
  }
  [UnityTest]public IEnumerator MedicCanResetAndPlayAgain()=>Restart(1);
  [UnityTest]public IEnumerator ScoutCanResetAndPlayAgain()=>Restart(2);
  [UnityTest]public IEnumerator NavyCanResetAndPlayAgain()=>Restart(3);
  IEnumerator Restart(int index)
  {
   var record=session.Record(index);record.health=0;record.armor=99;record.magazine=record.reserve=0;record.storage.ammo=80;record.carried.healing=2;int other=(index+1)%4;session.Record(other).health=14;session.Record(other).storage.armor=50;session.SharedStorage.ammo=30;session.Repository.Save();Touch(index);yield return null;yield return null;
   // A dead survivor's restart now starts a whole new game (same reset as Reset All Progress) and returns to selection.
   Assert.That(session.RestartChoiceOpen,Is.True);yield return Press(GamepadButton.DpadUp);Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("Reset Entire Game"));yield return Press(GamepadButton.South);for(int f=0;f<20;f++)yield return null;
   Assert.That(session.RestartChoiceOpen,Is.False);Assert.That(selection.HasStarted,Is.False);Assert.That(selection.SelectedIndex,Is.EqualTo(index));var gun=player.GetComponent<PlayerWeapon>().GetDefinition((SurvivorKind)index);
   record=session.Record(index);Assert.That(record.health,Is.EqualTo(selection.GetVisual(index).Definition.MaxHealth));Assert.That(record.magazine,Is.EqualTo(gun.magazineCapacity));Assert.That(record.reserve,Is.EqualTo(gun.reserveAmmunition));Assert.That(record.armor,Is.Zero);Assert.That(record.storage.ammo+record.carried.healing,Is.Zero);
   Assert.That(session.Record(other).health,Is.EqualTo(selection.GetVisual(other).Definition.MaxHealth));Assert.That(session.Record(other).storage.armor,Is.Zero);Assert.That(session.SharedStorage.ammo,Is.Zero);
   var saved=new BunkerRepository();Assert.That(saved.Data.survivors.Single(r=>r.id==((SurvivorKind)index).ToString()).health,Is.EqualTo(selection.GetVisual(index).Definition.MaxHealth));Assert.That(saved.Data.storage.ammo,Is.Zero);
  }
  [UnityTest]public IEnumerator PasswordDoorBlocksUntilCorrectCodeThenThePackageIsInside()
  {
   selection.StartSelectedCharacter();yield return null;yield return null;var room=puzzle.PackageRoom;Assert.That(room,Is.Not.Null);Assert.That(room.IsOpen,Is.False);Assert.That(room.DoorCollider.enabled,Is.True);Assert.That(room.ContainsInteriorPoint(room.PackagePosition),Is.True);
   var from=room.Approach+Vector3.up;var to=room.PackagePosition+Vector3.up*.75f;Assert.That(Physics.Linecast(from,to,out var hit,~0,QueryTriggerInteraction.Ignore),Is.True);Assert.That(hit.collider,Is.SameAs(room.DoorCollider));
   for(int i=0;i<4;i++)puzzle.CollectFragment(i);var body=player.GetComponent<Rigidbody>();body.position=from;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;Assert.That(puzzle.Open(),Is.True);
   foreach(char digit in puzzle.Code)puzzle.EnterDigit(digit-'0');Assert.That(puzzle.SubmitCode(),Is.True);Assert.That(room.IsOpen,Is.True);Assert.That(room.DoorCollider.enabled,Is.False);Assert.That(room.ContainsInteriorPoint(puzzle.Reward.transform.position),Is.True);puzzle.Close();yield return new WaitForSeconds(.8f);
   NavMesh.SamplePosition(room.Approach,out var a,1,NavMesh.AllAreas);NavMesh.SamplePosition(room.PackagePosition,out var b,1,NavMesh.AllAreas);var path=new NavMeshPath();Assert.That(NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path),Is.True);Assert.That(path.status,Is.EqualTo(NavMeshPathStatus.PathComplete));CompletionPresentationTests.Capture(Camera.main,"unlocked-package-room.png",1280,800);
  }
  [UnityTest]public IEnumerator PackageRoomFitsDifferentGeneratedLayouts()
  {
   foreach(int seed in new[]{101,202,303,405})
   {
    if(seed!=101)yield return Scene(seed);Assert.That(puzzle.PackageRoom,Is.Not.Null);Assert.That(puzzle.PackageRoom.DoorCollider.enabled,Is.True);var map=Object.FindFirstObjectByType<SeededMapGenerator>();
    Assert.That(Vector3.Distance(puzzle.transform.position,map.Plan.CargoPosition),Is.GreaterThan(5));
    for(int i=0;i<12;i++)if(CargoSquad.FieldPlacement.TryFind(GameObject.Find("Ground").GetComponent<BoxCollider>(),player.transform.position,out var point))Assert.That(puzzle.PackageRoom.ContainsInteriorPoint(point),Is.False,"A required code fragment must not spawn behind the locked door.");
   }
  }
  [UnityTest]public IEnumerator CompactMapUsesActualObjectivesAndTriangleReloadIsVisible()
  {
   selection.SelectCharacter(3);selection.StartSelectedCharacter();yield return null;yield return null;var map=selection.GetComponent<ObjectiveMiniMap>();float end=Time.time+3;while(!map.Ready && Time.time<end)yield return null;Assert.That(map.Ready,Is.True,$"Nav routes missing: cargo={map.RouteToCargo.Length}, heli={map.RouteToHelicopter.Length}");Assert.That(map.CargoPoint,Is.EqualTo(Object.FindFirstObjectByType<SeededMapGenerator>().Plan.CargoPosition));Assert.That(map.HelicopterPoint,Is.EqualTo(Object.FindFirstObjectByType<CargoExtraction>().transform.position));Assert.That(map.Panel.sizeDelta.x,Is.LessThanOrEqualTo(220));Assert.That(map.Panel.sizeDelta.y,Is.LessThanOrEqualTo(180));Assert.That(map.Panel.GetComponentsInParent<UnityEngine.UI.GraphicRaycaster>().Length,Is.Zero);
   var gun=player.GetComponent<PlayerWeapon>();gun.RestoreAmmo(1,20);yield return Press(GamepadButton.North);Assert.That(gun.Reloading,Is.True,$"canUse={gun.CanUse}, mag={gun.Magazine}, reserve={gun.Reserve}, scale={Time.timeScale}, pad={PlayerInputContext.GamepadInUse}");Assert.That(player.GetComponent<CharacterAbility>().CooldownRemaining,Is.Zero);Assert.That(Object.FindFirstObjectByType<SurvivorHud>().GetComponentsInChildren<TMP_Text>().Single(t=>t.name=="Ammo").text,Does.Contain("<sprite name=\"Triangle\"> RELOAD"));
   var drawing=map.GetComponentInChildren<ObjectiveMapGraphic>();drawing.Rebuild(UnityEngine.UI.CanvasUpdate.PreRender);Assert.That(drawing.canvasRenderer.GetMesh().vertexCount,Is.GreaterThan(80),"The map must render actual lines and markers, not just an empty panel.");
   CompletionPresentationTests.Capture(Camera.main,"compact-objective-map.png",1280,800);CompletionPresentationTests.Capture(Camera.main,"compact-objective-map-800.png",800,600);
  }
 }
}
#endif
