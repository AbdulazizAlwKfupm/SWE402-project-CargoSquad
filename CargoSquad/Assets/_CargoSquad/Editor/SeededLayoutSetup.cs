using System;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CargoSquad.Editor
{
    public static class SeededLayoutSetup
    {
        [MenuItem("Cargo Squad/Maps/Install Seeded Layouts on Large Prototype")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            string path = LargePrototypeSetup.ScenePath;
            var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save or close the large prototype before installing seed bindings.");
            var previous = SceneManager.GetActiveScene();
            try
            {
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene); Configure(scene);
                EditorSceneManager.SaveScene(scene, path);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }
        public static void Configure(Scene scene)
        {
            if (scene.path != LargePrototypeSetup.ScenePath) throw new InvalidOperationException("Seeded setup is restricted to the approved large prototype.");
            T[] All<T>() where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
            var layout = All<LargePrototypeLayout>().Single();
            var modules = All<EnvironmentModule>().OrderBy(m => m.name, StringComparer.Ordinal).ToArray();
            var bindings = modules.Select(m => new SeededModuleBinding { placementId = m.name, module = m }).ToArray();
            var spawner = All<LocalWolfSpawn>().Single().transform;
            var anchors = new[] { spawner }.Concat(spawner.Cast<Transform>().Where(t => t.name.StartsWith("Wolf Patrol", StringComparison.Ordinal)))
                .Concat(All<ArmoredCreatureAI>().Select(x => x.transform)).Concat(All<AcidSpitterAI>().Select(x => x.transform)).ToArray();
            var ids = AssetDatabase.FindAssets("t:Prefab", new[] { LargePrototypeSetup.PrefabPath })
                .Select(AssetDatabase.GUIDToAssetPath).Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<EnvironmentModule>().ModuleId)
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (ids.Length != 31) throw new InvalidOperationException("Expected the unchanged 31-type approved catalogue.");
            var generator = layout.GetComponent<SeededMapGenerator>() ?? layout.gameObject.AddComponent<SeededMapGenerator>();
            generator.Configure(layout, bindings, anchors, ids, All<CargoSquad.Cargo.CargoItem>().Single());
            var planner = new SeededLayoutPlanner(generator.CreateCatalog()); // Certify both deterministic fallbacks and the cargo sockets before saving anything.
            var flow = layout.GetComponent<SeededDeploymentFlow>() ?? layout.gameObject.AddComponent<SeededDeploymentFlow>();
            flow.Configure(All<CargoExtraction>().Single(), All<MissionResultPanel>().Single());
            EditorUtility.SetDirty(generator); EditorUtility.SetDirty(flow);
            IndustrialSoundscapeSetup.Configure(scene); // Environment audio follows the same idempotent install.
            Debug.Log("Seeded prototype installed: " + modules.Length + " existing instances; catalogue " + planner.Catalog.Fingerprint);
        }
    }
}
