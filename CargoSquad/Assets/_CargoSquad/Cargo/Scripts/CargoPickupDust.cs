using UnityEngine;

namespace CargoSquad.Cargo
{
    [DisallowMultipleComponent, RequireComponent(typeof(CargoInteractor))]
    public sealed class CargoPickupDust : MonoBehaviour
    {
        [SerializeField] private Material dustMaterial;
        [SerializeField, Range(1, 24)] private int particleCount = 10;
        [SerializeField, Min(.05f)] private float particleSize = .82f;
        [SerializeField, Min(.05f)] private float lifetime = .36f;

        [Header("Drop Dust")]
        [SerializeField, Range(1, 24)] private int dropParticleCount = 12;
        [SerializeField, Min(.05f)] private float dropParticleSize = .90f;
        [SerializeField, Range(0f, 1f)] private float dropOpacity = .90f;
        [SerializeField, Range(.41f, .435f)] private float dropLifetime = .43f;

        private CargoInteractor interactor;
        private ParticleSystem dust, flecks;

        private void Awake()
        {
            interactor = GetComponent<CargoInteractor>();
            if (!dustMaterial) return;
            dust = CreatePool("Cargo Pickup Dust Particles", true);
            flecks = CreatePool("Cargo lift and landing flecks", false);
        }

        private ParticleSystem CreatePool(string label, bool soft)
        {

            var emitter = new GameObject(label);
            emitter.SetActive(false);
            emitter.transform.SetParent(transform, false);
            var system = emitter.AddComponent<ParticleSystem>();

            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = soft ? 48 : 16;
            main.gravityModifier = soft ? 0f : .85f;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(.55f, 0f), new GradientAlphaKey(1f, .18f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var growth = system.sizeOverLifetime;
            growth.enabled = soft;
            growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .65f, 1f, 1.2f));
            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = dustMaterial;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", new Color(.72f, .66f, .58f, .78f));
            if (!soft) tint.SetTexture("_BaseMap", Texture2D.whiteTexture);
            renderer.SetPropertyBlock(tint);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            emitter.SetActive(true);
            return system;
        }

        private void OnEnable()
        {
            interactor.CargoPickedUp += EmitPickup;
            interactor.CargoDropped += EmitDrop;
        }
        private void OnDisable()
        {
            interactor.CargoPickedUp -= EmitPickup;
            interactor.CargoDropped -= EmitDrop;
            if (dust) dust.Clear();
            if (flecks) flecks.Clear();
        }

        private void EmitPickup(Bounds bounds) => Emit(bounds, interactor.CarriedCargo, false);

        private void EmitDrop(CargoItem cargo) => Emit(cargo.Collider.bounds, cargo, true);

        private void Emit(Bounds bounds, CargoItem cargo, bool landing)
        {
            if (!dust || (landing && dropOpacity <= 0f)) return;
            float mass = cargo && cargo.Definition ? cargo.Definition.EffectiveLoad(1f) : 1f;
            float strength = Mathf.Lerp(.87f, 1.15f, Mathf.InverseLerp(.65f, 1.5f, mass));
            Vector3 ground = new Vector3(bounds.center.x, bounds.min.y + .045f, bounds.center.z);
            int count = Mathf.RoundToInt((landing ? dropParticleCount : particleCount) * strength * .72f);
            float size = (landing ? dropParticleSize : particleSize) * strength * .72f;
            float duration = landing ? dropLifetime : lifetime;
            float opacity = landing ? dropOpacity : .72f;
            if (!dust.isPlaying) dust.Play(false);
            if (!flecks.isPlaying) flecks.Play(false);
            for (int i = 0; i < count; i++)
            {
                float angle = (i + .5f) * Mathf.PI * 2f / count;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var edge = Vector3.Scale(direction, bounds.extents) * (landing ? .92f : .52f);
                dust.Emit(new ParticleSystem.EmitParams
                {
                    position = ground + edge,
                    velocity = direction * ((landing ? 1.27f : .57f) * strength) + Vector3.up * (landing ? .16f : .43f),
                    startLifetime = duration * (.88f + .04f * (i % 5)),
                    startSize = size * (.85f + .09f * (i % 4)),
                    startColor = new Color(.91f, .88f, .83f, opacity),
                    rotation = i * 53f
                }, 1);
                if (i >= (landing ? 5 : 3)) continue;
                flecks.Emit(new ParticleSystem.EmitParams
                {
                    position = ground + edge,
                    velocity = direction * ((landing ? 1.15f : .29f) * strength) + Vector3.up * (landing ? 1.05f : 1.25f),
                    startLifetime = landing ? .27f : .22f,
                    startSize = .045f * strength,
                    startColor = new Color(.73f, .69f, .62f, .82f),
                    rotation = i * 47f
                }, 1);
            }
        }
    }
}
