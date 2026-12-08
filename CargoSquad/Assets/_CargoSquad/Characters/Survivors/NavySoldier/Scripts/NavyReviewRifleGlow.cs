using System.Collections.Generic;
using UnityEngine;

namespace CargoSquad.Visuals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SurvivorVisual))]
    public sealed class NavyReviewRifleGlow : MonoBehaviour
    {
        sealed class RifleSurface
        {
            public Renderer Renderer;
            public Material[] Original;
            public Material[] Powered;
        }

        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly Color Blue = new Color(.13f, 1.24f, 1.85f);
        readonly Dictionary<Material, Material> variants = new Dictionary<Material, Material>();
        readonly List<RifleSurface> surfaces = new List<RifleSurface>();
        bool initialized, glowing;

        void Initialize()
        {
            initialized = true;
            var rifle = GetComponent<SurvivorVisual>().Weapon;
            if (!rifle) return;
            foreach (var renderer in rifle.GetComponentsInChildren<MeshRenderer>(true))
            {
                var original = renderer.sharedMaterials;
                var powered = (Material[])original.Clone();
                bool supportsGlow = false;
                for (int i = 0; i < original.Length; i++)
                {
                    var material = original[i];
                    if (!material || !material.HasProperty(EmissionColor)) continue;
                    if (!variants.TryGetValue(material, out var variant))
                    {
                        variant = new Material(material) { name = material.name + " (Review Ammo Glow)" };
                        variant.EnableKeyword("_EMISSION");
                        if (variant.HasProperty(EmissionMap) && variant.HasProperty(BaseMap))
                            variant.SetTexture(EmissionMap, material.GetTexture(BaseMap));
                        variants.Add(material, variant);
                    }
                    powered[i] = variant;
                    supportsGlow = true;
                }
                if (supportsGlow)
                    surfaces.Add(new RifleSurface { Renderer = renderer, Original = original, Powered = powered });
            }
        }

        public void SetPower(float intensity)
        {
            bool active = intensity > 0f && isActiveAndEnabled;
            if (active && !initialized) Initialize();
            if (active != glowing)
            {
                foreach (var surface in surfaces)
                    if (surface.Renderer)
                        surface.Renderer.sharedMaterials = active ? surface.Powered : surface.Original;
                glowing = active;
            }
            if (!active) return;
            foreach (var material in variants.Values)
                material.SetColor(EmissionColor, Blue * intensity);
        }

        void OnDisable() => SetPower(0f);

        void OnDestroy()
        {
            foreach (var material in variants.Values) Destroy(material);
        }
    }
}
