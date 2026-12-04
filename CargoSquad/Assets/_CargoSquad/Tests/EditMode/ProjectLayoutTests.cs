using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CargoSquad.Tests
{
    public class ProjectLayoutTests
    {
        [Test]
        public void BuildAndPreviewScenesAndCharacterPrefabsResolve()
        {
            const string root = "Assets/_CargoSquad";
            string[] scenes = AssetDatabase.FindAssets("t:Scene", new[] { root + "/Scenes" })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            Assert.That(scenes.Length, Is.GreaterThanOrEqualTo(11));
            foreach (var entry in EditorBuildSettings.scenes)
            {
                Assert.That(scenes, Does.Contain(entry.path));
                Assert.That(AssetDatabase.AssetPathToGUID(entry.path), Is.EqualTo(entry.guid.ToString()));
            }
            string[] prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { root + "/Characters" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/Prefabs/")).ToArray();
            Assert.That(prefabs.Length, Is.GreaterThanOrEqualTo(13));
            foreach (string path in prefabs)
                AssertNoMissingScripts(AssetDatabase.LoadAssetAtPath<GameObject>(path), path);

            foreach (string path in scenes)
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.IsValid() || !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    Assert.IsTrue(scene.isLoaded, path);
                    foreach (var obj in scene.GetRootGameObjects()) AssertNoMissingScripts(obj, path);
                    foreach (var dependency in AssetDatabase.GetDependencies(path))
                        Assert.IsNotNull(AssetDatabase.LoadMainAssetAtPath(dependency), dependency);
                }
                finally
                {
                    if (opened) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        static void AssertNoMissingScripts(GameObject root, string path)
        {
            Assert.IsNotNull(root, path);
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                Assert.Zero(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject),
                    $"{path}: {child.name}");
        }
    }
}
