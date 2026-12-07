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
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
 public sealed class BunkerContactDeploymentTests
 {
  CharacterSelection selection;BunkerSession session;PlayerController player;
  [UnitySetUp]public IEnumerator Load()
  {
   BunkerRepository.FilePathOverride=Path.Combine(Application.temporaryCachePath,"Contact-"+Guid.NewGuid()+".json");
   DeploymentSeeds.ReplayNextForDebug(101);EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
   selection=Object.FindFirstObjectByType<CharacterSelection>();session=selection.GetComponent<BunkerSession>();player=Object.FindFirstObjectByType<PlayerController>();Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound();
  }
  [UnityTearDown]public IEnumerator Cleanup(){Time.timeScale=1;yield return null;}
  void Touch(int index)
  {
   var station=selection.BasePreview.Room.Find(selection.GetName(index)+" Hologram Bay");
   selection.BasePreview.View.transform.position=station.position+new Vector3(0,1.65f,1.05f);
  }
  [UnityTest]public IEnumerator HeavyContactVanishesAndEntersTheMap()=>Deploy(0);
  [UnityTest]public IEnumerator MedicContactVanishesAndEntersTheMap()=>Deploy(1);
  [UnityTest]public IEnumerator ScoutContactVanishesAndEntersTheMap()=>Deploy(2);
  [UnityTest]public IEnumerator NavyContactVanishesAndEntersTheMap()=>Deploy(3);
  IEnumerator Deploy(int index)
  {
   session.Record(index).health=60;session.Repository.Save();Touch(index);yield return null;yield return null;
   Assert.That(selection.BasePreview.IsDeploying,Is.True);Assert.That(selection.HasStarted,Is.False);
   float end=Time.realtimeSinceStartup+4;while(!selection.HasStarted && Time.realtimeSinceStartup<end)yield return null;
   Assert.That(selection.HasStarted,Is.True,"Hologram contact must deploy without a second exit or button.");Assert.That(selection.SelectedIndex,Is.EqualTo(index));Assert.That(Time.timeScale,Is.EqualTo(1));Assert.That(player.enabled,Is.True);
   Assert.That(session.RoundActive,Is.True);Assert.That(player.GetComponent<Health>().Current,Is.EqualTo(60));Assert.That(player.GetComponent<CharacterAbility>().Kind,Is.EqualTo((SurvivorKind)index));Assert.That(selection.GetVisual(index).gameObject.activeSelf,Is.True);
   yield return new WaitForSecondsRealtime(.4f);Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Any(c=>c.name=="Base First Person Camera"),Is.False);
  }
  [UnityTest]public IEnumerator LookingAtMedicPreparesOnlyMedicStorageWithoutDeploying()
  {
   var station=selection.BasePreview.Room.Find(selection.GetName(1)+" Hologram Bay");selection.BasePreview.View.transform.position=station.position+new Vector3(0,1.65f,2.4f);yield return null;yield return null;
   Assert.That(selection.SelectedIndex,Is.EqualTo(1));Assert.That(selection.HasStarted,Is.False);
   session.Record(1).health=50;session.SharedStorage.healing=1;session.OpenStorage();Assert.That(session.UseStored(SupplyKind.Healing),Is.True);Assert.That(session.Record(1).health,Is.EqualTo(75));Assert.That(session.Record(0).health,Is.EqualTo(selection.GetVisual(0).Definition.MaxHealth));session.CloseStorage();
  }
  [UnityTest]public IEnumerator FallenSurvivorDoesNotFadeIntoBlockedDeployment()
  {
   session.Record(0).health=0;session.Repository.Save();Touch(0);yield return new WaitForSecondsRealtime(1.3f);
   Assert.That(selection.HasStarted,Is.False);Assert.That(selection.BasePreview.IsDeploying,Is.False);Assert.That(Time.timeScale,Is.Zero);
   Assert.That(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("SURVIVOR DOWN")),Is.True);
  }
  [UnityTest]public IEnumerator AllSupplyFrontsAndCountsFaceTheCameraFromBothSides()
  {
   var view=selection.BasePreview.View;var room=selection.BasePreview.Room;
   foreach(var local in new[]{new Vector3(0,1.65f,4.6f),new Vector3(0,1.65f,-2.5f)})
   {
    view.transform.position=room.TransformPoint(local);yield return null;yield return null;
    foreach(string name in new[]{"Ammo","Armor","Healing"})
    {
     var shelf=room.Find(name+" Storage");var label=shelf.GetComponentInChildren<TMP_Text>();Vector3 toward=Vector3.ProjectOnPlane(view.transform.position-shelf.position,Vector3.up).normalized;
     Assert.That(Vector3.Dot(-shelf.forward,toward),Is.GreaterThan(.99f),name+" drawer front");
     Assert.That(Vector3.Dot(-label.transform.forward,(view.transform.position-label.transform.position).normalized),Is.GreaterThan(.99f),name+" readable text face");
    }
   }
   var ammo=room.Find("Ammo Storage");view.transform.position=ammo.position+new Vector3(0,1.65f,2.5f);view.transform.LookAt(ammo.position+Vector3.up);yield return null;yield return null;
   CompletionPresentationTests.Capture(view,"supplies-facing-camera.png",1280,800);
  }
 }
}
#endif
