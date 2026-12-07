#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Combat;
using CargoSquad.Cargo;
using CargoSquad.Missions;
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
    public sealed class BunkerIntegrationTests
    {
        const string ScenePath="Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        CharacterSelection selection;BunkerSession session;PlayerController player;Mouse mouse;
        [UnitySetUp]public IEnumerator Setup()
        {
            BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Bunker-test-"+Guid.NewGuid()+".json");
            yield return Load();mouse=InputSystem.AddDevice<Mouse>();InputSystem.QueueStateEvent(mouse,new MouseState{position=Vector2.zero});yield return null;
        }
        IEnumerator Load()
        {
            DeploymentSeeds.ReplayNextForDebug(101);EditorSceneManager.LoadSceneInPlayMode(ScenePath,new LoadSceneParameters());yield return null;yield return null;
            selection=Object.FindFirstObjectByType<CharacterSelection>();session=selection.GetComponent<BunkerSession>();player=Object.FindFirstObjectByType<PlayerController>();Object.FindFirstObjectByType<FieldSupplySpawner>().enabled=false;
            foreach(var panel in Object.FindObjectsByType<MissionResultPanel>(FindObjectsSortMode.None))panel.enabled=false;
            Assert.That(selection.SurvivorCount,Is.EqualTo(4));Assert.That(selection.BasePreview.HeadNames.Length,Is.EqualTo(4));
        }
        [UnityTearDown]public IEnumerator Cleanup(){if(mouse!=null && mouse.added)InputSystem.RemoveDevice(mouse);Time.timeScale=1;yield return null;}
        [UnityTest]public IEnumerator HeavyLoadsItsOwnSavedLoadout()=>CheckSurvivor(0);
        [UnityTest]public IEnumerator MedicLoadsItsOwnSavedLoadout()=>CheckSurvivor(1);
        [UnityTest]public IEnumerator ScoutLoadsItsOwnSavedLoadoutAndScanner()=>CheckSurvivor(2);
        [UnityTest]public IEnumerator NavyLoadsItsOwnSavedLoadoutAndOverdrive()=>CheckSurvivor(3);
        IEnumerator CheckSurvivor(int index)
        {
            Assert.That(session.RoundActive,Is.False);var state=session.Record(index);state.health=42;state.armor=17;state.magazine=2;state.reserve=7;state.carried.healing=1;session.Repository.Save();
            selection.SelectCharacter(index);selection.StartSelectedCharacter();yield return null;yield return null;yield return new WaitForSeconds(.08f);
            Assert.That(selection.HasStarted,Is.True);Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(42));Assert.That(player.GetComponent<SurvivorArmor>().Current,Is.EqualTo(17));
            Assert.That(player.GetComponent<PlayerWeapon>().Magazine,Is.EqualTo(2));Assert.That(player.GetComponent<PlayerWeapon>().Reserve,Is.EqualTo(7));Assert.That(player.GetComponents<Rigidbody>().Length,Is.EqualTo(1));
            Assert.That(selection.GetVisual(index).gameObject.activeSelf,Is.True);for(int i=0;i<4;i++)if(i!=index)Assert.That(selection.GetVisual(i).gameObject.activeSelf,Is.False);
            var ability=player.GetComponent<CharacterAbility>();Assert.That(ability.Kind,Is.EqualTo((SurvivorKind)index));Assert.That(ability.TryActivate(),Is.True);
            if(index==2)Assert.That(ability.ScanActive,Is.True);
            if(index==3)
            {
                Assert.That(ability.UnlimitedAmmo,Is.True);int before=player.GetComponent<PlayerWeapon>().Magazine;
                Assert.That(player.GetComponent<PlayerWeapon>().TryFire(),Is.True);Assert.That(player.GetComponent<PlayerWeapon>().Magazine,Is.EqualTo(before));
            }
            Assert.That(Object.FindFirstObjectByType<SurvivorHud>().Portrait.Texture,Is.Not.Null);
            session.SaveCurrent();yield return Load();Assert.That(session.Record(index).health,Is.EqualTo(42));Assert.That(session.Record(index).reserve,Is.EqualTo(7));
            int other=(index+1)%4;Assert.That(session.Record(other).health,Is.EqualTo(selection.GetVisual(other).Definition.MaxHealth));
        }
        [UnityTest]public IEnumerator CollectExtractReturnWithdrawAndHealWithoutDuplicateRewards()
        {
            selection.StartSelectedCharacter();yield return null;yield return null;
            var director=Object.FindFirstObjectByType<EnemySpawnDirector>();director.EndRound();
            var cargo=Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo;cargo.ConfigureResource(CargoResourceCategory.Heal,2);
            cargo.transform.position=player.transform.position+Vector3.forward*1.1f-Vector3.up*.75f;Physics.SyncTransforms();
            var keyboard=InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.E));yield return null;yield return null;
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;
            var carrier=player.GetComponent<CargoInteractor>();Assert.That(carrier.CarriedCargo,Is.SameAs(cargo));
            player.GetComponent<Health>().ApplyDamage(50);player.GetComponent<PlayerWeapon>().RestoreAmmo(2,0);
            var mission=Object.FindFirstObjectByType<CargoExtraction>();var center=mission.GetComponent<BoxCollider>().bounds.center;
            var body=player.GetComponent<Rigidbody>();body.position=new Vector3(center.x,1,center.z);body.linearVelocity=Vector3.zero;Physics.SyncTransforms();
            yield return new WaitForSeconds(.25f);
            Assert.That(mission.Result.Outcome,Is.EqualTo(MissionOutcome.CargoRecovered));Assert.That(cargo.IsDelivered,Is.True);
            Assert.That(session.SharedStorage.healing,Is.EqualTo(2));yield return null;yield return null;Assert.That(session.SharedStorage.healing,Is.EqualTo(2));
            InputSystem.RemoveDevice(keyboard);yield return Load();
            Assert.That(session.Record(0).health,Is.EqualTo(80));Assert.That(session.Record(0).magazine,Is.EqualTo(2));Assert.That(session.Record(0).reserve,Is.Zero);
            Assert.That(session.UseStored(SupplyKind.Healing),Is.True);Assert.That(session.Record(0).health,Is.EqualTo(105));
            Assert.That(session.Withdraw(SupplyKind.Healing),Is.True);Assert.That(session.Record(0).carried.healing,Is.EqualTo(1));Assert.That(session.SharedStorage.healing,Is.Zero);
            Assert.That(session.Withdraw(SupplyKind.Healing),Is.False);Assert.That(session.Record(1).storage.healing,Is.Zero);
            yield return Load();Assert.That(session.Record(0).health,Is.EqualTo(105));Assert.That(session.Record(0).carried.healing,Is.EqualTo(1));
        }
        [UnityTest]public IEnumerator ArmorAndPackedHealingPersistAndAreConsumedOnce()
        {
            var record=session.Record(0);record.health=65;record.armor=25;record.carried.healing=1;session.Repository.Save();selection.StartSelectedCharacter();yield return null;yield return null;
            player.GetComponent<Health>().ApplyDamage(15);Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(65));Assert.That(player.GetComponent<SurvivorArmor>().Current,Is.EqualTo(10));
            Assert.That(player.GetComponent<SurvivorInventory>().Use(SupplyKind.Healing),Is.True);Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(90));Assert.That(player.GetComponent<SurvivorInventory>().Use(SupplyKind.Healing),Is.False);
            session.SaveCurrent();yield return Load();Assert.That(session.Record(0).health,Is.EqualTo(90));Assert.That(session.Record(0).armor,Is.EqualTo(10));Assert.That(session.Record(0).carried.healing,Is.Zero);
        }
    }
}
#endif
