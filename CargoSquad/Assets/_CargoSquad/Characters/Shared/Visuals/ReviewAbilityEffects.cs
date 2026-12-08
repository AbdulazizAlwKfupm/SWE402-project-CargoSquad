using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.Visuals
{
    // Only the pixel-art review prefabs opt in. Existing ability controllers supply the timing.
    [DisallowMultipleComponent]
    public sealed class ReviewAbilityEffects : MonoBehaviour
    {
        enum Cue { None, Scan, BashEnd, AmmoStart, AmmoEnd }

        [SerializeField] Material lineMaterial;
        [SerializeField] Material bashDustMaterial;

        static readonly Color Gold = new Color(1f, .69f, .20f);
        static readonly Color Amber = new Color(1f, .53f, .22f);
        static readonly Color Cyan = new Color(.28f, .79f, 1f);
        const int ArcSegments = 16;
        readonly LineRenderer[] lines = new LineRenderer[9];
        ParticleSystem dust, restoreMotes;
        Cue cue;
        Transform weaponAnchor;
        Vector3 origin, heading, trailStart, trailFront;
        float startedAt, duration, bashStartedAt;
        bool bashing;

        public void Scan() => StartCue(Cue.Scan, .68f);
        public void Restore()
        {
            if (!isActiveAndEnabled || !lineMaterial) return;
            EmitRestoreMotes();
        }

        public void Ammo(Transform muzzle, bool starting)
        {
            StartCue(starting ? Cue.AmmoStart : Cue.AmmoEnd, starting ? .34f : .26f);
            weaponAnchor = muzzle;
        }

        void StartCue(Cue next, float length, bool keepTrail = false)
        {
            if (!isActiveAndEnabled || !lineMaterial) return;
            if (!keepTrail) HideLines();
            cue = next;
            startedAt = Time.time;
            duration = length;
        }

        public void ObserveBash(bool charging, bool eligible)
        {
            if (!isActiveAndEnabled || !lineMaterial) return;
            if (!eligible)
            {
                Clear();
                return;
            }

            if (charging)
            {
                if (!bashing)
                {
                    cue = Cue.None;
                    HideLines();
                    trailStart = transform.position;
                    trailFront = trailStart;
                    bashStartedAt = Time.time;
                    heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                    bashing = true;
                }
                trailFront = Vector3.Lerp(trailFront, transform.position, 1f - Mathf.Exp(-38f * Time.deltaTime));
                float ease = Mathf.SmoothStep(.22f, 1f, (Time.time - bashStartedAt) / .10f);
                DrawBashTrail(ease);
            }
            else if (bashing)
            {
                bashing = false;
                StartCue(Cue.BashEnd, .38f, true);
                origin = transform.position + heading * .41f + Vector3.up * .11f;
                EmitBashDust();
            }
        }

        void DrawBashTrail(float opacity)
        {
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            Vector3 foot = trailFront + Vector3.up * .13f;
            float length = Mathf.Clamp(Vector3.Distance(trailStart, trailFront), .15f, 1.05f);
            for (int i = 0; i < 4; i++)
            {
                float flank = i < 2 ? -1f : 1f;
                float offset = i % 2 == 0 ? .24f : .37f;
                Vector3 nose = foot + side * (flank * offset);
                Stroke(i, nose - heading * (.12f + length) + side * (flank * .09f), nose + heading * .29f,
                    Amber, (i % 2 == 0 ? .82f : .40f) * opacity, i % 2 == 0 ? .052f : .026f);
                Color tail = lines[i].startColor;
                tail.a *= .12f;
                lines[i].startColor = tail;
            }
        }

        void EmitBashDust()
        {
            if (!bashDustMaterial) return;
            if (!dust)
            {
                var host = new GameObject("Bash dust pool");
                host.SetActive(false);
                host.transform.SetParent(transform, false);
                dust = host.AddComponent<ParticleSystem>();
                dust.useAutoRandomSeed = false;
                dust.randomSeed = 6913u;
                var main = dust.main;
                main.playOnAwake = false;
                main.loop = false;
                main.maxParticles = 12;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = dust.emission;
                emission.enabled = false;
                var shape = dust.shape;
                shape.enabled = false;
                var fade = dust.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                var renderer = dust.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = bashDustMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                host.SetActive(true);
            }
            dust.Play(false);
            Vector3 side = Vector3.Cross(Vector3.up, heading);
            for (int i = -2; i <= 2; i++)
                dust.Emit(new ParticleSystem.EmitParams
                {
                    position = origin + side * (i * .08f),
                    velocity = heading * .58f + side * (i * .37f) + Vector3.up * .31f,
                    startColor = new Color(.73f, .58f, .42f, .65f),
                    startSize = .20f,
                    startLifetime = .34f
                }, 1);
        }

        void EmitRestoreMotes()
        {
            if (!restoreMotes)
            {
                var host = new GameObject("Stamina energy motes");
                host.SetActive(false);
                host.transform.SetParent(transform, false);
                restoreMotes = host.AddComponent<ParticleSystem>();
                restoreMotes.useAutoRandomSeed = false;
                restoreMotes.randomSeed = 5379u;
                var main = restoreMotes.main;
                main.playOnAwake = false;
                main.loop = false;
                main.maxParticles = 6;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = restoreMotes.emission;
                emission.enabled = false;
                var shape = restoreMotes.shape;
                shape.enabled = false;
                var fade = restoreMotes.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(.20f, 0f), new GradientAlphaKey(1f, .22f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                var renderer = restoreMotes.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = lineMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                host.SetActive(true);
            }

            restoreMotes.Play(false);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 2.4f;
                Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                restoreMotes.Emit(new ParticleSystem.EmitParams
                {
                    position = transform.position + side * (.43f + .045f * i) + Vector3.up * (.34f + .12f * i),
                    velocity = side * .11f + Vector3.up * (.42f + .07f * i),
                    startColor = new Color(.27f, .88f, .78f, .60f),
                    startSize = .043f + .004f * (i % 3),
                    startLifetime = .44f + .045f * i
                }, 1);
            }
        }

        void LateUpdate()
        {
            if (cue == Cue.None) return;
            float progress = (Time.time - startedAt) / duration;
            if (progress >= 1f)
            {
                cue = Cue.None;
                HideLines();
                return;
            }

            float fade = 1f - Mathf.SmoothStep(0f, 1f, progress);
            float expansion = 1f - (1f - progress) * (1f - progress);
            Vector3 ground = transform.position + Vector3.up * .075f;
            switch (cue)
            {
                case Cue.Scan:
                    for (int i = 0; i < 4; i++)
                        Arc(i, ground, Vector3.right, Vector3.forward, Mathf.Lerp(.41f, 2.45f, expansion),
                            i * 90f + 10f, 70f, Gold, fade * .92f, .044f);
                    Arc(4, ground, Vector3.right, Vector3.forward, Mathf.Lerp(.28f, 2.02f, expansion),
                        0f, 360f, Gold, fade * .38f, .020f);
                    break;
                case Cue.BashEnd:
                    float trailFade = 1f - Mathf.SmoothStep(0f, 1f, progress / .28f);
                    if (trailFade > 0f) DrawBashTrail(trailFade);
                    else
                        for (int i = 0; i < 4; i++)
                            if (lines[i]) lines[i].enabled = false;
                    Vector3 side = Vector3.Cross(Vector3.up, heading);
                    float impactAlpha = Mathf.SmoothStep(.18f, 1f, progress / .15f) * fade;
                    for (int i = 0; i < 5; i++)
                    {
                        Vector3 ray = (heading + side * ((i - 2) * .56f) + Vector3.up * (.14f + i * .07f)).normalized;
                        Stroke(i + 4, origin + ray * (.12f + expansion * .26f), origin + ray * (.30f + expansion * .68f),
                            Amber, impactAlpha * .92f, .047f);
                    }
                    break;
                case Cue.AmmoStart:
                case Cue.AmmoEnd:
                    if (!weaponAnchor) { Clear(); return; }
                    bool starting = cue == Cue.AmmoStart;
                    Vector3 barrel = weaponAnchor.position - weaponAnchor.forward * .17f;
                    float radius = starting ? Mathf.Lerp(.06f, .18f, expansion) : Mathf.Lerp(.13f, .04f, expansion);
                    Arc(0, barrel, weaponAnchor.right, weaponAnchor.up, radius,
                        0f, 360f, Cyan, fade * .65f, .022f);
                    Arc(1, barrel - weaponAnchor.forward * .12f, weaponAnchor.right, weaponAnchor.up, radius * .72f,
                        25f, 300f, Cyan, fade * .44f, .019f);
                    break;
            }
        }

        LineRenderer Line(int index, int count, Color tint, float opacity, float width)
        {
            var line = lines[index];
            if (!line)
            {
                var host = new GameObject("Ability stroke " + (index + 1));
                host.transform.SetParent(transform, false);
                line = lines[index] = host.AddComponent<LineRenderer>();
                line.sharedMaterial = lineMaterial;
                line.useWorldSpace = true;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            line.enabled = true;
            line.positionCount = count;
            line.widthMultiplier = width;
            tint.a = opacity;
            line.startColor = line.endColor = tint;
            return line;
        }

        void Stroke(int index, Vector3 start, Vector3 end, Color color, float opacity, float width)
        {
            var line = Line(index, 2, color, opacity, width);
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        void Arc(int index, Vector3 center, Vector3 right, Vector3 up, float radius, float from, float sweep,
            Color color, float opacity, float width)
        {
            var line = Line(index, ArcSegments + 1, color, opacity, width);
            for (int i = 0; i <= ArcSegments; i++)
            {
                float angle = (from + sweep * i / ArcSegments) * Mathf.Deg2Rad;
                line.SetPosition(i, center + radius * (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)));
            }
        }

        void HideLines()
        {
            foreach (var line in lines)
                if (line) line.enabled = false;
        }

        public void Clear()
        {
            cue = Cue.None;
            bashing = false;
            weaponAnchor = null;
            HideLines();
            if (dust) dust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (restoreMotes) restoreMotes.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void OnDisable() => Clear();
    }
}
