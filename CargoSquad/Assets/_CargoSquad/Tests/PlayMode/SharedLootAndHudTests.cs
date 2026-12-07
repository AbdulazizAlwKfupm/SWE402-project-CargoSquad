#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
 public sealed class SharedLootAndHudTests
 {
  CharacterSelection selection;BunkerSession session;PlayerController player;Gamepad pad;Keyboard keyboard;Mouse mouse;
  [UnitySetUp]public IEnumerator Setup(){BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Shared-loot-"+Guid.NewGuid()+".json");yield return Load(202);pad=InputSystem.AddDevice<Gamepad>();keyboard=InputSystem.AddDevice<Keyboard>();mouse=InputSystem.AddDevice<Mouse>();InputSystem.QueueStateEvent(mouse,new MouseState{position=Vector2.zero});yield return null;}
  IEnumerator Load(int seed)
  {
   DeploymentSeeds.ReplayNextForDebug(seed);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
   selection=Object.FindFirstObjectByType<CharacterSelection>();session=selection.GetComponent<BunkerSession>();player=Object.FindFirstObjectByType<PlayerController>();Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();Object.FindFirstObjectByType<FieldSupplySpawner>().enabled=false;
  }
  [UnityTearDown]public IEnumerator Cleanup(){foreach(var device in new InputDevice[]{pad,keyboard,mouse})if(device!=null && device.added)InputSystem.RemoveDevice(device);Time.timeScale=1;yield return null;}
  IEnumerator Deploy(int index){selection.SelectCharacter(index);selection.StartSelectedCharacter();yield return null;yield return null;yield return new WaitForSeconds(.2f);}
  [UnityTest]public IEnumerator ArmorHasItsOwnLiveBarWithoutGrowingTheHud()
  {
   session.Record(0).armor=75;yield return Deploy(0);var health=player.GetComponent<Health>();float hp=health.Current;health.ApplyDamage(20);yield return new WaitForSeconds(.2f);var hud=Object.FindFirstObjectByType<SurvivorHud>();Assert.That(hud.ArmorFraction,Is.EqualTo(.55f).Within(.001f));Assert.That(hud.ArmorFill.rectTransform.anchorMax.x,Is.EqualTo(.55f).Within(.02f));Assert.That(health.Current,Is.EqualTo(hp));Assert.That(hud.GetComponent<RectTransform>().sizeDelta.y,Is.LessThanOrEqualTo(164));
   CompletionPresentationTests.Capture(Camera.main,"armor-bar-map.png",1280,800);CompletionPresentationTests.Capture(Camera.main,"armor-bar-map-800.png",800,600);
  }
  [UnityTest]public IEnumerator HeavyCanReloadAndShootCollectedAmmo()=>Ammo(0);
  [UnityTest]public IEnumerator MedicCanReloadAndShootCollectedAmmo()=>Ammo(1);
  [UnityTest]public IEnumerator ScoutCanReloadAndShootCollectedAmmo()=>Ammo(2);
  [UnityTest]public IEnumerator NavyCanReloadAndShootCollectedAmmo()=>Ammo(3);
  IEnumerator Ammo(int index)
  {
   session.Record(index).magazine=session.Record(index).reserve=0;yield return Deploy(index);var gun=player.GetComponent<PlayerWeapon>();var obj=new GameObject("Ammo test pickup");var pickup=obj.AddComponent<FieldSupplyPickup>();pickup.Initialize(SupplyKind.Ammo,24);Assert.That(pickup.TryCollect(player.GetComponent<SurvivorInventory>()),Is.True);Assert.That(pickup.TryCollect(player.GetComponent<SurvivorInventory>()),Is.False);Assert.That(gun.Reserve,Is.EqualTo(24));Assert.That(player.GetComponent<SurvivorInventory>().Supplies.ammo,Is.Zero);
   InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.North));yield return null;yield return null;InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;Assert.That(gun.Reloading,Is.True);float end=Time.time+12;while(gun.Reloading && Time.time<end)yield return null;yield return null;yield return null;Assert.That(gun.Magazine,Is.GreaterThan(0));int before=gun.Magazine;Assert.That(gun.TryFire(),Is.True);Assert.That(gun.Magazine,Is.EqualTo(before-1));session.SaveCurrent();Assert.That(session.Record(index).reserve,Is.EqualTo(24-before));
  }
  [UnityTest]public IEnumerator ExtractedRandomPackageCreditsSharedDrawersAndCanEquipAnotherSurvivor()
  {
   yield return Deploy(0);var cargo=Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;int amount=cargo.ResourceAmount;Assert.That(amount,Is.GreaterThan(0));var kind=cargo.ResourceCategory==CargoResourceCategory.Heal?SupplyKind.Healing:cargo.ResourceCategory==CargoResourceCategory.Ammo?SupplyKind.Ammo:SupplyKind.Armor;
   var body=player.GetComponent<Rigidbody>();body.position=cargo.transform.position+Vector3.back*1.1f+Vector3.up*.75f;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;
   InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));yield return null;yield return null;InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;Assert.That(player.GetComponent<CargoInteractor>().CarriedCargo,Is.SameAs(cargo));
   var extraction=Object.FindFirstObjectByType<CargoExtraction>();body.position=extraction.GetComponent<BoxCollider>().bounds.center;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForSecondsRealtime(.3f);Assert.That(extraction.Result.Outcome,Is.EqualTo(MissionOutcome.CargoRecovered));Assert.That(session.SharedStorage.Get(kind),Is.EqualTo(amount));yield return null;Assert.That(session.SharedStorage.Get(kind),Is.EqualTo(amount));
   yield return Load(303);Assert.That(session.SharedStorage.Get(kind),Is.EqualTo(amount));selection.SelectCharacter(1);var medic=session.Record(1);medic.health=50;medic.armor=0;medic.magazine=medic.reserve=0;Assert.That(session.UseStored(kind),Is.True);Assert.That(session.SharedStorage.Get(kind),Is.LessThan(amount));Assert.That(session.Record(0).health,Is.EqualTo(selection.GetVisual(0).Definition.MaxHealth));
   if(kind==SupplyKind.Healing)Assert.That(medic.health,Is.EqualTo(75));else if(kind==SupplyKind.Armor)Assert.That(medic.armor,Is.GreaterThan(0));else Assert.That(medic.magazine+medic.reserve,Is.GreaterThan(0));
   session.OpenStorage();yield return null;CompletionPresentationTests.Capture(selection.BasePreview.View,"shared-bunker-drawers.png",1280,800);session.CloseStorage();var saved=new BunkerRepository();Assert.That(saved.SharedStorage.Get(kind),Is.EqualTo(session.SharedStorage.Get(kind)));
  }
  [UnityTest]public IEnumerator PackageAndCodeFragmentsHaveLiveLabeledMapMarkers()
  {
   yield return Deploy(0);var map=selection.GetComponent<ObjectiveMiniMap>();var puzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>();float end=Time.time+3;while(map.VisibleFragmentCount<3 && Time.time<end)yield return null;Assert.That(map.VisibleFragmentCount,Is.GreaterThanOrEqualTo(3));Assert.That(map.GetComponentsInChildren<TMP_Text>().Any(t=>t.name=="Package marker" && t.text=="P"),Is.True);
   var note=puzzle.Fragments.First(n=>n);int slot=note.Slot;var body=player.GetComponent<Rigidbody>();body.position=note.transform.position+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return new WaitForSeconds(.2f);Assert.That(puzzle.IsFragmentCollected(slot),Is.True);Assert.That(map.GetComponentsInChildren<TMP_Text>(true).Single(t=>t.name=="Fragment marker "+(slot+1)).gameObject.activeSelf,Is.False);
   var cargo=Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;var old=map.PackagePoint;cargo.transform.position+=Vector3.right*2;yield return new WaitForSeconds(.15f);Assert.That(map.PackagePoint.x,Is.EqualTo(old.x+2).Within(.001f));var marker=map.GetComponentsInChildren<TMP_Text>().Single(t=>t.name=="Package marker");Assert.That(Vector2.Distance(marker.rectTransform.anchoredPosition,map.ToMap(cargo.transform.position)+Vector2.up*7),Is.LessThan(.1f));CompletionPresentationTests.Capture(Camera.main,"live-package-fragment-map.png",1280,800);
  }
  [UnityTest]public IEnumerator PrimaryPackageLootVariesWithinConfiguredRangesAcrossRounds()
  {
   var results=new HashSet<string>();foreach(int seed in new[]{101,202,303,405}){yield return Load(seed);var cargo=Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;results.Add(cargo.ResourceCategory+":"+cargo.ResourceAmount);switch(cargo.ResourceCategory){case CargoResourceCategory.Heal:Assert.That(cargo.ResourceAmount,Is.InRange(1,4));break;case CargoResourceCategory.Ammo:Assert.That(cargo.ResourceAmount,Is.InRange(18,60));break;case CargoResourceCategory.Armor:Assert.That(cargo.ResourceAmount,Is.InRange(15,50));break;default:Assert.Fail("Package has no reward type.");break;}}
   Assert.That(results.Count,Is.GreaterThan(1));
  }
 }
}
#endif
