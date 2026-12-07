using System;
using System.Linq;
using CargoSquad.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CargoSquad.Editor
{
    /// <summary>Adds the single environment-audio director to the seeded mission scene. Idempotent.</summary>
    public static class IndustrialSoundscapeSetup
    {
        public const string SettingsPath = "Assets/_CargoSquad/Environment/IndustrialExpansion/Audio/Resources/IndustrialSoundscape.asset";

        [MenuItem("Cargo Squad/Maps/Install Industrial Soundscape on Seeded Mission")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            string path = LargePrototypeSetup.ScenePath;
            var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.IsValid() || !scene.isLoaded;
            if (!opened && scene.isDirty) throw new InvalidOperationException("Save or close the seeded mission before installing audio.");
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
            if (scene.path != LargePrototypeSetup.ScenePath) throw new InvalidOperationException("Soundscape setup is restricted to the seeded mission scene.");
            var settings = AssetDatabase.LoadAssetAtPath<IndustrialSoundscapeSettings>(SettingsPath);
            if (!settings) throw new InvalidOperationException("Missing " + SettingsPath);
            var existing = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<IndustrialSoundscape>(true)).ToArray();
            if (existing.Length > 1) throw new InvalidOperationException("The seeded mission has more than one IndustrialSoundscape.");
            var soundscape = existing.FirstOrDefault();
            if (!soundscape)
            {
                var host = new GameObject("Industrial Soundscape");
                SceneManager.MoveGameObjectToScene(host, scene);
                soundscape = host.AddComponent<IndustrialSoundscape>();
            }
            soundscape.Configure(settings);
            EditorUtility.SetDirty(soundscape);
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }
}
