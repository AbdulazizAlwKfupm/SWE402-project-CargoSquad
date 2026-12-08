#if UNITY_EDITOR
using System;
using System.Collections;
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
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
    /// <summary>Full "Start a New Game?" reset on the production bunker, using an isolated temporary save and preference key.</summary>
    public sealed class FullGameResetTests
    {
        const string ScenePath="Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        const string Message="This will permanently reset the progress of all four survivors, your bunker, resources, and completed missions. Everything will return to its original starting state.";
        CharacterSelection selection;BunkerSession session;PlayerController player;string save,prefKey;
        [UnitySetUp]public IEnumerator Setup()
        {
            save=Path.Combine(Application.temporaryCachePath,"FullReset-test-"+Guid.NewGuid()+".json");BunkerRepository.FilePathOverride=save;
            prefKey="CargoSquad.Test.Volume."+Guid.NewGuid().ToString("N");GameAudioPreferences.PreferenceKeyOverride=prefKey;GameAudioPreferences.SetVolume(.37f);
            yield return Load();
        }
        IEnumerator Load()
        {
            DeploymentSeeds.ReplayNextForDebug(101);EditorSceneManager.LoadSceneInPlayMode(ScenePath,new LoadSceneParameters());yield return null;yield return null;
            selection=Object.FindFirstObjectByType<CharacterSelection>();session=selection.GetComponent<BunkerSession>();player=Object.FindFirstObjectByType<PlayerController>();
            Object.FindFirstObjectByType<FieldSupplySpawner>().enabled=false;
            foreach(var panel in Object.FindObjectsByType<MissionResultPanel>(FindObjectsSortMode.None))panel.enabled=false;
            Assert.That(selection.SurvivorCount,Is.EqualTo(4));
        }
        [UnityTearDown]public IEnumerator Cleanup()
        {
            PlayerPrefs.DeleteKey(prefKey);GameAudioPreferences.PreferenceKeyOverride=null;BunkerRepository.FilePathOverride=null;
            foreach(var f in new[]{save,save+".backup",save+".pending"})if(File.Exists(f))File.Delete(f);
            Time.timeScale=1;yield return null;
        }
        void Progress()
        {
            for(int i=0;i<4;i++){var r=session.Record(i);r.health=i==0?0:30+i;r.armor=10*i;r.magazine=1;r.reserve=2;r.carried.healing=1;r.storage.ammo=5;}
            session.SharedStorage.ammo=48;session.SharedStorage.armor=25;session.SharedStorage.healing=4;
            session.Repository.Data.rewards.Add("round:mission-cargo");session.Repository.Save();
        }
        void AssertFresh(string phase)
        {
            var weapon=player.GetComponent<PlayerWeapon>();
            for(int i=0;i<4;i++)
            {
                var r=session.Record(i);var gun=weapon.GetDefinition((SurvivorKind)i);string who=phase+" "+(SurvivorKind)i;
                Assert.That(r.health,Is.EqualTo(selection.GetVisual(i).Definition.MaxHealth),who+" health");Assert.That(r.armor,Is.Zero,who+" armor");
                Assert.That(r.magazine,Is.EqualTo(gun.magazineCapacity),who+" magazine");Assert.That(r.reserve,Is.EqualTo(gun.reserveAmmunition),who+" reserve");
                foreach(SupplyKind k in Enum.GetValues(typeof(SupplyKind))){Assert.That(r.carried.Get(k),Is.Zero,who+" pack");Assert.That(r.storage.Get(k),Is.Zero,who+" storage");}
                Assert.That(session.CanDeploy(i),Is.True,who+" deployable");
            }
            foreach(SupplyKind k in Enum.GetValues(typeof(SupplyKind)))Assert.That(session.SharedStorage.Get(k),Is.Zero,phase+" shared "+k);
            Assert.That(session.Repository.Data.rewards,Is.Empty,phase+" rewards");Assert.That(session.Repository.Data.survivors.Count,Is.EqualTo(4),phase+" roster");
        }
        GameObject Dialog=>session.transform.Find("Start a new game")?.gameObject;
        Button DialogButton(string name)=>Dialog.GetComponentsInChildren<Button>(true).First(b=>b.name==name);
        void OpenFromStorage()
        {
            session.OpenStorage();var button=session.GetComponentsInChildren<Button>(true).First(b=>b.name=="Reset All Progress");
            Assert.That(button.gameObject.activeInHierarchy,Is.True);button.onClick.Invoke();
            Assert.That(session.ResetChoiceOpen,Is.True);
        }
        [UnityTest]public IEnumerator CancelKeepsProgressConfirmResetsEverythingAndPersists()
        {
            Progress();string before=File.ReadAllText(save);

            // A. Cancel changes nothing.
            OpenFromStorage();
            var texts=Dialog.GetComponentsInChildren<TMP_Text>(true);
            Assert.That(texts.First(t=>t.name=="Reset title").text,Is.EqualTo("Start a New Game?"));Assert.That(texts.First(t=>t.name=="Reset details").text,Is.EqualTo(Message));
            Assert.That(DialogButton("Cancel").GetComponentInChildren<TMP_Text>().text,Is.EqualTo("Cancel"));Assert.That(DialogButton("Reset Everything").GetComponentInChildren<TMP_Text>().text,Is.EqualTo("Reset Everything"));
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(DialogButton("Cancel").gameObject),"Cancel holds default focus");
            DialogButton("Cancel").onClick.Invoke();yield return null;
            Assert.That(session.ResetChoiceOpen,Is.False);Assert.That(session.MenuOpen,Is.False);Assert.That(session.FullResetCount,Is.Zero);
            Assert.That(File.ReadAllText(save),Is.EqualTo(before));Assert.That(session.Record(0).health,Is.Zero);Assert.That(session.SharedStorage.ammo,Is.EqualTo(48));

            // B. Confirm resets everything; repeated clicks run it once.
            OpenFromStorage();var confirm=DialogButton("Reset Everything");confirm.onClick.Invoke();confirm.onClick.Invoke();yield return null;
            Assert.That(session.FullResetCount,Is.EqualTo(1));Assert.That(session.ResetChoiceOpen,Is.False);Assert.That(session.MenuOpen,Is.False);
            AssertFresh("after reset");
            foreach(var file in new[]{save,save+".backup"}){var json=File.ReadAllText(file);Assert.That(json,Does.Not.Contain("mission-cargo"),file);Assert.That(json,Does.Not.Contain("\"ammo\": 48"),file);}
            Assert.That(File.Exists(save+".pending"),Is.False);
            Assert.That(PlayerPrefs.GetFloat(prefKey,-1),Is.EqualTo(.37f).Within(.001f),"volume preference preserved");Assert.That(GameAudioPreferences.Volume,Is.EqualTo(.37f).Within(.001f));

            // C. Persists across a reload (restart path re-reads the save from disk).
            yield return Load();AssertFresh("after reload");

            // D. Compatibility: individual survivor reset, deployment, a live mission and the in-round guard.
            var navy=session.Record(3);navy.health=0;session.Repository.Save();
            Assert.That(session.ResetDefeatedSurvivor(3),Is.True);Assert.That(session.Record(3).health,Is.EqualTo(selection.GetVisual(3).Definition.MaxHealth));
            selection.SelectCharacter(0);selection.StartSelectedCharacter();yield return null;yield return null;yield return new WaitForSeconds(.1f);
            Assert.That(selection.HasStarted,Is.True);Assert.That(session.RoundActive,Is.True);
            Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(selection.GetVisual(0).Definition.MaxHealth));
            Assert.That(player.GetComponent<PlayerWeapon>().Magazine,Is.EqualTo(player.GetComponent<PlayerWeapon>().GetDefinition(SurvivorKind.Heavy).magazineCapacity));
            var mission=Object.FindFirstObjectByType<CargoExtraction>();Assert.That(mission,Is.Not.Null);Assert.That(Object.FindFirstObjectByType<SeededMapGenerator>().MissionCargo,Is.Not.Null);
            Assert.That(session.ResetAllProgress(),Is.False,"no reset during a live round");
            yield return new WaitForSeconds(.5f); // Any error or exception logged during the run fails the test (Unity default).
        }
        // Walk the bunker view into a survivor hologram (the real contact path), or step back out of it.
        void Touch(int index,bool inside=true){var bay=selection.BasePreview.Room.Find(selection.GetName(index)+" Hologram Bay");selection.BasePreview.View.transform.position=bay.position+new Vector3(0,1.65f,inside?1.05f:3.4f);}
        float Max(int i)=>selection.GetVisual(i).Definition.MaxHealth;
        [UnityTest]public IEnumerator DeadSurvivorRestartResetsTheWholeGameAliveSurvivorsKeepProgress()
        {
            // Heavy dead, Scout 50%, Medic 80%, Navy 100%; shared drawers and rewards non-empty.
            session.Record(0).health=0;session.Record(2).health=Max(2)*.5f;session.Record(1).health=Max(1)*.8f;session.Record(3).health=Max(3);
            session.Record(1).carried.healing=1;session.SharedStorage.ammo=48;session.SharedStorage.armor=25;session.SharedStorage.healing=4;
            session.Repository.Data.rewards.Add("round:mission-cargo");session.Repository.Save();
            void AssertProgress(string phase)
            {
                Assert.That(session.Record(0).health,Is.Zero,phase+" Heavy dead");Assert.That(session.Record(2).health,Is.EqualTo(Max(2)*.5f),phase+" Scout");
                Assert.That(session.Record(1).health,Is.EqualTo(Max(1)*.8f),phase+" Medic");Assert.That(session.Record(3).health,Is.EqualTo(Max(3)),phase+" Navy");
                Assert.That(session.SharedStorage.ammo,Is.EqualTo(48),phase+" drawers");Assert.That(session.Repository.Data.rewards,Has.Count.EqualTo(1),phase+" rewards");Assert.That(session.Record(1).carried.healing,Is.EqualTo(1),phase+" pack");
            }

            // 1-2. Deploying alive Scout touches nobody else, and Scout keeps 50% back in the bunker.
            Touch(2);float end=Time.realtimeSinceStartup+4;while(!selection.HasStarted && Time.realtimeSinceStartup<end)yield return null;
            Assert.That(selection.HasStarted,Is.True);Assert.That(selection.SelectedIndex,Is.EqualTo(2));Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(Max(2)*.5f));
            AssertProgress("Scout deployed");session.SaveCurrent();yield return Load();AssertProgress("back in bunker");

            // 3. Walking into dead Heavy opens the whole-game restart, Cancel focused.
            string before=File.ReadAllText(save);Touch(0);yield return null;yield return null;
            Assert.That(session.RestartChoiceOpen,Is.True);Assert.That(selection.HasStarted,Is.False);
            var dialog=session.transform.Find("Restart defeated survivor").gameObject;var texts=dialog.GetComponentsInChildren<TMP_Text>(true);
            Assert.That(texts.First(t=>t.name=="Reset title").text,Is.EqualTo("Start a New Game?"));
            Assert.That(texts.First(t=>t.name=="Reset details").text,Is.EqualTo("Heavy has died. Restarting will reset ALL four survivors, bunker resources, collected items, and mission progress. All survivors will return to full health. Do you want to restart the entire game?"));
            Button Btn(string name)=>dialog.GetComponentsInChildren<Button>(true).First(b=>b.name==name);
            Assert.That(Btn("Reset Entire Game").GetComponentInChildren<TMP_Text>().text,Is.EqualTo("Reset Entire Game"));
            Assert.That(EventSystem.current.currentSelectedGameObject,Is.SameAs(Btn("Cancel").gameObject));

            // 4. Cancel changes nothing, on disk or in memory.
            Btn("Cancel").onClick.Invoke();yield return null;
            Assert.That(session.RestartChoiceOpen,Is.False);Assert.That(selection.HasStarted,Is.False);Assert.That(File.ReadAllText(save),Is.EqualTo(before));AssertProgress("after cancel");

            // 5-8. Step out, walk back in, confirm (twice): one full reset, no automatic deployment.
            Touch(0,false);yield return null;yield return null;Touch(0);yield return null;yield return null;Assert.That(session.RestartChoiceOpen,Is.True);
            Btn("Reset Entire Game").onClick.Invoke();Btn("Reset Entire Game").onClick.Invoke();
            for(int i=0;i<30;i++)yield return null;
            Assert.That(session.FullResetCount,Is.EqualTo(1));Assert.That(session.RestartChoiceOpen,Is.False);Assert.That(selection.HasStarted,Is.False,"no auto-deploy");
            AssertFresh("dead-survivor restart");for(int i=0;i<4;i++)Assert.That(Max(i),Is.GreaterThan(0));
            Assert.That(session.Status,Does.Contain($"HP {Max(0):0}"),"bunker HUD refreshed");
            // 12. Neither the live file nor its rollback copy can bring old progress back.
            foreach(var file in new[]{save,save+".backup"})Assert.That(File.ReadAllText(file),Does.Not.Contain("mission-cargo"),file);
            Assert.That(PlayerPrefs.GetFloat(prefKey,-1),Is.EqualTo(.37f).Within(.001f),"volume preserved");

            // 9-10. Persists after reload; the storage-menu Reset All Progress still works.
            yield return Load();AssertFresh("after reload");
            OpenFromStorage();DialogButton("Reset Everything").onClick.Invoke();yield return null;Assert.That(session.FullResetCount,Is.EqualTo(1));AssertFresh("storage-menu reset");

            // Heavy is selectable and deploys normally at full health.
            Touch(0);end=Time.realtimeSinceStartup+4;while(!selection.HasStarted && Time.realtimeSinceStartup<end)yield return null;
            Assert.That(selection.HasStarted,Is.True);Assert.That(selection.SelectedIndex,Is.Zero);Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(Max(0)));
            Assert.That(GameAudioPreferences.Volume,Is.EqualTo(.37f).Within(.001f));
        }
    }
}
#endif
