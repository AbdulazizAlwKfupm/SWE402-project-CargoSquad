using System.Linq;
using CargoSquad.Maps;
using UnityEditor;
using UnityEngine;

namespace CargoSquad.Editor
{
    public static class EnclosedRoomPolish
    {
        const string Root = "Assets/_CargoSquad/Environment/IndustrialExpansion/";
        public static void Apply()
        {
            foreach (string name in new[] { "ExtractionSupport", "StorageShed", "Warehouse" })
            {
                string path = Root + "Prefabs/" + name + ".prefab";
                var prefab = PrefabUtility.LoadPrefabContents(path);
                try { Enclose(prefab.transform, name); PrefabUtility.SaveAsPrefabAsset(prefab, path); }
                finally { PrefabUtility.UnloadPrefabContents(prefab); }
            }
            AssetDatabase.SaveAssets();
        }
        static void Enclose(Transform root, string name)
        {
            if (root.Find("Complete Industrial Roof")) { Finish(root, name); return; }
            bool air = name == "ExtractionSupport", shed = name == "StorageShed";
            float width = air ? 7.6f : 10f, depth = air ? 5.6f : shed ? 7.4f : 8f;
            float height = air ? 3.2f : 3.8f;
            var interior = new Bounds(new Vector3(0, 1.5f, 0), new Vector3(width - .3f, 5, depth - .3f));
            FadeableWall Tag(GameObject g, bool roof = false)
            {
                var tag = g.GetComponent<FadeableWall>() ?? g.AddComponent<FadeableWall>();
                tag.room = root; tag.interior = interior; tag.roof = roof; return tag;
            }
            void Part(string label, Vector3 position, Vector3 scale, string material, bool solid = true, bool roof = false)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = label;
                g.transform.SetParent(root, false); g.transform.localPosition = position; g.transform.localScale = scale;
                g.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/" + material + ".mat");
                if (!solid) Object.DestroyImmediate(g.GetComponent<Collider>());
                Tag(g, roof);
            }
            // Existing collision and cargo-bay dimensions remain intact. Upper infill closes authored cutaways.
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>().ToArray())
            {
                if (renderer.GetComponent<FadeableWall>() || new[] { "West Wall", "East Wall", "Rear Wall", "Shed Side Wall", "Rear Cutaway", "Entry Wall", "Entry Wall West", "Entry Wall East", "Entry Jamb", "Cutaway Wall Cap", "Cladding Fold", "Wall Plinth", "Rear Cladding Rib" }.Contains(renderer.name)) Tag(renderer.gameObject);
                if (renderer.name == "Entry Wall" || renderer.name == "Entry Wall West" || renderer.name == "Entry Wall East" || renderer.name == "Rear Cutaway")
                {
                    var p = root.InverseTransformPoint(renderer.transform.position);
                    float top = p.y + renderer.transform.localScale.y * .5f;
                    Part("Upper " + renderer.name, new Vector3(p.x, (top + height) * .5f, p.z),
                        new Vector3(renderer.transform.localScale.x, height - top, renderer.transform.localScale.z), "Petrol Blue Container");
                }
            }
            if (air)
            {
                Part("Operations West Wall", new Vector3(-width/2,height/2,0), new Vector3(.24f,height,depth), "Petrol Blue Container");
                Part("Operations East Wall", new Vector3(width/2,height/2,0), new Vector3(.24f,height,depth), "Petrol Blue Container");
                Part("Operations Rear Wall", new Vector3(0,height/2,depth/2), new Vector3(width,height,.24f), "Concrete Walls");
                // Four metre entrance leaves the central approach clear for every survivor and carried cargo.
                foreach (float side in new[] {-1f,1f})
                    Part("Operations Entry Wall", new Vector3(side*(width/4+1),height/2,-depth/2), new Vector3((width-4)/2,height,.24f), "Petrol Blue Container");
            }
            float entryZ = air ? -depth/2 : shed ? depth/2 : -depth/2;
            Part("Entrance Header", new Vector3(0,height-.2f,entryZ), new Vector3(width,.4f,.3f), "Dark Galvanized Steel");
            Part("Complete Industrial Roof", new Vector3(0,height+.12f,0), new Vector3(width+.4f,.24f,depth+.4f), "Dark Galvanized Steel", false, true);
            Finish(root, name);
        }
        static void Finish(Transform root, string name)
        {
            if (name == "ExtractionSupport")
            {
                foreach (var t in root.GetComponentsInChildren<Transform>().Where(t => t.name == "Air Operations Sign Backing" || t.name == "Sign AIR OPERATIONS / 06"))
                { var p = t.localPosition; p.z = t.name.StartsWith("Sign ") ? -2.98f : -2.88f; t.localPosition = p; }
                return;
            }
            if (root.Find("Upper Side Infill")) return;
            foreach (var wall in root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Shed Side Wall" || r.name == "West Wall" || r.name == "East Wall").ToArray())
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = "Upper Side Infill"; g.transform.SetParent(root, false);
                var p = wall.transform.localPosition; var size = wall.transform.localScale; float top = p.y + size.y * .5f;
                g.transform.localPosition = new Vector3(p.x, (top + 3.8f)*.5f, p.z); g.transform.localScale = new Vector3(size.x, 3.8f-top, size.z);
                g.GetComponent<Renderer>().sharedMaterial = wall.sharedMaterial;
                var tag = g.AddComponent<FadeableWall>(); var source = wall.GetComponent<FadeableWall>(); tag.room = root; tag.interior = source.interior;
            }
        }
    }
}
