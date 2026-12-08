using UnityEngine;

namespace CargoSquad.AI
{
    public sealed class AcidImpactSplash : MonoBehaviour
    {
        [SerializeField] ParticleSystem droplets, surfaceSplash;
        [SerializeField, Range(6, 12)] int dropletCount = 9;
        [SerializeField, Min(.01f)] float dropletSize = .045f;
        [SerializeField, Min(.01f)] float splashSize = .33f;
        [SerializeField, Range(.3f, .5f)] float dropletDuration = .43f;
        [SerializeField, Range(.2f, .35f)] float splashDuration = .27f;
        [SerializeField] Color liquidTint = new Color(.73f, 1f, .48f);

        [Header("Survivor Impact")]
        [SerializeField, Range(8, 12)] int survivorDropletCount = 10;
        [SerializeField, Min(.01f)] float survivorDropletSize = .065f;
        [SerializeField, Min(0f)] float survivorDropletSpread = 1f;
        [SerializeField, Range(.3f, .5f)] float survivorDropletDuration = .46f;
        [SerializeField, Min(.01f)] float survivorSplashSize = .54f;
        [SerializeField, Range(.5f, 1f)] float survivorSplashDuration = .65f;
        [SerializeField, Min(0f)] float survivorSurfaceOffset = .09f;
        [SerializeField] Color survivorTint = new Color(.9f, 1f, .66f);

        [Header("Visual stain on scenery")]
        [SerializeField] Material stainMaterial;
        [SerializeField, Min(.1f)] float stainLifetime = 1.35f;

        float expiresAt, stainStarted;
        Mesh stainMesh;
        MeshRenderer stainRenderer;
        MaterialPropertyBlock stainProperties;


        public void Burst(Transform survivorSurface = null)
        {
            bool survivorHit = survivorSurface != null;
            transform.position += transform.up * (survivorHit ? survivorSurfaceOffset : .015f);
            // The surface splash uses local simulation. Airborne droplets use world simulation.
            if (survivorHit) transform.SetParent(survivorSurface, true);
            float surfaceLife = survivorHit ? survivorSplashDuration : splashDuration;
            float airborneLife = survivorHit ? survivorDropletDuration : dropletDuration;
            Color tint = survivorHit ? survivorTint : liquidTint;
            expiresAt = Time.unscaledTime + Mathf.Max(airborneLife, surfaceLife) + .05f;
            if (!survivorHit && stainMaterial) ShowStain();
            surfaceSplash.Play(false);
            surfaceSplash.Emit(new ParticleSystem.EmitParams
            {
                position = Vector3.zero, velocity = Vector3.zero,
                startLifetime = surfaceLife, startSize = survivorHit ? survivorSplashSize : splashSize,
                startColor = tint
            }, 1);

            droplets.Play(false);
            int count = survivorHit ? survivorDropletCount : dropletCount;
            for (int i = 0; i < count; i++)
            {
                float angle = (i + Random.value) * (2f * Mathf.PI / count);
                Vector3 tangent = transform.right * Mathf.Cos(angle) + transform.forward * Mathf.Sin(angle);
                float spread = survivorHit ? survivorDropletSpread : 1f;
                Vector3 velocity = tangent * (Random.Range(.55f, 1.5f) * spread) +
                    transform.up * Random.Range(.55f, 1.2f);
                if (survivorHit && i % 3 == 0) velocity += Vector3.down * 1.2f;
                droplets.Emit(new ParticleSystem.EmitParams
                {
                    position = transform.position,
                    velocity = velocity,
                    startLifetime = airborneLife * Random.Range(.78f, 1f),
                    startSize = (survivorHit ? survivorDropletSize : dropletSize) * Random.Range(.7f, 1.25f),
                    startColor = tint
                }, 1);
            }
        }

        void ShowStain()
        {
            var host = new GameObject("Temporary acid stain");
            host.transform.SetParent(transform, false);
            host.transform.localPosition = Vector3.up * .007f;
            const int sides = 16;
            var vertices = new Vector3[1 + sides * 2];
            var colors = new Color[vertices.Length];
            var triangles = new int[sides * 9];
            colors[0] = Color.white;
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float radius = .28f + .05f * Mathf.Sin(i * 2.7f + .4f);
                int inner = 1 + i * 2;
                int outer = inner + 1;
                int next = 1 + (i + 1) % sides * 2;
                vertices[inner] = radial * (radius * .72f);
                vertices[outer] = radial * radius;
                colors[inner] = new Color(1f, 1f, 1f, .77f);
                colors[outer] = new Color(1f, 1f, 1f, 0f);
                int first = i * 9;
                triangles[first] = 0;
                triangles[first + 1] = next;
                triangles[first + 2] = inner;
                triangles[first + 3] = inner;
                triangles[first + 4] = next;
                triangles[first + 5] = outer;
                triangles[first + 6] = outer;
                triangles[first + 7] = next;
                triangles[first + 8] = next + 1;
            }

            stainMesh = new Mesh { name = "Acid stain footprint", vertices = vertices, colors = colors, triangles = triangles };
            host.AddComponent<MeshFilter>().sharedMesh = stainMesh;
            stainRenderer = host.AddComponent<MeshRenderer>();
            stainRenderer.sharedMaterial = stainMaterial;
            stainRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            stainRenderer.receiveShadows = false;
            stainProperties = new MaterialPropertyBlock();
            stainStarted = Time.unscaledTime;
            expiresAt = Mathf.Max(expiresAt, stainStarted + stainLifetime);
            FadeStain(0f);
        }

        void FadeStain(float elapsed)
        {
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.27f, stainLifetime, elapsed));
            stainProperties.SetColor("_BaseColor", new Color(.46f, .71f, .17f, .62f * fade));
            stainRenderer.SetPropertyBlock(stainProperties);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (expiresAt > 0f && now >= expiresAt) { Destroy(gameObject); return; }
            if (stainRenderer) FadeStain(now - stainStarted);
        }

        void OnDestroy()
        {
            if (stainMesh) Destroy(stainMesh);
        }
    }
}
