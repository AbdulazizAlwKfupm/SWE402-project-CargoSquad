using UnityEngine;

namespace CargoSquad.Combat
{
    public sealed class TacticalShotgunFlash : MonoBehaviour
    {
        [SerializeField] ParticleSystem flash, sparks, smoke;
        [SerializeField, Min(.01f)] float flashSize = .18f;
        [SerializeField, Range(0f, 2f)] float particleIntensity = 1f;

        public void Burst(Vector3 forward)
        {
            if (particleIntensity <= 0f) return;
            Vector3 position = transform.position;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Emit(flash, position + forward * .045f, forward * 1.2f, flashSize, .083f,
                new Color(1f, .40f, .08f, .83f));
            Emit(flash, position + forward * .034f, forward * .75f, flashSize * .62f, .065f,
                new Color(1f, .95f, .65f));
            int count = Mathf.RoundToInt(4 * particleIntensity);
            for (int i = 0; i < count; i++)
            {
                Vector3 velocity = forward * Random.Range(1.9f, 3.2f) +
                    side * Random.Range(-.65f, .65f) + Vector3.up * Random.Range(-.25f, .65f);
                Emit(sparks, position, velocity, Random.Range(.018f, .029f),
                    Random.Range(.10f, .18f), new Color(1f, .54f, .13f));
            }
            Emit(smoke, position + forward * .03f, forward * .25f + Vector3.up * .43f,
                .13f, .34f, new Color(.47f, .46f, .45f, .31f * particleIntensity));
        }

        public enum ReviewStyle { Heavy, Scout, Navy, Medic }

        public void ConfigureReview(ReviewStyle style)
        {
            SetReviewLimit(flash, style == ReviewStyle.Heavy ? 4 : 3);
            SetReviewLimit(sparks, style == ReviewStyle.Heavy ? 10 : 8);
            SetReviewLimit(smoke, 3);
            if (style == ReviewStyle.Heavy)
                flash.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
        }

        static void SetReviewLimit(ParticleSystem system, int limit)
        {
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = limit;
            var emission = system.emission;
            emission.enabled = false;
            system.useAutoRandomSeed = false;
            system.randomSeed = 2599u;
        }

        public void ClearReview()
        {
            flash.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            smoke.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void BurstReview(ReviewStyle style, Vector3 forward)
        {
            Vector3 muzzle = transform.position;
            Vector3 side = transform.right;
            Vector3 up = transform.up;
            switch (style)
            {
                case ReviewStyle.Heavy:
                    // Keep the broad flash sprite entirely beyond the barrel, with sparks starting at the bore.
                    EmitReview(flash, muzzle + forward * .145f, forward * .9f, .23f, .085f,
                        new Color(1f, .43f, .10f, .92f));
                    EmitReview(flash, muzzle + forward * .10f, forward * .55f, .14f, .063f, new Color(1f, .88f, .43f));
                    for (int i = -2; i <= 2; i++)
                        EmitReview(sparks, muzzle, forward * (2.2f + .24f * Mathf.Abs(i)) +
                            side * (.64f * i) + up * (.16f * (i + 2)), .026f, .14f, new Color(1f, .59f, .16f));
                    EmitReview(smoke, muzzle + forward * .09f, forward * .42f + up * .38f, .16f, .28f, new Color(.52f, .50f, .47f, .35f));
                    break;
                case ReviewStyle.Scout:
                    EmitReview(flash, muzzle, forward * .30f, .074f, .051f, new Color(.78f, .84f, .90f, .74f));
                    EmitReview(smoke, muzzle, forward * .19f + up * .26f, .087f, .17f, new Color(.59f, .62f, .64f, .21f));
                    break;
                case ReviewStyle.Navy:
                    EmitReview(flash, muzzle, forward * 1.75f, .124f, .057f, new Color(1f, .67f, .19f, .97f));
                    EmitReview(sparks, muzzle, forward * 3.0f + side * .36f, .023f, .082f, new Color(1f, .85f, .38f));
                    EmitReview(sparks, muzzle, forward * 2.8f - side * .42f, .020f, .073f, new Color(1f, .53f, .16f));
                    break;
                case ReviewStyle.Medic:
                    // Cyan filaments fan away from the electrodes, with no combustion flash or smoke.
                    EmitReview(sparks, muzzle, forward * 2.4f + side * 1.25f, .027f, .092f, new Color(.19f, .89f, 1f));
                    EmitReview(sparks, muzzle, forward * 2.8f - side * .85f + up * .36f, .024f, .074f, new Color(.40f, 1f, 1f));
                    EmitReview(sparks, muzzle, forward * 2.0f - up * .92f, .021f, .085f, new Color(.13f, .68f, 1f));
                    break;
            }
        }

        static void EmitReview(ParticleSystem system, Vector3 position, Vector3 velocity,
            float size, float lifetime, Color color)
        {
            if (system.particleCount < system.main.maxParticles)
                Emit(system, position, velocity, size, lifetime, color);
        }

        static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity,
            float size, float lifetime, Color color)
        {
            if (!system.isPlaying) system.Play(false);
            var particle = new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size,
                startLifetime = lifetime, startColor = color
            };
            system.Emit(particle, 1);
        }
    }
}
