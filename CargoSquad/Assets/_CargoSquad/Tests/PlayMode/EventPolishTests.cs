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
using UnityEditor;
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
 public sealed class EventPolishTests
 {
  CharacterSelection selection;BunkerSession session;PlayerController player;SecretCargoPuzzle puzzle;EnemySpawnDirector director;Gamepad pad;Keyboard keyboard;float oldVolume;float carrierChance=1;
  void Configure(Scene scene,LoadSceneMode mode)
  {
   var lockPuzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>();if(lockPuzzle){var data=new SerializedObject(lockPuzzle);data.FindProperty("enemyFragmentChance").floatValue=carrierChance;data.ApplyModifiedPropertiesWithoutUndo();}
   var spawn=Object.FindFirstObjectByType<EnemySpawnDirector>();if(spawn){var data=new SerializedObject(spawn);data.FindProperty("firstSpawnDelay").floatValue=10000;data.FindProperty("spawnInterval").floatValue=10000;data.ApplyModifiedPropertiesWithoutUndo();}
  }
  [UnitySetUp]public IEnumerator Load()
  {
   carrierChance=1;oldVolume=AudioListener.volume;GameAudioPreferences.PreferenceKeyOverride="CargoSquad-test-volume-"+Guid.NewGuid();BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Event-"+Guid.NewGuid()+".json");
   yield return LoadSeed(202);pad=InputSystem.AddDevice<Gamepad>();keyboard=InputSystem.AddDevice<Keyboard>();
  }
  IEnumerator LoadSeed(int seed)
  {
   SceneManager.sceneLoaded+=Configure;DeploymentSeeds.ReplayNextForDebug(seed);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;SceneManager.sceneLoaded-=Configure;
   selection=Object.FindFirstObjectByType<CharacterSelection>();session=selection.GetComponent<BunkerSession>();player=Object.FindFirstObjectByType<PlayerController>();puzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>();director=Object.FindFirstObjectByType<EnemySpawnDirector>();
  }
  [UnityTearDown]public IEnumerator Cleanup()
  {
   SceneManager.sceneLoaded-=Configure;if(pad!=null && pad.added)InputSystem.RemoveDevice(pad);if(keyboard!=null && keyboard.added)InputSystem.RemoveDevice(keyboard);PlayerPrefs.DeleteKey(GameAudioPreferences.PreferenceKeyOverride);GameAudioPreferences.PreferenceKeyOverride=null;AudioListener.volume=oldVolume;Time.timeScale=1;yield return null;
  }
  IEnumerator Deploy(int index=0){selection.SelectCharacter(index);selection.StartSelectedCharacter();yield return null;yield return null;yield return new WaitForSeconds(.2f);}
  IEnumerator Press(GamepadButton button){InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));yield return null;yield return null;InputSystem.QueueStateEvent(pad,new GamepadState());yield return null;}
  [UnityTest]public IEnumerator FieldSuppliesUseAndBankOnceIntoSharedDrawers()
  {
   for(int i=0;i<4;i++)Assert.That(session.Record(i).armor,Is.Zero);yield return Deploy(1);var spawner=Object.FindFirstObjectByType<FieldSupplySpawner>();var inventory=player.GetComponent<SurvivorInventory>();
   foreach(SupplyKind kind in Enum.GetValues(typeof(SupplyKind)))
   {
    FieldSupplyPickup pickup=null;float end=Time.time+3;while(!pickup && Time.time<end){pickup=spawner.Pickups.FirstOrDefault(p=>p && p.Kind==kind);yield return null;}
    Assert.That(pickup,Is.Not.Null);Assert.That(pickup.TryCollect(inventory),Is.True);Assert.That(pickup.TryCollect(inventory),Is.False);
   }
   Assert.That(inventory.Supplies.healing,Is.EqualTo(1));Assert.That(inventory.Supplies.armor,Is.EqualTo(25));Assert.That(inventory.Supplies.ammo,Is.Zero);Assert.That(player.GetComponent<PlayerWeapon>().Reserve,Is.EqualTo(player.GetComponent<PlayerWeapon>().Definition.reserveAmmunition+24));Assert.That(inventory.Add(SupplyKind.Ammo,24),Is.True);
   Assert.That(inventory.Use(SupplyKind.Armor),Is.True);Assert.That(player.GetComponent<SurvivorArmor>().Current,Is.EqualTo(25));player.GetComponent<Health>().ApplyDamage(50);float hp=player.GetComponent<Health>().Current;Assert.That(inventory.Use(SupplyKind.Healing),Is.True);Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(hp+25));
   session.BankCarriedSupplies();session.BankCarriedSupplies();Assert.That(session.SharedStorage.ammo,Is.EqualTo(24));Assert.That(session.Record(0).storage.ammo,Is.Zero);Assert.That(inventory.Supplies.ammo,Is.Zero);
   var saved=new BunkerRepository();Assert.That(saved.SharedStorage.ammo,Is.EqualTo(24));
  }
  [UnityTest]public IEnumerator SupplyCapPlacementProximityAndRespawnAreSafe()
  {
   yield return Deploy();var spawner=Object.FindFirstObjectByType<FieldSupplySpawner>();float end=Time.time+3;while(spawner.Pickups.Count(p=>p)<6 && Time.time<end)yield return null;
   Assert.That(spawner.Pickups.Count(p=>p),Is.EqualTo(6));
   foreach(var pickup in spawner.Pickups)
   {
    Assert.That(NavMesh.SamplePosition(pickup.transform.position,out var nav,.5f,NavMesh.AllAreas),Is.True);var path=new NavMeshPath();NavMesh.SamplePosition(player.transform.position,out var start,3,NavMesh.AllAreas);Assert.That(NavMesh.CalculatePath(start.position,nav.position,NavMesh.AllAreas,path),Is.True);Assert.That(path.status,Is.EqualTo(NavMeshPathStatus.PathComplete));
   }
   var settings=new SerializedObject(spawner);settings.FindProperty("respawnSeconds").floatValue=.3f;settings.ApplyModifiedPropertiesWithoutUndo();var target=spawner.Pickups.First(p=>p.Kind==SupplyKind.Healing);var body=player.GetComponent<Rigidbody>();body.position=target.transform.position+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;yield return null;Assert.That(player.GetComponent<SurvivorInventory>().Supplies.healing,Is.EqualTo(1));
   yield return new WaitForSeconds(.6f);Assert.That(spawner.Pickups.Count(p=>p),Is.LessThanOrEqualTo(6));Assert.That(spawner.Pickups.Count(p=>p && p.Kind==SupplyKind.Healing),Is.EqualTo(2));
  }
  [UnityTest]public IEnumerator SettingsVolumeControlsAndRealControllerSpritesWork()
  {
   var pause=selection.GetComponent<GameplayPauseMenu>();yield return Press(GamepadButton.Start);Assert.That(pause.Visible,Is.True);Assert.That(Time.timeScale,Is.Zero);pause.ShowSettings();Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(pause.VolumeSlider.gameObject));pause.VolumeSlider.value=.37f;Assert.That(AudioListener.volume,Is.EqualTo(.37f).Within(.001f));
   GameAudioPreferences.ApplySaved();Assert.That(AudioListener.volume,Is.EqualTo(.37f).Within(.001f));yield return Press(GamepadButton.DpadRight);Assert.That(AudioListener.volume,Is.GreaterThan(.37f));
   pause.ShowControls();yield return null;CompletionPresentationTests.Capture(selection.BasePreview.View,"controls-reference.png",1280,800);
   var spriteTexts=pause.GetComponentsInChildren<TMP_Text>().Where(t=>t.text.Contains("<sprite")).ToArray();Assert.That(spriteTexts.Length,Is.GreaterThan(0));foreach(var text in spriteTexts){text.ForceMeshUpdate(true,true);Assert.That(text.textInfo.characterInfo.Take(text.textInfo.characterCount).Count(c=>c.elementType==TMP_TextElementType.Sprite),Is.GreaterThan(0),"Controller artwork must be present in the generated text mesh: "+text.name);}
   Assert.That(ControllerButtonSprites.Asset.spriteCharacterTable.Count,Is.EqualTo(12));yield return Press(GamepadButton.East);Assert.That(pause.Page,Is.EqualTo("Main"));yield return Press(GamepadButton.East);Assert.That(pause.Visible,Is.False);Assert.That(Time.timeScale,Is.Zero,"Bunker remains paused after closing settings.");
  }
  [UnityTest]public IEnumerator L1AbilityTriangleReloadAndPerSurvivorRangeAndCentreOffset()
  {
   yield return Deploy(1);var gun=player.GetComponent<PlayerWeapon>();gun.RestoreAmmo(1,10);yield return Press(GamepadButton.North);Assert.That(gun.Reloading,Is.True,$"canUse={gun.CanUse} mag={gun.Magazine} reserve={gun.Reserve} pad={PlayerInputContext.GamepadInUse} scale={Time.timeScale}");Assert.That(player.GetComponent<CharacterAbility>().CooldownRemaining,Is.Zero);yield return Press(GamepadButton.LeftShoulder);Assert.That(player.GetComponent<CharacterAbility>().CooldownRemaining,Is.GreaterThan(0));
   var copy=Object.Instantiate(selection.ActiveVisual.Definition);var data=new SerializedObject(copy);data.FindProperty("shootingRange").floatValue=13;data.FindProperty("shotHeightOffset").floatValue=.2f;data.ApplyModifiedPropertiesWithoutUndo();player.GetComponent<PlayerStamina>().SetDefinition(copy);
   Assert.That(gun.EffectiveRange,Is.EqualTo(4f),"Approved pixel Medic retains its 4m electrical reach.");Assert.That(gun.ShotOrigin,Is.EqualTo(selection.ActiveVisual.GetComponent<CargoSquad.Visuals.ScoutReconVisual>().MuzzlePoint.position),"The production shot originates at the actual model's muzzle.");player.GetComponent<PlayerStamina>().SetDefinition(selection.ActiveVisual.Definition);Object.Destroy(copy);
   yield return null;CompletionPresentationTests.Capture(Camera.main,"controller-hud-icons.png",1280,800);
  }
  [UnityTest]public IEnumerator MarkedEnemyDropsLastFragmentAndOnlyTheCorrectCodeUnlocks()
  {
   yield return Deploy();Assert.That(puzzle.EnemyFragmentRound,Is.True);Assert.That(puzzle.Fragments[3],Is.Null);
   foreach(var entry in director.Entries)entry.weight=entry.role==SpawnRole.Flanker?1:0;
   bool spawned=false;for(int i=0;i<30 && !spawned;i++){spawned=director.TrySpawnOne();yield return null;}Assert.That(spawned,Is.True);Assert.That(puzzle.Carrier,Is.Not.Null);Assert.That(puzzle.Carrier.GetComponent<CodeCarrierMarker>(),Is.Not.Null);
   puzzle.Carrier.ApplyDamage(100000);yield return null;Assert.That(puzzle.Fragments[3],Is.Not.Null);
   var body=player.GetComponent<Rigidbody>();for(int i=0;i<4;i++){var note=puzzle.Fragments[i];Assert.That(note,Is.Not.Null);body.position=note.transform.position+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;yield return null;}
   Assert.That(puzzle.Progress,Is.EqualTo(4));Assert.That(puzzle.KnownCode,Does.Not.Contain("?"));body.position=puzzle.InteractionPoint+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;Assert.That(puzzle.Open(),Is.True);
   puzzle.EnterDigit((puzzle.Code[0]-'0'+1)%10);for(int i=1;i<4;i++)puzzle.EnterDigit(puzzle.Code[i]-'0');Assert.That(puzzle.SubmitCode(),Is.False);Assert.That(puzzle.Unlocked,Is.False);
   foreach(char digit in puzzle.Code)puzzle.EnterDigit(digit-'0');Assert.That(puzzle.SubmitCode(),Is.True);Assert.That(puzzle.UnlockCount,Is.EqualTo(1));Assert.That(puzzle.SubmitCode(),Is.False);Assert.That(puzzle.Reward.gameObject.activeSelf,Is.True);
   CompletionPresentationTests.Capture(Camera.main,"reserve-code-keypad.png",1280,800);puzzle.Close();
  }
  [UnityTest]public IEnumerator CodesChangeAcrossRoundSeedsAndMissingFragmentsCannotBeGuessed()
  {
   yield return Deploy();string first=puzzle.Code;var body=player.GetComponent<Rigidbody>();body.position=puzzle.InteractionPoint+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;Assert.That(puzzle.Open(),Is.True);foreach(char digit in puzzle.Code)puzzle.EnterDigit(digit-'0');Assert.That(puzzle.SubmitCode(),Is.False);puzzle.Close();
   yield return LoadSeed(303);Assert.That(puzzle.Code,Is.Not.EqualTo(first));Assert.That(puzzle.Progress,Is.Zero);Assert.That(puzzle.Unlocked,Is.False);
  }
  [UnityTest]public IEnumerator AllMapFragmentsAndTypedKeyboardCodeWork()
  {
   carrierChance=0;yield return LoadSeed(405);yield return Deploy();Assert.That(puzzle.EnemyFragmentRound,Is.False);float end=Time.time+3;while(puzzle.Fragments.Count(n=>n)<4 && Time.time<end)yield return null;
   Assert.That(puzzle.Fragments.Count(n=>n),Is.EqualTo(4));var body=player.GetComponent<Rigidbody>();for(int i=0;i<4;i++){body.position=puzzle.Fragments[i].transform.position+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;}
   Assert.That(puzzle.Progress,Is.EqualTo(4));body.position=puzzle.InteractionPoint+Vector3.up;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();yield return new WaitForFixedUpdate();yield return null;Assert.That(puzzle.Open(),Is.True);
   foreach(char digit in puzzle.Code){InputSystem.QueueStateEvent(keyboard,new KeyboardState((Key)Enum.Parse(typeof(Key),"Digit"+digit)));yield return null;yield return null;InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;}
   Assert.That(puzzle.Entry,Is.EqualTo(puzzle.Code));InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Enter));yield return null;yield return null;Assert.That(puzzle.Unlocked,Is.True);Assert.That(puzzle.UnlockCount,Is.EqualTo(1));InputSystem.QueueStateEvent(keyboard,new KeyboardState());puzzle.Close();
  }
  [UnityTest]public IEnumerator NoSpawnableEnemyCannotPermanentlyBlockTheFourthFragment()
  {
   director.EndRound();var settings=new SerializedObject(puzzle);settings.FindProperty("carrierFallbackSeconds").floatValue=.15f;settings.ApplyModifiedPropertiesWithoutUndo();yield return Deploy();yield return new WaitForSeconds(.3f);
   Assert.That(puzzle.EnemyFragmentRound,Is.True);Assert.That(puzzle.Carrier,Is.Null);Assert.That(puzzle.Fragments[3],Is.Not.Null);Assert.That(Vector3.Distance(puzzle.Fragments[3].transform.position,puzzle.transform.position),Is.LessThan(4));yield return null;Assert.That(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("FRAGMENT 4 ON GROUND")),Is.True);
  }
  [UnityTest]public IEnumerator CompactHudLeavesThePlayerAndScreenCentreClear()
  {
   yield return Deploy(3);InputSystem.QueueStateEvent(pad,new GamepadState{rightStick=Vector2.right});yield return null;yield return null;
   CompletionPresentationTests.Capture(Camera.main,"compact-gameplay-hud.png",1280,800);CompletionPresentationTests.Capture(Camera.main,"compact-gameplay-hud-800.png",800,600);
   var hud=Object.FindFirstObjectByType<SurvivorHud>();var rect=hud.GetComponent<RectTransform>();Assert.That(rect.rect.width*rect.lossyScale.x,Is.LessThan(470));
   var toast=Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Single(r=>r.name=="Deployment Objectives");Assert.That(toast.pivot.y,Is.EqualTo(1));Assert.That(toast.anchorMin.y,Is.EqualTo(1));Assert.That(toast.sizeDelta.y,Is.LessThanOrEqualTo(65));
   Assert.That(toast.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);Assert.That(toast.GetComponentsInChildren<UnityEngine.UI.Graphic>().Any(g=>g.raycastTarget),Is.False);
  }
  [UnityTest]public IEnumerator CreatorNamesAndCargoLogoAreInTheBunker()
  {
   var texts=Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None);Assert.That(texts.Any(t=>t.text.Contains("Created and designed by:") && t.text.Contains("Abdulaziz Alwarthan") && t.text.Contains("Omar Alshehri - Ali Aloryd")),Is.True);Assert.That(selection.BasePreview.Room.Find("CargoSquad Logo"),Is.Not.Null);selection.BasePreview.SetInputEnabled(false);var panel=selection.BasePreview.Room.Find("Creator Credits");selection.BasePreview.View.transform.position=panel.position+panel.forward*4;selection.BasePreview.View.transform.LookAt(panel.position);CompletionPresentationTests.Capture(selection.BasePreview.View,"bunker-credits-logo.png",1280,800);yield return null;
  }
 }
}
#endif
