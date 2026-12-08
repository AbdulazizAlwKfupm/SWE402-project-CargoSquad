using System;
using System.Collections.Generic;
using CargoSquad.Maps;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace CargoSquad.Visuals
{
    [DisallowMultipleComponent]
    public sealed class IndustrialAtmosphereVfx : MonoBehaviour
    {
        private enum Effect { Steam, Dust, Sparks, Debris, Downwash }

        [Serializable]
        private sealed class Emitter
        {
            public string label;
            public bool enabled = true;
            public Effect effect;
            public Vector3 localPosition;
            public Vector3 localDrift = Vector3.up;
            [Range(1, 12)] public int count = 4;
            public Vector2 interval = new Vector2(3f, 5f);
            [Min(.05f)] public float lifetime = 1f;
            [Range(0, 1)] public float opacity = .3f;
            [NonSerialized] public ParticleSystem particles;
            [NonSerialized] public float nextBurst;
            [NonSerialized] public Transform anchor;
            [NonSerialized] public bool useUnscaledTime;
        }

        [Serializable]
        private sealed class Flicker
        {
            public Light light;
            public bool enabled = true;
            [Range(0f, .3f)] public float intensityDip = .16f;
            public Vector2 interval = new Vector2(5f, 10f);
            [Min(.15f)] public float duration = .55f;
            [NonSerialized] public float normalIntensity;
            [NonSerialized] public float nextDip;
        }

        [SerializeField] private Material softParticleMaterial;
        [SerializeField] private Material sparkMaterial;
        [SerializeField] private Emitter[] emitters = Array.Empty<Emitter>();
        [SerializeField] private Flicker[] lights = Array.Empty<Flicker>();

        [SerializeField] private bool useSeededModules;
        private readonly List<Emitter> district = new();
        private Camera view;
        private IndustrialSoundscape soundscape;
        private Transform rotor;
        private Collider ground;
        private Renderer apron;
        private Emitter downwash, rotorDebris;
        private float washStrength, nextWash, nextFleck;

        private void Start()
        {
            if (!useSeededModules) return;
            var map = FindFirstObjectByType<SeededMapGenerator>();
            if (!map || !map.Generated || map.gameObject.scene != gameObject.scene) return;
            view = Camera.main;
            soundscape = FindFirstObjectByType<IndustrialSoundscape>();
            var pavement = GameObject.Find("Ground");
            if (pavement) ground = pavement.GetComponent<Collider>();
            foreach (var binding in map.Bindings)
            {
                if (!binding.module) continue;
                var module = binding.module.transform;
                switch (binding.placementId)
                {
                    case "warehouse-01":
                    case "warehouse-02":
                        Attach(module, "Pipe Flange", "Warehouse pipe steam", Effect.Steam, false);
                        Attach(module, "Cabinet Door", "Warehouse cabinet sparks", Effect.Sparks, false);
                        Attach(module, "Rear Cladding Rib", "Warehouse cladding fragments", Effect.Debris, true);
                        break;
                    case "power-room":
                        Attach(module, "Vent Surround", "Power room vent steam", Effect.Steam, true);
                        break;
                    case "south-machinery":
                        Attach(module, "Exhaust", "Generator exhaust steam", Effect.Steam, true);
                        Attach(module, "Maintenance Control", "Generator control sparks", Effect.Sparks, true);
                        Attach(module, "Machinery Base", "Machinery dust", Effect.Dust, true);
                        break;
                    case "service-cable-spools":
                        Attach(module, "Coiled Cable", "Exposed cable sparks", Effect.Sparks, true);
                        break;
                    case "helicopter-landing-pad":
                        apron = FindPart(module, "Raised Concrete Apron");
                        break;
                    case "extraction-helicopter":
                        foreach (var child in module.GetComponentsInChildren<Transform>(true))
                            if (child.name == "Four Blade Main Rotor") { rotor = child; break; }
                        break;
                }
            }
            if (rotor && ground && map.ExtractionGroup && softParticleMaterial)
            {
                downwash = MakeWash(map.ExtractionGroup, "Rotor downwash dust", Effect.Downwash, softParticleMaterial);
                rotorDebris = MakeWash(map.ExtractionGroup, "Rotor downwash flecks", Effect.Debris, sparkMaterial);
            }
        }

        private static Renderer FindPart(Transform module, string name)
        {
            foreach (var renderer in module.GetComponentsInChildren<Renderer>(true))
                if (renderer.name == name) return renderer;
            return null;
        }

        private void Attach(Transform module, string partName, string label, Effect effect, bool outward)
        {
            var part = FindPart(module, partName);
            var material = effect == Effect.Sparks || effect == Effect.Debris ? sparkMaterial : softParticleMaterial;
            if (!part || !material) return;
            Bounds bounds = part.bounds;
            Vector3 direction = Vector3.ProjectOnPlane(bounds.center - module.position, Vector3.up).normalized;
            if (!outward) direction = -direction;
            if (direction.sqrMagnitude < .1f) direction = module.forward;
            Vector3 limit = bounds.extents;
            float edge = Mathf.Min(limit.x / Mathf.Max(.001f, Mathf.Abs(direction.x)),
                limit.z / Mathf.Max(.001f, Mathf.Abs(direction.z)));
            Vector3 point = bounds.center + direction * (edge + .09f);
            if (partName == "Exhaust") point = bounds.center + Vector3.up * (limit.y + .08f);
            if (effect == Effect.Dust) point.y = bounds.max.y + .10f;
            if (Physics.CheckSphere(point, .045f, ~0, QueryTriggerInteraction.Ignore))
            {
                point += direction * .20f;
                if (Physics.CheckSphere(point, .045f, ~0, QueryTriggerInteraction.Ignore)) return;
            }
            var item = new Emitter
            {
                label = label, effect = effect, anchor = part.transform,
                localPosition = part.transform.InverseTransformPoint(point),
                localDrift = part.transform.InverseTransformDirection(direction * .25f + Vector3.up * .55f),
                count = effect == Effect.Steam ? 5 : effect == Effect.Sparks ? 5 : 3,
                interval = effect == Effect.Debris ? new Vector2(7f, 12f) : new Vector2(2.8f, 6.5f),
                lifetime = effect == Effect.Sparks ? .27f : effect == Effect.Debris ? .65f : 1.35f,
                opacity = effect == Effect.Steam ? .4f : effect == Effect.Dust ? .35f : .88f,
                nextBurst = Time.time + Random.Range(.35f, 2.7f)
            };
            item.particles = CreateEmitter(item, material);
            district.Add(item);
        }

        private Emitter MakeWash(Transform parent, string label, Effect effect, Material material)
        {
            if (!material) return null;
            var item = new Emitter { label = label, effect = effect, anchor = parent, useUnscaledTime = true };
            item.particles = CreateEmitter(item, material);
            return item;
        }

        private bool OnScreen(Vector3 position)
        {
            if (!view || !view.enabled) return false;
            var point = view.WorldToViewportPoint(position);
            return point.z > 0f && point.x > -.15f && point.x < 1.15f && point.y > -.15f && point.y < 1.15f;
        }

        private void UpdateDownwash(float now)
        {
            if (downwash == null || !downwash.particles) return;
            bool operating = rotor && rotor.gameObject.activeInHierarchy && ground && soundscape &&
                soundscape.Helicopter && soundscape.TargetLevel(IndustrialLoopEmitter.Role.Helicopter) > 0f;
            washStrength = Mathf.MoveTowards(washStrength, operating ? 1f : 0f, Time.unscaledDeltaTime / (operating ? .9f : .55f));
            if (!rotor || !ground) return;
            Vector3 center = rotor.position;
            center.y = ground.bounds.max.y;
            downwash.particles.transform.position = center;
            if (rotorDebris != null) rotorDebris.particles.transform.position = center;
            if (!operating || washStrength < .1f || !OnScreen(center)) return;
            if (now >= nextWash)
            {
                EmitWash(downwash, center, 5, false);
                nextWash = now + .19f;
            }
            if (rotorDebris != null && now >= nextFleck)
            {
                EmitWash(rotorDebris, center, 2, true);
                nextFleck = now + .75f;
            }
        }

        private void EmitWash(Emitter item, Vector3 center, int count, bool debris)
        {
            var particles = item.particles;
            if (!particles.isPlaying) particles.Play(false);
            float start = Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < count; i++)
            {
                float angle = start + i * Mathf.PI * 2f / count;
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 point = center + outward * Random.Range(1.1f, 2.1f);
                if (!ground.Raycast(new Ray(point + Vector3.up * 2f, Vector3.down), out var hit, 4f)) continue;
                point = hit.point;
                if (apron)
                {
                    Bounds pad = apron.bounds;
                    if (point.x >= pad.min.x && point.x <= pad.max.x && point.z >= pad.min.z && point.z <= pad.max.z)
                        point.y = Mathf.Max(point.y, pad.max.y);
                }
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = point + Vector3.up * .08f,
                    velocity = outward * Random.Range(1.3f, 2.4f) + Vector3.up * (debris ? .52f : .16f),
                    startLifetime = debris ? .34f : Random.Range(.65f, .9f),
                    startSize = debris ? .06f : Random.Range(.48f, .77f),
                    startColor = debris ? new Color(.48f, .37f, .29f, .74f * washStrength) :
                        new Color(.71f, .62f, .51f, .56f * washStrength),
                    rotation = Random.Range(0f, 360f)
                }, 1);
            }
        }

        private void OnEnable()
        {
            float now = Time.time;
            if (!useSeededModules) foreach (var item in emitters)
            {
                var material = item.effect == Effect.Sparks ? sparkMaterial : softParticleMaterial;
                if (!item.particles && material) item.particles = CreateEmitter(item, material);
                item.nextBurst = now + Delay(item.interval) * .25f;
            }
            foreach (var item in lights)
            {
                if (!item.light) continue;
                item.normalIntensity = item.light.intensity;
                item.nextDip = now + Delay(item.interval);
            }
        }

        private void OnDisable()
        {
            foreach (var item in emitters)
                if (item.particles) item.particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (var item in district) Clear(item);
            Clear(downwash);
            Clear(rotorDebris);
            washStrength = 0f;
            foreach (var item in lights)
                if (item.light) item.light.intensity = item.normalIntensity;
        }

        private static void Clear(Emitter item)
        {
            if (item?.particles) item.particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void OnDestroy()
        {
            foreach (var item in district)
                if (item.particles) Destroy(item.particles.gameObject);
            if (downwash?.particles) Destroy(downwash.particles.gameObject);
            if (rotorDebris?.particles) Destroy(rotorDebris.particles.gameObject);
        }

        private void Update()
        {
            float now = Time.time;
            if (useSeededModules)
            {
                foreach (var item in district)
                {
                    if (!item.particles || now < item.nextBurst) continue;
                    if (item.particles.gameObject.activeInHierarchy && OnScreen(item.particles.transform.position)) Burst(item);
                    item.nextBurst = now + Delay(item.interval);
                }
                UpdateDownwash(now);
            }
            foreach (var item in emitters)
            {
                if (!item.enabled || !item.particles || now < item.nextBurst) continue;
                Burst(item);
                item.nextBurst = now + Delay(item.interval);
            }

            foreach (var item in lights)
            {
                if (!item.light) continue;
                float elapsed = now - item.nextDip;
                if (!item.enabled || elapsed < 0f)
                {
                    item.light.intensity = item.normalIntensity;
                    continue;
                }

                float progress = Mathf.Clamp01(elapsed / item.duration);
                float dip = Mathf.Sin(Mathf.PI * progress);
                item.light.intensity = item.normalIntensity * (1f - item.intensityDip * dip * dip);
                if (progress >= 1f) item.nextDip = now + Delay(item.interval);
            }
        }

        private static float Delay(Vector2 interval) =>
            Random.Range(Mathf.Max(.2f, interval.x), Mathf.Max(.2f, interval.x, interval.y));

        private ParticleSystem CreateEmitter(Emitter item, Material material)
        {
            var host = new GameObject(item.label);
            host.SetActive(false);
            host.transform.SetParent(item.anchor ? item.anchor : transform, false);
            host.transform.localPosition = item.localPosition;
            var particles = host.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.playOnAwake = false;
            main.useUnscaledTime = item.useUnscaledTime;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = item.effect == Effect.Downwash ? 28 : item.anchor ? 12 : 24;
            main.gravityModifier = item.effect == Effect.Sparks ? .55f : item.effect == Effect.Debris ? .38f : 0f;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(item.effect == Effect.Sparks ? 1f : 0f, 0f),
                    new GradientAlphaKey(1f, .2f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            if (item.effect == Effect.Steam || item.effect == Effect.Downwash)
            {
                var growth = particles.sizeOverLifetime;
                growth.enabled = true;
                growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .45f, 1f, 1.2f));
            }

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = item.effect == Effect.Sparks ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            renderer.velocityScale = .18f;
            renderer.lengthScale = 1.1f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", Color.white);
            renderer.SetPropertyBlock(properties);
            host.SetActive(true);
            return particles;
        }

        private void Burst(Emitter item)
        {
            bool steam = item.effect == Effect.Steam;
            bool sparks = item.effect == Effect.Sparks;
            bool debris = item.effect == Effect.Debris;
            var particles = item.particles;
            particles.Play(false);
            for (int i = 0; i < item.count; i++)
            {
                Color color = sparks ? Color.Lerp(new Color(1f, .38f, .08f), new Color(1f, .89f, .42f), Random.value)
                    : steam ? new Color(.88f, .9f, .9f) : new Color(.78f, .69f, .57f);
                color.a = item.opacity;
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = particles.transform.position + Random.insideUnitSphere * (sparks ? .035f : steam ? (item.anchor ? .055f : .14f) : debris ? .035f : (item.anchor ? .24f : 1.25f)),
                    velocity = particles.transform.TransformDirection(item.localDrift) * Random.Range(.7f, 1.3f) +
                        Random.insideUnitSphere * (sparks ? 1.5f : steam ? (item.anchor ? .14f : .2f) : debris ? .18f : (item.anchor ? .06f : .04f)),
                    startLifetime = item.lifetime * Random.Range(.82f, 1.12f),
                    startSize = Random.Range(.75f, 1.25f) * (sparks ? .085f : steam ? (item.anchor ? .48f : .72f) : debris ? .07f : (item.anchor ? .14f : .12f)),
                    startColor = color,
                    rotation = Random.Range(0f, 360f)
                }, 1);
            }
        }
    }
}
