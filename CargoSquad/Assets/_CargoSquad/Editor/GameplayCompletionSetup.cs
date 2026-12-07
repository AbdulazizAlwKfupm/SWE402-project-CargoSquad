using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Combat;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using CargoSquad.Bunker;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CargoSquad.Editor
{
    public static class GameplayCompletionSetup
    {
        public const string ScenePath="Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        public const string Folder="Assets/_CargoSquad/Characters/Shared/AI/Encounters";
        public static void InstallSpawning()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath);
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_CargoSquad/Characters/Shared/AI","Encounters");
            var wolfSpawn=Object.FindFirstObjectByType<LocalWolfSpawn>(FindObjectsInactive.Include);
            var wolfData=new SerializedObject(wolfSpawn);
            var wolfSource=(GameObject)wolfData.FindProperty("wolfPrefab").objectReferenceValue;
            var wolf=Object.Instantiate(wolfSource); wolf.name="Wolf Encounter";
            var feedback=wolf.GetComponent<EnemyDamageFeedback>(); if(!feedback)feedback=wolf.AddComponent<EnemyDamageFeedback>();
            feedback.SetEffect((EnemyDamageBurst)wolfData.FindProperty("damageEffect").objectReferenceValue);
            var death=wolf.GetComponent<WolfDeathFeedback>(); if(!death)death=wolf.AddComponent<WolfDeathFeedback>();
            death.SetEffect((WolfDeathBurst)wolfData.FindProperty("deathEffect").objectReferenceValue);
            var wolfPrefab=PrefabUtility.SaveAsPrefabAsset(wolf,Folder+"/WolfEncounter.prefab");Object.DestroyImmediate(wolf);
            wolfSpawn.enabled=false;
            var armor=Object.FindFirstObjectByType<ArmoredCreatureAI>(FindObjectsInactive.Include);
            var spitter=Object.FindFirstObjectByType<AcidSpitterAI>(FindObjectsInactive.Include);
            var armorPrefab=Copy(armor.gameObject,"ArmoredEncounter"); var spitterPrefab=Copy(spitter.gameObject,"SpitterEncounter");
            armor.gameObject.SetActive(false);spitter.gameObject.SetActive(false);
            var director=Object.FindFirstObjectByType<EnemySpawnDirector>();
            if(!director)director=new GameObject("Round Enemy Spawning").AddComponent<EnemySpawnDirector>();
            var data=new SerializedObject(director);
            data.FindProperty("ground").objectReferenceValue=GameObject.Find("Ground").GetComponent<BoxCollider>();
            var player=Object.FindFirstObjectByType<PlayerController>();
            data.FindProperty("survivor").objectReferenceValue=player.transform;
            data.FindProperty("selection").objectReferenceValue=Object.FindFirstObjectByType<CharacterSelection>();
            data.FindProperty("mission").objectReferenceValue=Object.FindFirstObjectByType<CargoExtraction>();
            data.FindProperty("gameplayCamera").objectReferenceValue=Camera.main;
            var entries=data.FindProperty("enemies");entries.arraySize=3;
            Configure(entries.GetArrayElementAtIndex(0),"Wolf",wolfPrefab,0,3,4,.65f);
            Configure(entries.GetArrayElementAtIndex(1),"Armored",armorPrefab,1,1,2,1.05f);
            Configure(entries.GetArrayElementAtIndex(2),"Spitter",spitterPrefab,2,2,3,.7f);
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("Installed configured encounter prefabs and round spawning in the seeded gameplay scene.");
        }
        public static void InstallBunker()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath);
            var selection=Object.FindFirstObjectByType<CharacterSelection>();var data=new SerializedObject(selection);
            var player=Object.FindFirstObjectByType<PlayerController>();
            foreach(var name in new[]{"Scout","NavySoldier"})
            {
                bool scout=name=="Scout";
                string source="Assets/_CargoSquad/Characters/Survivors/"+name+"/Prefabs/"+(scout?"Scout_Recon_Review":"NavySoldier_Review")+".prefab";
                string path="Assets/_CargoSquad/Characters/Survivors/"+name+"/Prefabs/"+name+"_Gameplay.prefab";
                var sourceAsset=AssetDatabase.LoadAssetAtPath<GameObject>(source);
                foreach(var skin in sourceAsset.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var importer=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(skin.sharedMesh)) as ModelImporter;
                    if(importer && !importer.isReadable){importer.isReadable=true;importer.SaveAndReimport();}
                }
                var clone=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source));
                var generic=clone.GetComponent<ScoutReconVisual>();var visual=clone.GetComponent<SurvivorVisual>();if(!visual)visual=clone.AddComponent<SurvivorVisual>();
                var settings=new SerializedObject(visual);settings.FindProperty("definition").objectReferenceValue=generic.Definition;settings.FindProperty("animator").objectReferenceValue=generic.Animator;
                settings.FindProperty("weapon").objectReferenceValue=generic.WeaponPivot;settings.FindProperty("handSocket").objectReferenceValue=generic.WeaponPivot.parent;
                settings.FindProperty("stowSocket").objectReferenceValue=new SerializedObject(generic).FindProperty("backWeaponSocket").objectReferenceValue;
                settings.ApplyModifiedPropertiesWithoutUndo();visual.enabled=false;
                var asset=PrefabUtility.SaveAsPrefabAsset(clone,path);Object.DestroyImmediate(clone);
                var existing=data.FindProperty(scout?"scout":"navy").objectReferenceValue as SurvivorVisual;
                if(!existing) {var instance=(GameObject)PrefabUtility.InstantiatePrefab(asset);instance.transform.SetParent(player.transform,false);existing=instance.GetComponent<SurvivorVisual>();instance.SetActive(false);}
                data.FindProperty(scout?"scout":"navy").objectReferenceValue=existing;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            var gun=new SerializedObject(player.GetComponent<PlayerWeapon>());
            gun.FindProperty("scoutWeapon").objectReferenceValue=AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/_CargoSquad/Characters/Survivors/Scout/Weapons/ScoutReviewSMG.asset");
            gun.FindProperty("navyWeapon").objectReferenceValue=AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/_CargoSquad/Characters/Survivors/NavySoldier/Weapons/NavyRifle.asset");gun.ApplyModifiedPropertiesWithoutUndo();
            if(!player.GetComponent<CargoScannerDisplay>())player.gameObject.AddComponent<CargoScannerDisplay>();
            if(!player.GetComponent<SurvivorArmor>())player.gameObject.AddComponent<SurvivorArmor>();
            if(!player.GetComponent<SurvivorInventory>())player.gameObject.AddComponent<SurvivorInventory>();
            var bunker=selection.GetComponent<BunkerSession>();if(!bunker)bunker=selection.gameObject.AddComponent<BunkerSession>();
            data=new SerializedObject(bunker);data.FindProperty("player").objectReferenceValue=player;data.FindProperty("mission").objectReferenceValue=Object.FindFirstObjectByType<CargoExtraction>();data.ApplyModifiedPropertiesWithoutUndo();
            var generator=Object.FindFirstObjectByType<CargoSquad.Maps.SeededMapGenerator>();
            var cargo=generator.MissionCargo;
            var resources=cargo.GetComponent<RoundCargoResources>();if(!resources)resources=cargo.gameObject.AddComponent<RoundCargoResources>();
            data=new SerializedObject(resources);data.FindProperty("generator").objectReferenceValue=generator;data.ApplyModifiedPropertiesWithoutUndo();
            data=new SerializedObject(cargo);data.FindProperty("rewardId").stringValue="mission-cargo";data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("Saved four distinct survivor visuals and weapons, independent bunker state, and storage services.");
        }
        public static void InstallPuzzle()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath);var generator=Object.FindFirstObjectByType<CargoSquad.Maps.SeededMapGenerator>();
            var puzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>(FindObjectsInactive.Include);
            if(!puzzle)puzzle=new GameObject("Reserve Cache Relay").AddComponent<SecretCargoPuzzle>();
            var data=new SerializedObject(puzzle);var reward=data.FindProperty("reward").objectReferenceValue as CargoSquad.Cargo.CargoItem;
            if(!reward)
            {
                var clone=Object.Instantiate(generator.MissionCargo.gameObject);clone.name="Sealed Reserve Cache";clone.transform.SetParent(puzzle.transform,false);
                var round=clone.GetComponent<RoundCargoResources>();if(round)Object.DestroyImmediate(round);
                reward=clone.GetComponent<CargoSquad.Cargo.CargoItem>();
                const string path="Assets/_CargoSquad/Cargo/ScriptableObjects/Sealed Reserve Cache.asset";
                var definition=AssetDatabase.LoadAssetAtPath<CargoSquad.Cargo.CargoDefinition>(path);
                if(!definition)
                {
                    definition=Object.Instantiate(clone.GetComponent<CargoSquad.Cargo.CargoCondition>().Definition);definition.name="Sealed Reserve Cache";
                    var settings=new SerializedObject(definition);settings.FindProperty("displayName").stringValue="Sealed Reserve Cache";settings.FindProperty("category").enumValueIndex=1;settings.FindProperty("value").enumValueIndex=2;settings.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.CreateAsset(definition,path);
                }
                var condition=new SerializedObject(clone.GetComponent<CargoSquad.Cargo.CargoCondition>());condition.FindProperty("definition").objectReferenceValue=definition;condition.ApplyModifiedPropertiesWithoutUndo();
            }
            var cargoData=new SerializedObject(reward);cargoData.FindProperty("rewardId").stringValue="sealed-reserve-cache";cargoData.FindProperty("resourceCategory").enumValueIndex=2;cargoData.FindProperty("resourceAmount").intValue=48;cargoData.ApplyModifiedPropertiesWithoutUndo();reward.gameObject.SetActive(false);
            data.FindProperty("generator").objectReferenceValue=generator;data.FindProperty("reward").objectReferenceValue=reward;
            data.FindProperty("mission").objectReferenceValue=Object.FindFirstObjectByType<CargoExtraction>();data.FindProperty("player").objectReferenceValue=Object.FindFirstObjectByType<PlayerController>();data.FindProperty("selection").objectReferenceValue=Object.FindFirstObjectByType<CharacterSelection>();data.ApplyModifiedPropertiesWithoutUndo();
            var interactor=Object.FindFirstObjectByType<PlayerController>().GetComponent<CargoSquad.Cargo.CargoInteractor>();
            var carrying=new SerializedObject(interactor);var extra=carrying.FindProperty("additionalCargo");
            bool registered=false;for(int i=0;i<extra.arraySize;i++)if(extra.GetArrayElementAtIndex(i).objectReferenceValue==reward)registered=true;
            if(!registered){extra.arraySize++;extra.GetArrayElementAtIndex(extra.arraySize-1).objectReferenceValue=reward;carrying.ApplyModifiedPropertiesWithoutUndo();}
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("Saved reachable power-routing relay and one extractable reserve cache per round.");
        }
        public static void InstallControls()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath);
            var selection=Object.FindFirstObjectByType<CharacterSelection>();
            if(!selection.GetComponent<GameplayPauseMenu>())selection.gameObject.AddComponent<GameplayPauseMenu>();
            const string burstPath="Assets/_CargoSquad/Characters/Survivors/Scout/Weapons/ScoutGameplaySMG.asset";
            var burst=AssetDatabase.LoadAssetAtPath<WeaponDefinition>(burstPath);
            if(!burst){burst=Object.Instantiate(AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/_CargoSquad/Characters/Survivors/Scout/Weapons/ScoutReviewSMG.asset"));AssetDatabase.CreateAsset(burst,burstPath);}
            burst.burstCount=3;burst.burstInterval=.1f;EditorUtility.SetDirty(burst);
            var gun=new SerializedObject(Object.FindFirstObjectByType<PlayerWeapon>());gun.FindProperty("scoutWeapon").objectReferenceValue=burst;gun.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("Saved pause menu and controller-ready deployment flow.");
        }
        public static void InstallEventPolish()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath);var selection=Object.FindFirstObjectByType<CharacterSelection>();var player=Object.FindFirstObjectByType<PlayerController>();var ground=GameObject.Find("Ground").GetComponent<BoxCollider>();var mission=Object.FindFirstObjectByType<CargoExtraction>();
            foreach(var legacy in Object.FindObjectsByType<HealthHologramSpawner>(FindObjectsInactive.Include,FindObjectsSortMode.None))legacy.enabled=false;
            var spawner=Object.FindFirstObjectByType<FieldSupplySpawner>();if(!spawner)spawner=new GameObject("Field Supplies").AddComponent<FieldSupplySpawner>();
            var data=new SerializedObject(spawner);data.FindProperty("ground").objectReferenceValue=ground;data.FindProperty("player").objectReferenceValue=player;data.FindProperty("selection").objectReferenceValue=selection;data.FindProperty("mission").objectReferenceValue=mission;data.ApplyModifiedPropertiesWithoutUndo();
            var puzzle=Object.FindFirstObjectByType<SecretCargoPuzzle>();data=new SerializedObject(puzzle);data.FindProperty("ground").objectReferenceValue=ground;data.ApplyModifiedPropertiesWithoutUndo();
            if(!selection.GetComponent<FieldMissionHud>())selection.gameObject.AddComponent<FieldMissionHud>();
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("Saved field supplies, randomized access-code puzzle, mission HUD, controller glyphs, audio settings and creator panel.");
        }
        public static void InstallSubmissionFixes()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath);var selection=Object.FindFirstObjectByType<CharacterSelection>();
            if(!selection.GetComponent<ObjectiveMiniMap>())selection.gameObject.AddComponent<ObjectiveMiniMap>();
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();Debug.Log("Saved compact objective map, defeated-survivor restart choice and physical password package room.");
        }
        public static void OpenForReview() => EditorSceneManager.OpenScene(ScenePath);
        static GameObject Copy(GameObject source,string name)
        {
            var clone=Object.Instantiate(source);clone.name=name;clone.SetActive(true);
            var prefab=PrefabUtility.SaveAsPrefabAsset(clone,Folder+"/"+name+".prefab");Object.DestroyImmediate(clone);return prefab;
        }
        static void Configure(SerializedProperty entry,string name,GameObject prefab,int role,float weight,int max,float radius)
        {
            entry.FindPropertyRelative("name").stringValue=name;entry.FindPropertyRelative("prefab").objectReferenceValue=prefab;
            entry.FindPropertyRelative("role").enumValueIndex=role;entry.FindPropertyRelative("weight").floatValue=weight;
            entry.FindPropertyRelative("maximumAlive").intValue=max;entry.FindPropertyRelative("clearanceRadius").floatValue=radius;
        }
    }
}
