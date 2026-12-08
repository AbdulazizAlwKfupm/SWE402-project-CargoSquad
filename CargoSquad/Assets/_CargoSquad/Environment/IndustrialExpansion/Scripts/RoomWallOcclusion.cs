using System.Collections.Generic;
using System.Linq;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Missions;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.Maps
{
    [DefaultExecutionOrder(11000)]
    public sealed class RoomWallOcclusion : MonoBehaviour
    {
        sealed class Wall
        {
            public Renderer Renderer;
            public FadeableWall Tag;
            public Material[] Original, Transparent;
            public MaterialPropertyBlock Saved = new MaterialPropertyBlock(), Block = new MaterialPropertyBlock();
            public ShadowCastingMode Shadows;
            public float Visibility = 1;
            public bool Applied;
        }
        readonly List<Wall> walls = new List<Wall>();
        readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
        CargoInteractor player;
        Health health;
        CargoExtraction mission;
        Camera view;
        public int FadedCount => walls.Count(w => w.Visibility < .99f);
        void Start()
        {
            player = FindFirstObjectByType<CargoInteractor>(); health = player ? player.GetComponent<Health>() : null;
            mission = FindFirstObjectByType<CargoExtraction>(); view = Camera.main;
            foreach (var tag in FindObjectsByType<FadeableWall>(FindObjectsSortMode.None).Where(w => w.gameObject.scene == gameObject.scene))
            {
                var renderer = tag.GetComponent<Renderer>();
                var wall = new Wall { Tag = tag, Renderer = renderer, Original = renderer.sharedMaterials, Shadows = renderer.shadowCastingMode };
                renderer.GetPropertyBlock(wall.Saved);
                wall.Transparent = wall.Original.Select(Transparent).ToArray(); walls.Add(wall);
            }
        }
        Material Transparent(Material original)
        {
            if (materials.TryGetValue(original, out var cached)) return cached;
            var m = new Material(original) { name = original.name + " (room occlusion)", renderQueue = 3000 };
            m.SetFloat("_Surface", 1); m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0); m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON"); m.SetShaderPassEnabled("ShadowCaster", false);
            materials.Add(original, m); return m;
        }
        void LateUpdate()
        {
            if (!player || !view) return;
            bool active = (!health || !health.IsDead) && (!mission || !mission.IsComplete);
            foreach (var wall in walls)
            {
                if (!wall.Renderer) continue;
                bool inside = wall.Tag.Contains(player.transform.position);
                bool obstructed = active && (wall.Tag.room ? inside : true) && (wall.Tag.roof || Blocks(wall.Renderer.bounds, player.transform.position + Vector3.up * .2f) ||
                    Blocks(wall.Renderer.bounds, player.transform.position - Vector3.up * .65f) ||
                    (player.CarriedCargo && Blocks(wall.Renderer.bounds, player.CarriedCargo.transform.position)));
                wall.Visibility = Mathf.MoveTowards(wall.Visibility, obstructed ? (wall.Tag.roof ? 0f : .28f) : 1, Mathf.Min(Time.unscaledDeltaTime, .05f) * 2.4f);
                if (wall.Visibility >= .999f)
                {
                    if (wall.Applied)
                    {
                        wall.Renderer.sharedMaterials = wall.Original;
                        for (int i = 0; i < wall.Original.Length; i++) wall.Renderer.SetPropertyBlock(null, i);
                        wall.Renderer.SetPropertyBlock(wall.Saved); wall.Renderer.shadowCastingMode = wall.Shadows; wall.Applied = false;
                    }
                    continue;
                }
                if (!wall.Applied) { wall.Renderer.sharedMaterials = wall.Transparent; wall.Renderer.shadowCastingMode = ShadowCastingMode.Off; wall.Applied = true; }
                // Per-material blocks preserve each original wall tint; no renderer.material calls or per-frame clones.
                for (int i = 0; i < wall.Original.Length; i++)
                {
                    var original = wall.Original[i]; wall.Block.Clear();
                    Color color = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") : original.color;
                    color.a *= wall.Visibility; wall.Block.SetColor("_BaseColor", color); wall.Block.SetColor("_Color", color);
                    wall.Renderer.SetPropertyBlock(wall.Block, i);
                }
            }
        }
        bool Blocks(Bounds bounds, Vector3 target)
        {
            // Orthographic rays are parallel: tracing from the camera position would incorrectly fade nearby side walls.
            var screen = view.WorldToScreenPoint(target); if (screen.z <= 0) return false;
            var ray = view.ScreenPointToRay(screen);
            return bounds.IntersectRay(ray, out float distance) && distance < Vector3.Dot(target - ray.origin, ray.direction) - .05f;
        }
        void OnDisable() => Restore();
        void Restore()
        {
            foreach (var wall in walls)
            {
                if (!wall.Renderer) continue;
                wall.Renderer.sharedMaterials = wall.Original;
                for (int i = 0; i < wall.Original.Length; i++) wall.Renderer.SetPropertyBlock(null, i);
                wall.Renderer.SetPropertyBlock(wall.Saved); wall.Renderer.shadowCastingMode = wall.Shadows; wall.Visibility = 1; wall.Applied = false;
            }
        }
        void OnDestroy()
        {
            Restore(); foreach (var material in materials.Values) if (material) Destroy(material); materials.Clear(); walls.Clear();
        }
    }
}
