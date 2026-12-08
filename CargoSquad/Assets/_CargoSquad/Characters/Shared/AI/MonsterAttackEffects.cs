using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.AI
{
    [DisallowMultipleComponent]
    public sealed class MonsterAttackEffects : MonoBehaviour
    {
        [SerializeField] Material slashMaterial;
        [SerializeField] Material dropletMaterial;
        [SerializeField] Transform mouth;

        MutatedWolfAI wolf;
        ArmoredCreatureAI armored;
        AcidSpitterAI spitter;
        PlayerController wolfTarget;
        Health pendingBiteTarget;
        Transform jaw, wolfRig;
        CapsuleCollider wolfTargetCapsule;
        Vector3 wolfRigRest;
        float biteRecession;
        bool confirmedBite;
        ParticleSystem droplets;
        readonly LineRenderer[] slashes = new LineRenderer[3];
        Vector3 origin, forward;
        Vector3 expectedSource;
        float slashStarted, slashLifetime;
        int biteFrame;
        bool sweeping;

        void Awake()
        {
            wolf = GetComponent<MutatedWolfAI>();
            armored = GetComponent<ArmoredCreatureAI>();
            spitter = GetComponent<AcidSpitterAI>();
            if (!wolf) return;
            wolfTarget = FindFirstObjectByType<PlayerController>();
            if (wolfTarget) wolfTargetCapsule = wolfTarget.GetComponent<CapsuleCollider>();
            var animator = GetComponentInChildren<Animator>();
            if (animator && animator.transform != transform)
            {
                wolfRig = animator.transform;
                wolfRigRest = wolfRig.localPosition;
            }
            foreach (var bone in GetComponentsInChildren<Transform>(true))
                if (bone.name == "Jaw") { jaw = bone; break; }
        }

        void OnEnable()
        {
            if (wolf) wolf.BiteContact += ArmBite;
            if (armored) armored.SwipeContact += Swipe;
            if (spitter) spitter.SpitLaunched += MouthBurst;
        }

        void OnDisable()
        {
            if (wolf) wolf.BiteContact -= ArmBite;
            if (armored) armored.SwipeContact -= Swipe;
            if (spitter) spitter.SpitLaunched -= MouthBurst;
            DisarmBite();
            confirmedBite = false;
            if (wolfRig) wolfRig.localPosition = wolfRigRest;
            biteRecession = 0f;
            DisableSlashes();
            if (droplets) droplets.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void ArmBite()
        {
            DisarmBite();
            if (!wolfTarget || !wolfTarget.TryGetComponent(out pendingBiteTarget)) return;
            expectedSource = transform.position - wolfTarget.transform.position;
            biteFrame = Time.frameCount;
            // BiteContact is an impact-frame cue even on a miss. The synchronous damage
            // event confirms that this wolf actually reached the survivor.
            pendingBiteTarget.HitReceived += ConfirmBite;
        }

        void DisarmBite()
        {
            if (pendingBiteTarget) pendingBiteTarget.HitReceived -= ConfirmBite;
            pendingBiteTarget = null;
        }

        void ConfirmBite(Vector3? towardSource, bool powerful)
        {
            if (biteFrame != Time.frameCount || !towardSource.HasValue ||
                (towardSource.Value - expectedSource).sqrMagnitude > .000001f) return;
            DisarmBite();
            confirmedBite = true;
        }

        void UpdateBiteSpacing()
        {
            if (!wolfRig || !jaw || !wolfTargetCapsule) return;
            // Move only the rendered model. Keep the agent, body collider and damage reach in place.
            wolfRig.localPosition = wolfRigRest;
            float desired = 0f;
            bool biting = wolf.State == WolfState.Attack;
            Vector3 axis = transform.forward;
            if (biting)
            {
                Vector3 center = wolfTargetCapsule.bounds.center;
                Vector3 bearing = Vector3.ProjectOnPlane(center - transform.position, Vector3.up);
                if (bearing.sqrMagnitude > .001f)
                {
                    axis = bearing.normalized;
                    if (wolfTargetCapsule.Raycast(new Ray(center - axis * 2f, axis), out var near, 2.1f))
                        desired = Mathf.Clamp(Vector3.Dot(jaw.position - near.point, axis) + .20f, 0f, 1.10f);
                }
            }
            biteRecession = Mathf.Lerp(biteRecession, desired, 1f - Mathf.Exp(-32f * Time.deltaTime));
            if (confirmedBite) biteRecession = Mathf.Max(biteRecession, desired);
            wolfRig.localPosition = wolfRigRest - wolfRig.parent.InverseTransformVector(axis * biteRecession);
        }

        void PlayConfirmedBite()
        {
            confirmedBite = false;
            Vector3 from = jaw ? jaw.position : transform.position + Vector3.up * .68f + transform.forward * .48f;
            if (!wolfTarget) return;
            if (wolfTargetCapsule)
                origin = wolfTargetCapsule.ClosestPoint(from);
            else origin = wolfTarget.transform.position;
            forward = Vector3.ProjectOnPlane(-expectedSource, Vector3.up).normalized;
            if (forward.sqrMagnitude < .001f) forward = transform.forward;
            sweeping = false;
            slashStarted = Time.time;
            slashLifetime = .31f;
            if (dropletMaterial)
                BurstDroplets("Infected bite flecks", origin - forward * .035f, -forward, 5,
                    new Color(.27f, .055f, .074f, .88f), .049f, .28f);
        }

        void Swipe()
        {
            sweeping = true;
            forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            origin = transform.position + Vector3.up * .88f;
            slashStarted = Time.time;
            slashLifetime = .26f;
        }

        void MouthBurst()
        {
            if (!mouth || !dropletMaterial) return;
            BurstDroplets("Acid mouth droplets", mouth.position, transform.forward, 5,
                new Color(.70f, .94f, .30f, .76f), .047f, .23f);
        }

        void LateUpdate()
        {
            DisarmBite();
            if (wolf) UpdateBiteSpacing();
            if (confirmedBite) PlayConfirmedBite();
            if (!slashMaterial || slashLifetime <= 0f) return;
            float progress = (Time.time - slashStarted) / slashLifetime;
            if (progress >= 1f)
            {
                DisableSlashes();
                return;
            }
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, sweeping ? progress : Mathf.InverseLerp(.12f, 1f, progress));
            int count = sweeping ? 2 : 3;
            for (int index = 0; index < count; index++)
            {
                var line = GetSlash(index);
                float alpha = fade * (index == 0 ? .86f : .51f);
                var tint = sweeping ? new Color(.95f, .40f, .15f, alpha) : new Color(1f, .19f, .30f, alpha);
                line.startColor = new Color(tint.r, tint.g, tint.b, tint.a * .22f);
                line.endColor = tint;
                line.widthMultiplier = sweeping ? (index == 0 ? .19f : .080f) : (index == 0 ? .102f : .058f);
                for (int i = 0; i < line.positionCount; i++)
                {
                    float t = i / (float)(line.positionCount - 1);
                    if (sweeping)
                    {
                        float angle = Mathf.Lerp(-82f, 18f, progress) + Mathf.Lerp(0f, 105f, t);
                        Vector3 radial = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                        line.SetPosition(i, origin + radial * (index == 0 ? 1.43f : 1.26f) +
                            Vector3.up * (.19f * (1f - t) - .12f * index));
                    }
                    else
                    {
                        float offset = index - 1f;
                        Vector3 point = origin + side * (Mathf.Lerp(-.23f, .25f, t) + .11f * offset) +
                            Vector3.up * Mathf.Lerp(.50f, -.09f, t) + forward * (Mathf.Sin(t * Mathf.PI) * .10f - .045f);
                        line.SetPosition(i, point + side * (offset * progress * .08f));
                    }
                }
            }
        }

        LineRenderer GetSlash(int index)
        {
            var line = slashes[index];
            if (!line)
            {
                var host = new GameObject(sweeping ? $"Heavy swipe arc {index}" : $"Confirmed bite slash {index}");
                host.transform.SetParent(transform, false);
                line = slashes[index] = host.AddComponent<LineRenderer>();
                line.sharedMaterial = slashMaterial;
                line.useWorldSpace = true;
                line.positionCount = sweeping ? 15 : 5;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(.38f, .80f),
                    new Keyframe(.73f, 1f), new Keyframe(1f, 0f));
            }
            line.enabled = true;
            return line;
        }

        void DisableSlashes()
        {
            slashLifetime = 0f;
            foreach (var line in slashes)
                if (line) line.enabled = false;
        }

        void BurstDroplets(string label, Vector3 position, Vector3 axis, int count, Color color, float size, float life)
        {
            if (!droplets)
            {
                var host = new GameObject(label);
                host.SetActive(false);
                host.transform.SetParent(transform, false);
                droplets = host.AddComponent<ParticleSystem>();
                droplets.useAutoRandomSeed = false;
                droplets.randomSeed = 1729;
                var main = droplets.main;
                main.playOnAwake = false;
                main.loop = false;
                main.maxParticles = 12;
                main.gravityModifier = .85f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = droplets.emission;
                emission.enabled = false;
                var shape = droplets.shape;
                shape.enabled = false;
                var fade = droplets.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;
                var renderer = host.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = dropletMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                host.SetActive(true);
            }
            droplets.Play(false);
            Vector3 side = Vector3.Cross(Vector3.up, axis);
            for (int i = 0; i < count && droplets.particleCount < droplets.main.maxParticles; i++)
                droplets.Emit(new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = axis * (1.02f + .14f * i) + side * (.37f * (i - 2f)) +
                        Vector3.up * (.46f + .22f * (i % 3)),
                    startSize = size * (.8f + .15f * (i % 3)),
                    startLifetime = life * (.83f + .05f * i),
                    startColor = color
                }, 1);
        }
    }
}
