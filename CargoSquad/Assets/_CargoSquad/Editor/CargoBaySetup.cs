using System.Linq;
using CargoSquad.Maps;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CargoSquad.Editor
{
    /// <summary>
    /// Indoor cargo bays for the seeded mission. The mission cargo may only use a "cargo" socket inside an enclosed,
    /// floor-marked room: the warehouse's existing staging bay and the bulk-storage shed, which gains a front cutaway wall
    /// with a doorway. The container corner is outdoors, so it has no cargo socket. Each bay is a 3 x 3 m clear square
    /// framed by safety-yellow lines with corner blocks and an orange "CARGO BAY" floor label. All bay parts are
    /// children of one "Cargo Bay" group, so applying the bays again replaces them instead of stacking copies.
    /// </summary>
    public static partial class LargePrototypeSetup
    {
        public const string CargoBayGroup = "Cargo Bay";
        public const string CargoBayLine = "Cargo Bay Line";
        public const string CargoBayLabel = "Cargo Bay Label";
        public const float CargoBaySize = 3f;
        static readonly Vector3 WarehouseCargo = new Vector3(0, .225f, 1.4f);
        static readonly Vector3 ShedCargo = new Vector3(0, .27f, .8f);
        static readonly Color BayLabelOrange = new Color(.87f, .59f, .15f, 1);

        static EnvironmentModule.Socket[] ShedSockets() => new[] {
            Socket("loading-bay", V(0, 0, 4.5f), Vector3.forward, 4f), Socket("cargo", ShedCargo, Vector3.forward, CargoBaySize) };
        static EnvironmentModule.Socket[] ContainerCornerSockets() => new[] { Socket("service-approach", V(0, 0, -5.5f), Vector3.back, 3) };

        [MenuItem("Cargo Squad/Maps/Apply Indoor Cargo Bays to Module Prefabs")]
        public static void ApplyIndoorCargoBays()
        {
            Edit("Warehouse", root => WarehouseCargoBay(root), null);
            Edit("StorageShed", root => ShedCargoRoom(root), ShedSockets());
            Edit("ContainerCorner", null, ContainerCornerSockets());
            AssetDatabase.SaveAssets();
            Debug.Log("Indoor cargo bays applied to Warehouse and StorageShed; ContainerCorner has no cargo socket.");
        }

        static void Edit(string prefab, System.Action<Transform> build, EnvironmentModule.Socket[] sockets)
        {
            string path = PrefabPath + "/" + prefab + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                build?.Invoke(root.transform);
                if (sockets != null)
                {
                    var module = new SerializedObject(root.GetComponent<EnvironmentModule>());
                    var list = module.FindProperty("sockets");
                    list.arraySize = sockets.Length;
                    for (int i = 0; i < sockets.Length; i++)
                    {
                        var item = list.GetArrayElementAtIndex(i);
                        item.FindPropertyRelative("id").stringValue = sockets[i].id;
                        item.FindPropertyRelative("position").vector3Value = sockets[i].position;
                        item.FindPropertyRelative("outward").vector3Value = sockets[i].outward;
                        item.FindPropertyRelative("clearance").floatValue = sockets[i].clearance;
                    }
                    module.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(root, path); // Saving over the asset keeps its GUID.
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Transform BayGroup(Transform root)
        {
            foreach (var old in root.Cast<Transform>().Where(t => t.name == CargoBayGroup).ToArray()) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(CargoBayGroup).transform;
            group.SetParent(root, false);
            return group;
        }

        /// <summary>Frames the warehouse's existing staging bay; the cargo socket stays at local (0, 0.225, 1.4).</summary>
        static void WarehouseCargoBay(Transform root)
        {
            var bay = BayGroup(root);
            BayMarkings(bay, new Vector3(WarehouseCargo.x, .035f, WarehouseCargo.z), -.62f);
        }

        /// <summary>Encloses the shed's open front with cutaway walls and a 4 m doorway, then marks its cargo bay. The walls start
        /// 2 m from the centre line, so the shed still fits the centre block beside the protected 3.8 m warehouse spine.</summary>
        static void ShedCargoRoom(Transform root)
        {
            var bay = BayGroup(root);
            foreach (float x in new[] { -3.4f, 3.4f })
            {
                Part(bay, "Entry Wall", V(x, .55f, 3.7f), V(2.8f, 1.1f, .34f), "Petrol Blue Container", true);
                Part(bay, "Cutaway Wall Cap", V(x, 1.13f, 3.7f), V(2.92f, .12f, .48f), "Galvanized Trim");
                Part(bay, "Entry Jamb", V(x - Mathf.Sign(x) * 1.4f, .9f, 3.7f), V(.22f, 1.8f, .42f), "Dark Galvanized Steel");
            }
            Part(bay, "Entry Threshold", V(0, .05f, 3.7f), V(4f, .03f, .16f), "Galvanized Trim");
            Part(bay, "Threshold Dark Hazard Band", V(0, .055f, 3.35f), V(3.8f, .01f, .35f), "Seams and Labels");
            for (float x = -1.65f; x <= 1.66f; x += .4125f)
                Part(bay, "Threshold Hazard Stripe", V(x, .06f, 3.35f), V(.22f, .01f, .35f), "Worn Safety Yellow");
            // Inside the frame on the doorway side (clear of the overhead light), reading upright from the entrance.
            BayMarkings(bay, new Vector3(ShedCargo.x, .055f, ShedCargo.z), ShedCargo.z + .95f, 180);
        }

        /// <summary>A 3 x 3 m bay outline with corner blocks around <paramref name="centre"/>, plus a floor label at local z that
        /// reads upright for someone walking in through the room's entrance.</summary>
        static void BayMarkings(Transform bay, Vector3 centre, float labelZ, float labelYaw = 0)
        {
            float h = CargoBaySize * .5f, w = .16f;
            foreach (float s in new[] { -1f, 1f })
            {
                Part(bay, CargoBayLine, centre + V(0, 0, s * h), V(CargoBaySize + w, .012f, w), "Worn Safety Yellow");
                Part(bay, CargoBayLine, centre + V(s * h, 0, 0), V(w, .012f, CargoBaySize + w), "Worn Safety Yellow");
                foreach (float t in new[] { -1f, 1f })
                    Part(bay, "Cargo Bay Corner", centre + V(s * (h - .14f), .002f, t * (h - .14f)), V(.4f, .012f, .4f), "Worn Safety Yellow");
            }
            var g = new GameObject(CargoBayLabel, typeof(TextMeshPro));
            g.transform.SetParent(bay, false);
            g.transform.localPosition = new Vector3(centre.x, centre.y + .01f, labelZ);
            g.transform.localRotation = Quaternion.Euler(90, labelYaw, 0);
            var label = g.GetComponent<TextMeshPro>();
            label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            label.text = "CARGO BAY"; label.fontSize = 4.2f; label.fontStyle = FontStyles.Bold; label.color = BayLabelOrange;
            label.alignment = TextAlignmentOptions.Center; label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(2.9f, .6f); label.ForceMeshUpdate();
        }
    }
}
