#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Player;
using CargoSquad.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
namespace CargoSquad.Tests
{
    public sealed class EncounterSpawningTests
    {
        EnemySpawnDirector director;
        CharacterSelection selection;
        PlayerController player;
        [UnitySetUp] public IEnumerator Load()
        {
            CargoSquad.Bunker.BunkerRepository.FilePathOverride=System.IO.Path.Combine(Application.temporaryCachePath,"Spawn-test-"+System.Guid.NewGuid()+".json");
            DeploymentSeeds.ReplayNextForDebug(101);
            EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());
            yield return null; yield return null;
            foreach(var result in Object.FindObjectsByType<MissionResultPanel>(FindObjectsSortMode.None)) result.enabled=false;
            director=Object.FindFirstObjectByType<EnemySpawnDirector>(); selection=Object.FindFirstObjectByType<CharacterSelection>();
            player=Object.FindFirstObjectByType<PlayerController>();
            Assert.That(director,Is.Not.Null); Assert.That(director.AliveCount,Is.Zero);
            Assert.That(director.TrySpawnOne(),Is.False,"No encounters in selection/bunker.");
            selection.StartSelectedCharacter(); yield return null; yield return null;
            var data=new SerializedObject(director); data.FindProperty("spawnInterval").floatValue=1000; data.FindProperty("firstSpawnDelay").floatValue=1000; data.ApplyModifiedPropertiesWithoutUndo();
        }
        [UnityTearDown] public IEnumerator Cleanup() {Time.timeScale=1;yield return null;}
        [UnityTest] public IEnumerator AllEnemyRolesHaveClearNavigableSpawnsAndEngage()
        {
            foreach(var entry in director.Entries)
            {
                foreach(var other in director.Entries) other.weight=other==entry?1:0;
                bool spawned=false;
                for(int i=0;i<15 && !spawned;i++) {spawned=director.TrySpawnOne();yield return null;}
                Assert.That(spawned,Is.True,"Could not place "+entry.name);
                var enemy=director.ActiveEnemies.Last(); var agent=enemy.GetComponent<NavMeshAgent>();
                yield return null;
                Assert.That(agent.isOnNavMesh,Is.True,entry.name);
                Assert.That(Vector3.Distance(enemy.transform.position,player.transform.position),Is.GreaterThan(12));
                var path=new NavMeshPath(); Assert.That(agent.CalculatePath(player.transform.position,path),Is.True);
                Assert.That(path.status,Is.EqualTo(NavMeshPathStatus.PathComplete));
                Vector3 initial=enemy.transform.position;
                yield return new WaitForSeconds(2f);
                Assert.That(Vector3.Distance(initial,enemy.transform.position),Is.GreaterThan(.05f),entry.name+" must pursue with its existing AI.");
            }
        }
        [UnityTest]public IEnumerator OtherGeneratedLayoutsAcceptEveryEnemyRole()
        {
            foreach(int seed in new[]{202,303})
            {
                director.EndRound();DeploymentSeeds.ReplayNextForDebug(seed);
                EditorSceneManager.LoadSceneInPlayMode("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity",new LoadSceneParameters());yield return null;yield return null;
                director=Object.FindFirstObjectByType<EnemySpawnDirector>();selection=Object.FindFirstObjectByType<CharacterSelection>();player=Object.FindFirstObjectByType<PlayerController>();selection.StartSelectedCharacter();yield return null;yield return null;
                var data=new SerializedObject(director);data.FindProperty("spawnInterval").floatValue=1000;data.FindProperty("firstSpawnDelay").floatValue=1000;data.ApplyModifiedPropertiesWithoutUndo();
                yield return AllEnemyRolesHaveClearNavigableSpawnsAndEngage();
            }
        }
        [UnityTest] public IEnumerator LimitsDeathReplacementAndRoundCleanup()
        {
            foreach(var entry in director.Entries) {entry.weight=entry.role==SpawnRole.Flanker?1:0;entry.maximumAlive=1;}
            bool spawned=false;for(int i=0;i<20 && !spawned;i++){spawned=director.TrySpawnOne();yield return null;}
            Assert.That(spawned,Is.True);Assert.That(director.AliveCount,Is.EqualTo(1));Assert.That(director.TrySpawnOne(),Is.False);
            director.ActiveEnemies[0].GetComponent<Health>().ApplyDamage(100000);yield return null;
            Assert.That(director.AliveCount,Is.Zero);
            spawned=false;for(int i=0;i<20 && !spawned;i++){spawned=director.TrySpawnOne();yield return null;}
            Assert.That(spawned,Is.True);
            player.GetComponent<Health>().ApplyDamage(100000);yield return null;yield return null;
            Assert.That(director.RoundEnded,Is.True);Assert.That(director.AliveCount,Is.Zero);Assert.That(director.TrySpawnOne(),Is.False);
        }
        [UnityTest] public IEnumerator SafeDistanceAndOccupiedMapRejectInvalidPlacement()
        {
            var data=new SerializedObject(director);data.FindProperty("minimumPlayerDistance").floatValue=500;data.FindProperty("maximumPlayerDistance").floatValue=501;data.ApplyModifiedPropertiesWithoutUndo();
            foreach(var entry in director.Entries) Assert.That(director.TryFindPosition(entry,out _),Is.False);
            Assert.That(director.AliveCount,Is.Zero);yield return null;
        }
    }
}
#endif
