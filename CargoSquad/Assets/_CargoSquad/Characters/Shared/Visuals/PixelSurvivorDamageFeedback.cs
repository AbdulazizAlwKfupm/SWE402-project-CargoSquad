using System.Collections.Generic;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.Visuals
{
    [DisallowMultipleComponent, DefaultExecutionOrder(300)]
    [RequireComponent(typeof(ScoutReconVisual))]
    public sealed class PixelSurvivorDamageFeedback : MonoBehaviour
    {
        [SerializeField] Material particleMaterial;
        [SerializeField, Range(.08f, .25f)] float flashDuration = .18f;
        [SerializeField, Min(.1f)] float indicatorDuration = .48f;

        sealed class Surface
        {
            public Renderer Renderer;
            public Material[] Original;
        }

        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        readonly List<Surface> activeSurfaces = new();
        readonly Dictionary<Material, Material> flashes = new();
        ScoutReconVisual visual;
        Health health;
        Camera view;
        RectTransform hudRoot;
        SurvivorDamageIndicator indicator;
        ParticleSystem sparks;
        Transform chest;
        Quaternion savedChestRotation;
        Color flashFrom, flashTint, flashPeak;
        Vector3 source, savedCameraPosition;
        float flashStarted, flashEnd, indicatorEnd, kickStarted, kickDuration, kickAmplitude;
        bool rendering, chestOffset;
        public Vector2 CameraKick { get; private set; }

        void Awake()
        {
            visual = GetComponent<ScoutReconVisual>();
            chest = visual.DamageRecoilChest;
        }

        // Bind to the existing player Health and HUD on deployment. No input or health ownership here.
        public void Bind(Health damageSource, Camera camera, RectTransform indicatorRoot)
        {
            if (health == damageSource && view == camera && hudRoot == indicatorRoot) return;
            Disconnect();
            if (indicator && hudRoot != indicatorRoot)
            {
                Destroy(indicator.gameObject);
                indicator = null;
            }
            health = damageSource;
            view = camera;
            hudRoot = indicatorRoot;
            if (isActiveAndEnabled && health) health.ImpactResolved += Present;
        }

        void OnEnable()
        {
            if (health) health.ImpactResolved += Present;
            RenderPipelineManager.beginCameraRendering += BeforeRender;
            RenderPipelineManager.endCameraRendering += AfterRender;
        }

        void OnDisable()
        {
            Disconnect();
            RenderPipelineManager.beginCameraRendering -= BeforeRender;
            RenderPipelineManager.endCameraRendering -= AfterRender;
        }

        void Disconnect()
        {
            if (health) health.ImpactResolved -= Present;
            RestorePose();
            RestoreMaterials();
            if (indicator) indicator.enabled = false;
            if (sparks) sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            flashEnd = indicatorEnd = kickDuration = 0f;
            CameraKick = Vector2.zero;
        }

        void OnDestroy()
        {
            if (indicator) Destroy(indicator.gameObject);
            foreach (var material in flashes.Values) Destroy(material);
        }

        void Present(Vector3? point, Vector3 normal, Vector3? attackerDirection, bool powerful)
        {
            source = attackerDirection ?? (normal.sqrMagnitude > .001f ? normal : Vector3.zero);
            source.y = 0f;
            if (source.sqrMagnitude < .001f && point.HasValue)
                source = Vector3.ProjectOnPlane(point.Value - transform.position, Vector3.up);
            source = source.normalized;
            float now = Time.unscaledTime;
            flashFrom = flashTint;
            flashPeak = powerful ? new Color(2.85f, 1.71f, 1.66f) : new Color(1.88f, 1.02f, .98f);
            flashStarted = now;
            flashEnd = now + flashDuration;
            BeginFlash();
            indicatorEnd = now + indicatorDuration;
            kickStarted = now;
            kickDuration = powerful ? .18f : .11f;
            kickAmplitude = powerful ? .083f : .016f;
            Vector3 exit = normal.sqrMagnitude > .001f ? normal.normalized : source;
            if (exit.sqrMagnitude < .001f) exit = transform.forward;
            Vector3 location = point ?? (transform.position + Vector3.up * 1.02f + exit * .26f);
            Burst(location + exit * .018f, exit, powerful);
            UpdateIndicator(now);
        }

        void BeginFlash()
        {
            // Reuse variants per source material and preserve texture and existing material slots.
            if (activeSurfaces.Count != 0) return;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is not (MeshRenderer or SkinnedMeshRenderer) ||
                    renderer.transform.IsChildOf(visual.WeaponPivot) ||
                    (visual.CargoSocket && renderer.transform.IsChildOf(visual.CargoSocket.transform)) ||
                    renderer.GetComponentInParent<CargoItem>()) continue;
                var original = renderer.sharedMaterials;
                var slots = (Material[])original.Clone();
                bool changed = false;
                for (int i = 0; i < original.Length; i++)
                {
                    var material = original[i];
                    if (!material || !material.HasProperty(EmissionColor)) continue;
                    if (!flashes.TryGetValue(material, out var flash))
                    {
                        flash = new Material(material) { name = material.name + " (Pixel Survivor Hit)" };
                        flash.EnableKeyword("_EMISSION");
                        if (flash.HasProperty(EmissionMap) && flash.HasProperty(BaseMap))
                            flash.SetTexture(EmissionMap, material.GetTexture(BaseMap));
                        flashes.Add(material, flash);
                    }
                    slots[i] = flash;
                    changed = true;
                }
                if (!changed) continue;
                activeSurfaces.Add(new Surface { Renderer = renderer, Original = original });
                renderer.sharedMaterials = slots;
            }
            SetFlashTint(flashFrom);
        }

        void SetFlashTint(Color tint)
        {
            flashTint = tint;
            foreach (var pair in flashes)
                pair.Value.SetColor(EmissionColor, pair.Key.GetColor(EmissionColor) + tint);
        }

        void RestoreMaterials()
        {
            foreach (var surface in activeSurfaces)
                if (surface.Renderer) surface.Renderer.sharedMaterials = surface.Original;
            activeSurfaces.Clear();
            flashTint = Color.clear;
        }

        void UpdateIndicator(float now)
        {
            if (!hudRoot || !hudRoot.gameObject.activeInHierarchy || !view || now >= indicatorEnd)
            {
                if (indicator) indicator.enabled = false;
                return;
            }
            if (!indicator)
            {
                var host = new GameObject("Pixel Survivor Damage Indicator", typeof(RectTransform), typeof(CanvasRenderer));
                indicator = host.AddComponent<SurvivorDamageIndicator>();
                indicator.transform.SetParent(hudRoot, false);
                indicator.rectTransform.sizeDelta = new Vector2(124f, 124f);
                indicator.rectTransform.localScale = Vector3.one * 1.50f;
                indicator.raycastTarget = false;
            }
            Vector3 viewport = view.WorldToViewportPoint(transform.position + Vector3.up * .85f);
            indicator.rectTransform.anchorMin = indicator.rectTransform.anchorMax = new Vector2(viewport.x, viewport.y);
            indicator.rectTransform.anchoredPosition = Vector2.zero;
            var heading = new Vector2(Vector3.Dot(source, view.transform.right), Vector3.Dot(source, view.transform.up));
            float remaining = Mathf.Clamp01((indicatorEnd - now) / indicatorDuration);
            indicator.enabled = viewport.z > 0f;
            indicator.Present(heading.normalized, .93f * Mathf.SmoothStep(0f, 1f, remaining));
        }

        void LateUpdate()
        {
            float now = Time.unscaledTime;
            if (activeSurfaces.Count > 0)
            {
                if (now >= flashEnd) RestoreMaterials();
                else
                {
                    const float rise = .024f;
                    float age = now - flashStarted;
                    if (age < rise)
                        SetFlashTint(Color.Lerp(flashFrom, flashPeak, Mathf.SmoothStep(0f, 1f, age / rise)));
                    else
                    {
                        float fade = 1f - Mathf.SmoothStep(0f, 1f, (age - rise) / (flashDuration - rise));
                        SetFlashTint(flashPeak * fade);
                    }
                }
            }
            UpdateIndicator(now);
            if (kickDuration <= 0f || now >= kickStarted + kickDuration)
            {
                CameraKick = Vector2.zero;
                return;
            }
            float phase = (now - kickStarted) / kickDuration;
            float falloff = 1f - phase;
            CameraKick = new Vector2(Mathf.Sin(.8f + phase * 13f), .55f * Mathf.Sin(.5f + phase * 17f)) *
                (kickAmplitude * falloff * falloff);
        }

        // Apply camera shake/recoil only for the rendered view. Aim rays and animation IK use the
        // untouched transforms, including on the following frame.
        void BeforeRender(ScriptableRenderContext _, Camera camera)
        {
            if (camera != view || rendering || kickDuration <= 0f) return;
            float age = Time.unscaledTime - kickStarted;
            if (age >= kickDuration) return;
            rendering = true;
            savedCameraPosition = view.transform.position;
            view.transform.position += view.transform.right * CameraKick.x + view.transform.up * CameraKick.y;
            if (!chest || kickAmplitude <= .04f || source.sqrMagnitude < .001f ||
                visual.Phase != ScoutReconVisual.LoadPhase.Ready) return;
            savedChestRotation = chest.rotation;
            chestOffset = true;
            float phase = Mathf.Clamp01(age / kickDuration);
            float lean = 2.3f * Mathf.Sin(Mathf.PI * phase) * (1f - .35f * phase);
            chest.rotation = Quaternion.AngleAxis(-lean, Vector3.Cross(Vector3.up, source)) * savedChestRotation;
        }

        void AfterRender(ScriptableRenderContext _, Camera camera)
        {
            if (camera == view) RestorePose();
        }

        void RestorePose()
        {
            if (!rendering) return;
            if (view) view.transform.position = savedCameraPosition;
            if (chestOffset && chest) chest.rotation = savedChestRotation;
            chestOffset = false;
            rendering = false;
        }

        void Burst(Vector3 point, Vector3 normal, bool powerful)
        {
            if (!particleMaterial) return;
            if (!sparks)
            {
                var host = new GameObject("Survivor contact particles");
                host.SetActive(false);
                host.transform.SetParent(transform, false);
                sparks = host.AddComponent<ParticleSystem>();
                sparks.useAutoRandomSeed = false;
                sparks.randomSeed = 8293;
                var main = sparks.main;
                main.playOnAwake = false;
                main.loop = false;
                main.maxParticles = 24;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.useUnscaledTime = true;
                main.gravityModifier = .60f;
                var emission = sparks.emission;
                emission.enabled = false;
                var shape = sparks.shape;
                shape.enabled = false;
                var fade = sparks.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                var renderer = host.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = particleMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 1.45f;
                renderer.velocityScale = .028f;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                host.SetActive(true);
            }
            if (!sparks.isPlaying) sparks.Play(false);
            Vector3 side = Vector3.Cross(Vector3.up, normal);
            int count = powerful ? 8 : 5;
            for (int i = 0; i < count && sparks.particleCount < sparks.main.maxParticles; i++)
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = normal * (1.35f + .18f * (i % 4)) + side * ((i - (count - 1) * .5f) * .46f) +
                        Vector3.up * (.37f + .12f * (i % 3)),
                    startColor = i % 3 == 0 ? new Color(1f, .68f, .34f, .97f) : new Color(1f, .31f, .16f, .93f),
                    startSize = (powerful ? .076f : .063f) * (i % 3 == 0 ? .75f : 1f),
                    startLifetime = powerful ? .26f : .21f
                }, 1);
        }
    }
}
