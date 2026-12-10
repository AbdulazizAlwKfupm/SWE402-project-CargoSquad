#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
 public sealed class CompletionControllerTests
 {
  Gamepad pad;Keyboard keyboard;CharacterSelection selection;PlayerController player;
  [UnitySetUp]public IEnumerator Load()
  {
   BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Controls-"+Guid.NewGuid()+".json");
   DeploymentSeeds.ReplayNextForDebug(101);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
   selection=Object.FindFirstObjectByType<CharacterSelection>();player=Object.FindFirstObjectByType<PlayerController>();
   Debug.Log("Native gamepads before simulation: "+string.Join(",",Gamepad.all));pad=InputSystem.AddDevice<Gamepad>();keyboard=InputSystem.AddDevice<Keyboard>();
   Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
  }
  [UnityTearDown]public IEnumerator Cleanup(){if(pad!=null && pad.added)InputSystem.RemoveDevice(pad);if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);Time.timeScale=1;yield return null;}
  IEnumerator State(GamepadState state){InputSystem.QueueStateEvent(pad,state);yield return null;yield return null;}
  IEnumerator Deploy(int index){selection.SelectCharacter(index);selection.StartSelectedCharacter();yield return null;yield return null;yield return new WaitForSeconds(.15f);}
  [UnityTest]public IEnumerator BunkerSticksStorageCrossAndCircle()
  {
   var camera=selection.BasePreview.View;var before=camera.transform.position;
   yield return State(new GamepadState {leftStick=new Vector2(.1f,.1f)});Assert.That(Vector3.Distance(before,camera.transform.position),Is.LessThan(.01f));
   yield return State(new GamepadState {leftStick=Vector2.up});yield return new WaitForSecondsRealtime(.12f);Assert.That(Vector3.Distance(before,camera.transform.position),Is.GreaterThan(.1f));
   var rotation=camera.transform.rotation;yield return State(new GamepadState{rightStick=Vector2.right});yield return new WaitForSecondsRealtime(.12f);Assert.That(Quaternion.Angle(rotation,camera.transform.rotation),Is.GreaterThan(.1f));
   yield return State(new GamepadState());var session=selection.GetComponent<BunkerSession>();session.OpenStorage();yield return null;
   Assert.That(EventSystem.current.currentSelectedGameObject,Is.Not.Null);yield return State(new GamepadState().WithButton(GamepadButton.East));Assert.That(session.MenuOpen,Is.False);
  }
  [UnityTest]public IEnumerator MovementSprintAimAndDeviceReconnect()
  {
   yield return Deploy(1);var body=player.GetComponent<Rigidbody>();
   yield return State(new GamepadState{leftStick=new Vector2(.1f,.1f)});yield return new WaitForFixedUpdate();Assert.That(new Vector2(body.linearVelocity.x,body.linearVelocity.z).magnitude,Is.LessThan(.1f));
   yield return State(new GamepadState{leftStick=Vector2.up});yield return new WaitForFixedUpdate();float walk=body.linearVelocity.z;Assert.That(walk,Is.EqualTo(selection.ActiveVisual.Definition.WalkSpeed).Within(.25f));
   yield return State(new GamepadState{leftStick=Vector2.up,leftTrigger=.4f});yield return new WaitForFixedUpdate();Assert.That(body.linearVelocity.z,Is.GreaterThan(walk));
   yield return State(new GamepadState{rightStick=Vector2.left});Assert.That(player.GetComponent<PlayerWeapon>().AimDirection.x,Is.LessThan(-.9f));
   InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.A));yield return null;yield return new WaitForFixedUpdate();Assert.That(PlayerInputContext.GamepadInUse,Is.False);Assert.That(body.linearVelocity.x,Is.LessThan(-.1f));
   InputSystem.QueueStateEvent(keyboard,new KeyboardState());InputSystem.RemoveDevice(pad);yield return null;Assert.That(PlayerInputContext.GamepadInUse,Is.False);
   pad=InputSystem.AddDevice<Gamepad>();yield return State(new GamepadState{rightStick=Vector2.right});Assert.That(PlayerInputContext.GamepadInUse,Is.True);
  }
  [UnityTest]public IEnumerator TriggerThresholdSemiAutomaticAndPauseBlock()
  {
   yield return Deploy(1);var gun=player.GetComponent<PlayerWeapon>();int before=gun.Magazine;
   yield return State(new GamepadState{rightTrigger=.15f});Assert.That(gun.Magazine,Is.EqualTo(before));
   yield return State(new GamepadState{rightTrigger=.35f});Assert.That(gun.Magazine,Is.EqualTo(before-1));yield return new WaitForSeconds(.5f);Assert.That(gun.Magazine,Is.EqualTo(before-1));
   yield return State(new GamepadState());yield return State(new GamepadState().WithButton(GamepadButton.Start));
   var pause=selection.GetComponent<GameplayPauseMenu>();Assert.That(pause.Visible,Is.True);Assert.That(Time.timeScale,Is.Zero);Assert.That(EventSystem.current.currentSelectedGameObject.name,Is.EqualTo("RESUME"));
   yield return State(new GamepadState{rightTrigger=1}.WithButton(GamepadButton.LeftShoulder));Assert.That(gun.Magazine,Is.EqualTo(before-1));Assert.That(player.GetComponent<CharacterAbility>().CooldownRemaining,Is.Zero);
   yield return State(new GamepadState{rightTrigger=1}.WithButton(GamepadButton.East));Assert.That(pause.Visible,Is.False);
   yield return State(new GamepadState{rightTrigger=1});Assert.That(gun.Magazine,Is.EqualTo(before-1),"Held UI trigger must be released first.");
   yield return State(new GamepadState());yield return new WaitForSeconds(.5f);yield return State(new GamepadState{rightTrigger=1});Assert.That(gun.Magazine,Is.EqualTo(before-2));
  }
  [UnityTest]public IEnumerator HeldDeploymentButtonsDoNotFireOrActivate()
  {
   yield return State(new GamepadState{rightTrigger=1}.WithButton(GamepadButton.LeftShoulder));yield return Deploy(1);var gun=player.GetComponent<PlayerWeapon>();var ability=player.GetComponent<CharacterAbility>();
   Assert.That(gun.Magazine,Is.EqualTo(gun.Definition.magazineCapacity));Assert.That(ability.CooldownRemaining,Is.Zero);
   yield return State(new GamepadState());yield return State(new GamepadState().WithButton(GamepadButton.LeftShoulder));Assert.That(ability.CooldownRemaining,Is.GreaterThan(0));
  }
  [UnityTest]public IEnumerator ScoutBurstAndNavyAutomaticReuseTheirWeapons()
  {
   yield return Deploy(2);var gun=player.GetComponent<PlayerWeapon>();int before=gun.Magazine;yield return State(new GamepadState{rightTrigger=1});yield return new WaitForSeconds(.32f);Assert.That(gun.Magazine,Is.EqualTo(before-3));
  }
  [UnityTest]public IEnumerator NavyAutomaticAndL1Overdrive()
  {
   yield return Deploy(3);var gun=player.GetComponent<PlayerWeapon>();int before=gun.Magazine;yield return State(new GamepadState{rightTrigger=1});yield return new WaitForSeconds(.35f);Assert.That(gun.Magazine,Is.LessThanOrEqualTo(before-2));
   yield return State(new GamepadState());yield return State(new GamepadState().WithButton(GamepadButton.LeftShoulder));Assert.That(player.GetComponent<CharacterAbility>().UnlimitedAmmo,Is.True);int stored=gun.Magazine;
   var rig=selection.ActiveVisual.GetComponent<CargoSquad.Visuals.ScoutReconVisual>();
   var cursorField=typeof(CargoSquad.Visuals.ScoutReconVisual).GetField("recoilCursor",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
   int cursor=(int)cursorField.GetValue(rig),shots=0,pulses=0;gun.Fired+=()=>{shots++;int next=(int)cursorField.GetValue(rig);if(next!=cursor)pulses++;cursor=next;};
   yield return State(new GamepadState{rightTrigger=1});yield return new WaitForSeconds(.35f);Assert.That(gun.Magazine,Is.EqualTo(stored));
   Assert.That(shots,Is.GreaterThan(1));Assert.That(pulses,Is.EqualTo(shots),"Every committed shot advances additive recoil, including wraparound of its three-slot buffer.");
  }
 }
}
#endif
