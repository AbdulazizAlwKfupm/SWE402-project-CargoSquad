using System.Linq;
using CargoSquad.Maps;
using UnityEditor;
using UnityEngine;
namespace CargoSquad.Editor
{
    public static class FinalMapPolishSetup
    {
        [MenuItem("Cargo Squad/Maps/Apply Final Room Wall Tags")]
        public static void Apply()
        {
            foreach (string name in new[] { "Warehouse", "StorageShed" })
            {
                string path = LargePrototypeSetup.PrefabPath + "/" + name + ".prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var names = name == "Warehouse" ? new[] { "East Wall", "West Wall", "Rear Wall", "Entry Wall West", "Entry Wall East", "Cutaway Wall Cap", "Entry Jamb", "Cladding Fold", "Wall Plinth", "Rear Cladding Rib" } :
                        new[] { "Shed Side Wall", "Rear Cutaway", "Entry Wall", "Cutaway Wall Cap", "Entry Jamb" };
                    foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true).Where(r => names.Contains(r.name)))
                        if (!renderer.GetComponent<FadeableWall>()) renderer.gameObject.AddComponent<FadeableWall>();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
