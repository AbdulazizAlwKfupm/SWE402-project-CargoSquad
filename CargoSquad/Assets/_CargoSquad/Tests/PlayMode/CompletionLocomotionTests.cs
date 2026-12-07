#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
 public sealed class CompletionLocomotionTests
 {
  CharacterSelection selection;PlayerController player;Keyboard keyboard;GameObject floor;
  [UnitySetUp]public IEnumerator Load()
  {
   BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Locomotion-"+Guid.NewGuid()+".json");
   DeploymentSeeds.ReplayNextForDebug(303);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
   selection=Object.FindFirstObjectByType<CharacterSelection>();player=Object.FindFirstObjectByType<PlayerController>();Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();keyboard=InputSystem.AddDevice<Keyboard>();
  }
  [UnityTearDown]public IEnumerator Cleanup(){if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);if(floor)Object.Destroy(floor);Time.timeScale=1;yield return null;}
  IEnumerator Drive(float seconds,params Key[] keys){InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys));yield return new WaitForSeconds(seconds);}
  [UnityTest]public IEnumerator HeavyActualLegAnimationAndUpright()=>Check(0);
  [UnityTest]public IEnumerator MedicActualLegAnimationAndUpright()=>Check(1);
  [UnityTest]public IEnumerator ScoutActualLegAnimationAndUpright()=>Check(2);
  [UnityTest]public IEnumerator NavyActualLegAnimationAndUpright()=>Check(3);
  IEnumerator Check(int index)
  {
   selection.SelectCharacter(index);selection.StartSelectedCharacter();yield return null;yield return null;
   floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(1000,-.25f,1000);floor.transform.localScale=new Vector3(60,.5f,60);
   var body=player.GetComponent<Rigidbody>();body.position=new Vector3(1000,1,1000);body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForSeconds(.2f);
   var visual=selection.ActiveVisual;var animator=visual.Animator;Assert.That(animator.applyRootMotion,Is.False);var scale=visual.transform.localScale;var offset=visual.transform.localPosition;
   var bones=animator.isHuman?new[]{animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg)}:visual.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r=>r.bones).Distinct().Where(b=>b.name.ToLowerInvariant().Contains("leg") || b.name.ToLowerInvariant().Contains("thigh") || b.name.ToLowerInvariant().Contains("calf")).ToArray();Assert.That(bones.Length,Is.GreaterThan(0));
   yield return Drive(.4f,Key.W);Assert.That(body.linearVelocity.z,Is.EqualTo(visual.Definition.WalkSpeed).Within(.3f));
   var poses=bones.Select(b=>b.localRotation).ToArray();float change=0;
   for(int sample=0;sample<10;sample++){yield return new WaitForSeconds(.04f);for(int i=0;i<bones.Length;i++)change=Mathf.Max(change,Quaternion.Angle(poses[i],bones[i].localRotation));}
   Assert.That(change,Is.GreaterThan(5),"Actual limb joints must articulate.");
   yield return Drive(.4f,Key.W,Key.LeftShift);Assert.That(body.linearVelocity.z,Is.EqualTo(visual.Definition.RunSpeed).Within(.3f));Assert.That(animator.GetCurrentAnimatorClipInfo(0).Any(c=>c.clip.name.IndexOf("run",StringComparison.OrdinalIgnoreCase)>=0),Is.True);
   foreach(var pair in new[]{(Key.A,Vector3.left),(Key.S,Vector3.back),(Key.D,Vector3.right)}){yield return Drive(.6f,pair.Item1);Assert.That(Vector3.Angle(visual.transform.forward,pair.Item2),Is.LessThan(8));}
   yield return Drive(.5f);Assert.That(animator.GetCurrentAnimatorClipInfo(0).Any(c=>c.clip.name.IndexOf("idle",StringComparison.OrdinalIgnoreCase)>=0),Is.True);
   Assert.That(visual.transform.localScale,Is.EqualTo(scale));Assert.That(visual.transform.localPosition,Is.EqualTo(offset));Assert.That(Vector3.Angle(visual.transform.up,Vector3.up),Is.LessThan(.1f));
  }
  [UnityTest]public IEnumerator ScoutSquareCarryAndDropUseItsOwnSockets()=>Carry(2);
  [UnityTest]public IEnumerator NavySquareCarryAndDropUseItsOwnSockets()=>Carry(3);
  IEnumerator Carry(int index)
  {
   selection.SelectCharacter(index);selection.StartSelectedCharacter();yield return null;yield return null;
   floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(1000,-.25f,1000);floor.transform.localScale=new Vector3(30,.5f,30);
   var carryingSettings=new UnityEditor.SerializedObject(player.GetComponent<CargoSquad.Cargo.CargoInteractor>());carryingSettings.FindProperty("ground").objectReferenceValue=floor.GetComponent<BoxCollider>();carryingSettings.ApplyModifiedPropertiesWithoutUndo();
   var body=player.GetComponent<Rigidbody>();body.position=new Vector3(1000,1,1000);body.linearVelocity=Vector3.zero;
   var cargo=Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;cargo.transform.position=new Vector3(1000,.3f,1001.1f);Physics.SyncTransforms();
   var pad=InputSystem.AddDevice<Gamepad>();
   try
   {
    InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.West));yield return null;yield return null;InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;
    Assert.That(player.GetComponent<CargoSquad.Cargo.CargoInteractor>().CarriedCargo,Is.SameAs(cargo));
    var generic=selection.ActiveVisual.GetComponent<CargoSquad.Visuals.ScoutReconVisual>();float end=Time.time+8;
    while(generic.Phase!=CargoSquad.Visuals.ScoutReconVisual.LoadPhase.Carry && Time.time<end)yield return null;
    Assert.That(generic.Phase,Is.EqualTo(CargoSquad.Visuals.ScoutReconVisual.LoadPhase.Carry));Assert.That(selection.ActiveVisual.Weapon.parent,Is.SameAs(selection.ActiveVisual.StowSocket));
    Assert.That(selection.ActiveVisual.StowSocket.name.ToLowerInvariant(),Does.Not.Contain("foot"));Assert.That(player.GetComponent<PlayerWeapon>().CanUse,Is.False);
    InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.LeftShoulder));yield return null;yield return null;Assert.That(player.GetComponent<CharacterAbility>().CooldownRemaining,Is.Zero);
    InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.West));yield return null;yield return null;InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;
    Assert.That(player.GetComponent<CargoSquad.Cargo.CargoInteractor>().CarriedCargo,Is.Null);end=Time.time+8;
    while(generic.Phase!=CargoSquad.Visuals.ScoutReconVisual.LoadPhase.Ready && Time.time<end)yield return null;
    Assert.That(generic.Phase,Is.EqualTo(CargoSquad.Visuals.ScoutReconVisual.LoadPhase.Ready));Assert.That(selection.ActiveVisual.Weapon.parent,Is.SameAs(selection.ActiveVisual.HandSocket));
   }
   finally{if(pad.added)InputSystem.RemoveDevice(pad);}
  }
  [UnityTest]public IEnumerator DeathKeepsStorageAndClearsOnlyTheFallenSurvivorLoadout()
  {
   var session=selection.GetComponent<BunkerSession>();var record=session.Record(0);record.storage.healing=2;record.armor=20;record.carried.ammo=10;session.Repository.Save();selection.StartSelectedCharacter();yield return null;yield return null;
   player.GetComponent<Health>().ApplyDamage(10000);yield return null;yield return null;
   var data=new BunkerRepository();var fallen=data.Data.survivors.Single(r=>r.id=="Heavy");Assert.That(fallen.health,Is.Zero);Assert.That(fallen.armor,Is.Zero);Assert.That(fallen.magazine+fallen.reserve+fallen.carried.ammo,Is.Zero);Assert.That(fallen.storage.healing,Is.EqualTo(2));
   Assert.That(session.Record(1).health,Is.EqualTo(selection.GetVisual(1).Definition.MaxHealth));Assert.That(session.CanDeploy(0),Is.False);
  }
 }
}
#endif
