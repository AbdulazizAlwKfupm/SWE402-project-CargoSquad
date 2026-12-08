using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.Visuals
{
    // Opt-in on the pixel-art review roots. The weapon supplies its already-resolved environment hit.
    [DisallowMultipleComponent]
    public sealed class TacticalSurfaceImpact : MonoBehaviour
    {
        enum WeaponStyle { Scout, Navy, Heavy, Medic }
        enum Surface { Other, Metal, Concrete }

        [SerializeField] WeaponStyle style;
        [SerializeField] Material sparkMaterial;
        [SerializeField] Material dustMaterial;

        readonly Vector3[] volleyPoints = new Vector3[4];
        readonly List<Material> surfaceMaterials = new List<Material>(4);
        readonly System.Random variation = new System.Random();
        int volleyCount;
        ParticleSystem sparks, chips, dust;
        Material chipMaterial;

        public void BeginVolley() => volleyCount = 0;

        // Return true when this component owns the impact, even if a nearby pellet was merged.
        public bool PlaySurfaceHit(RaycastHit hit)
        {
            if (!isActiveAndEnabled || !sparkMaterial || !dustMaterial) return false;
            if (style == WeaponStyle.Heavy)
            {
                if (volleyCount == volleyPoints.Length) return true;
                for (int i = 0; i < volleyCount; i++)
                    if ((volleyPoints[i] - hit.point).sqrMagnitude < .12f * .12f) return true;
                volleyPoints[volleyCount++] = hit.point;
            }

            var normal = hit.normal;
            // Lift only enough to clear the struck surface's depth buffer.
            var point = hit.point + normal * .012f;
            if (style == WeaponStyle.Medic)
            {
                EnsureSparks();
                Emit(sparks, point, normal, 5, new Color(.25f, .9f, 1f), .045f, 3.5f, .14f);
                return true;
            }

            float scale = style == WeaponStyle.Heavy ? 1.22f : style == WeaponStyle.Scout ? .76f : 1f;
            var surface = Classify(hit.collider);
            if (surface == Surface.Metal)
            {
                EnsureSparks();
                Emit(sparks, point, normal, style == WeaponStyle.Heavy ? 7 : 5,
                    new Color(1f, .56f, .13f), .048f * scale, 4.5f * scale, .18f);
            }
            else
            {
                if (!dust) dust = MakeSystem("Tactical impact dust", dustMaterial, 36, .08f, false, true);
                bool concrete = surface == Surface.Concrete;
                if (concrete)
                    Emit(dust, point, normal, 4, new Color(.39f, .40f, .41f, .65f),
                        .27f * scale, .85f, .24f, .08f);
                else
                    Emit(dust, point, normal, 2, new Color(.67f, .67f, .66f, .48f), .13f * scale, 1.3f, .34f);
            }

            if (surface != Surface.Other)
            {
                if (!chips)
                {
                    // The shared muzzle material supplies the approved URP particle shader.
                    // A private, untextured instance makes small square pixel debris.
                    chipMaterial = new Material(sparkMaterial);
                    chipMaterial.SetTexture("_BaseMap", null);
                    chips = MakeSystem("Tactical impact chips", chipMaterial, 40, .95f, false, false);
                }
                if (surface == Surface.Metal)
                    Emit(chips, point, normal, style == WeaponStyle.Heavy ? 4 : 3,
                        new Color(.56f, .49f, .41f), .052f * scale, 2.8f * scale, .31f);
                else
                    Emit(chips, point, normal, style == WeaponStyle.Heavy ? 4 : style == WeaponStyle.Scout ? 2 : 3,
                        new Color(.32f, .33f, .34f, .84f), .034f * scale, 1.85f * scale, .18f, .06f);
            }
            return true;
        }

        void EnsureSparks()
        {
            if (!sparks) sparks = MakeSystem("Tactical impact sparks", sparkMaterial, 56, .45f, true, false);
        }

        Surface Classify(Collider collider)
        {
            var physical = collider.sharedMaterial;
            var surface = Match(physical ? physical.name : null);
            if (surface != Surface.Other) return surface;

            var renderer = collider.GetComponentInParent<Renderer>();
            if (renderer)
            {
                renderer.GetSharedMaterials(surfaceMaterials);
                // Mixed materials without a per-collider assignment should use the hit object's name.
                if (surfaceMaterials.Count == 1 && surfaceMaterials[0])
                {
                    var material = surfaceMaterials[0];
                    surface = Match(material.name);
                    if (surface != Surface.Other) return surface;
                    if (material.HasProperty("_Metallic") && material.GetFloat("_Metallic") >= .5f)
                        return Surface.Metal;
                }
            }
            return Match(collider.name);
        }

        static Surface Match(string label)
        {
            if (string.IsNullOrEmpty(label)) return Surface.Other;
            bool Has(string token) => label.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
            if (Has("metal") || Has("steel") || Has("galvanized") || Has("aluminum") ||
                Has("freight container") || Has("container body") || Has("petrol blue container") ||
                Has("oxide red container") || Has("corrugated") || Has("pipe") || Has("shelf rail"))
                return Surface.Metal;
            if (Has("concrete") || Has("asphalt") || Has("masonry") || Has("brick") ||
                Has("warehouse floor") || Has("rubble") || Has("pavement"))
                return Surface.Concrete;
            return Surface.Other;
        }

        ParticleSystem MakeSystem(string label, Material material, int limit, float gravity, bool stretch, bool expand)
        {
            var host = new GameObject(label);
            host.SetActive(false);
            host.transform.SetParent(transform, false);
            var system = host.AddComponent<ParticleSystem>();
            system.useAutoRandomSeed = false;
            system.randomSeed = 3427u;
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = limit;
            main.gravityModifier = gravity;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;

            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .2f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            if (expand)
            {
                var growth = system.sizeOverLifetime;
                growth.enabled = true;
                growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .45f, 1f, 1.65f));
            }

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.lengthScale = 1.4f;
            renderer.velocityScale = .035f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", Color.white);
            renderer.SetPropertyBlock(properties);
            host.SetActive(true);
            return system;
        }

        void Emit(ParticleSystem system, Vector3 point, Vector3 normal, int count, Color color,
            float size, float speed, float lifetime, float highlight = .30f)
        {
            if (!system.isPlaying) system.Play(false);
            for (int i = 0; i < count && system.particleCount < system.main.maxParticles; i++)
            {
                var jitter = new Vector3(Sample(-1f, 1f), Sample(-1f, 1f), Sample(-1f, 1f));
                var direction = normal + Vector3.ProjectOnPlane(jitter, normal) * 1.25f;
                var tint = Color.Lerp(color, Color.white, Sample(.03f, highlight));
                tint.a = color.a;
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = direction.normalized * Sample(.48f, 1f) * speed,
                    startColor = tint,
                    startSize = size * Sample(.65f, 1.25f),
                    startLifetime = lifetime * Sample(.72f, 1.12f),
                    rotation = Sample(0f, 360f)
                }, 1);
            }
        }

        float Sample(float minimum, float maximum) => Mathf.Lerp(minimum, maximum, (float)variation.NextDouble());

        void OnDisable()
        {
            if (sparks) sparks.Clear();
            if (chips) chips.Clear();
            if (dust) dust.Clear();
        }

        void OnDestroy()
        {
            if (chipMaterial) Destroy(chipMaterial);
        }
    }
}
