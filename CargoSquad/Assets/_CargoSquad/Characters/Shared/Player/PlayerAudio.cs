using CargoSquad.Cargo;
using CargoSquad.Combat;
using UnityEngine;

namespace CargoSquad.Player
{
    /// <summary>Audible feedback only. Never emits gameplay noise or owns movement.</summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAudio : MonoBehaviour
    {
        private PlayerAudioSettings settings;
        private PlayerController movement;
        private CharacterAbility ability;
        private Health health;
        private CargoInteractor carrier;
        private Rigidbody body;
        private CapsuleCollider capsule;
        private AudioSource steps, cargo, feedback, abilityVoice;
        private Vector3 previousPosition;
        private float distanceSinceStep;
        private int stepIndex;
        private float nextHurt, previousCooldown, chargeTravel;
        private bool deathPlayed, wasCharging;

        public int HurtsPlayed { get; private set; }
        public int DeathsPlayed { get; private set; }
        public int AbilityCuesPlayed { get; private set; }
        public int AbilityImpactsPlayed { get; private set; }

        private void Awake()
        {
            settings = Resources.Load<PlayerAudioSettings>("CargoSquadPlayerAudio");
            movement = GetComponent<PlayerController>();
            ability = GetComponent<CharacterAbility>();
            health = GetComponent<Health>();
            carrier = GetComponent<CargoInteractor>();
            body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            steps = CreateSource();
            cargo = CreateSource();
            feedback = CreateSource();
            abilityVoice = CreateSource();
            if (!GetComponent<CargoSquad.Missions.MissionSuccessAudio>())
                gameObject.AddComponent<CargoSquad.Missions.MissionSuccessAudio>();
        }

        private AudioSource CreateSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // Consistent local feedback under the top-down camera.
            source.volume = 1f;
            return source;
        }

        private void OnEnable()
        {
            previousPosition = body ? body.position : transform.position;
            distanceSinceStep = 0f;
            previousCooldown = ability ? ability.CooldownRemaining : 0f;
            wasCharging = false;
            if (health)
            {
                // HitReceived (not Damaged) keeps Health.HasDamageFeedback unchanged for every caller.
                health.HitReceived += OnHitReceived;
                health.Died += OnDied;
            }
            if (!carrier) return;
            carrier.CarriedCargoChanged += OnCarriedCargoChanged;
            carrier.CargoDropped += OnCargoDropped;
        }

        private void OnDisable()
        {
            if (health)
            {
                health.HitReceived -= OnHitReceived;
                health.Died -= OnDied;
            }
            if (feedback) feedback.Stop();
            if (abilityVoice) abilityVoice.Stop();
            if (carrier)
            {
                carrier.CarriedCargoChanged -= OnCarriedCargoChanged;
                carrier.CargoDropped -= OnCargoDropped;
            }
            if (steps) steps.Stop();
            if (cargo) cargo.Stop();
        }

        private void OnDestroy()
        {
            if (steps) Destroy(steps);
            if (cargo) Destroy(cargo);
            if (feedback) Destroy(feedback);
            if (abilityVoice) Destroy(abilityVoice);
        }

        private void OnHitReceived(Vector3? towardSource, bool powerful)
        {
            // The killing blow plays the death cue instead; bursts of hits in one window share one voice.
            if (!settings || health.IsDead || Time.unscaledTime < nextHurt || deathPlayed) return;
            nextHurt = Time.unscaledTime + settings.hurtInterval;
            if (Play(feedback, settings.hurt, settings.hurtVolume)) HurtsPlayed++;
        }

        private void OnDied()
        {
            if (deathPlayed || !settings) return;
            deathPlayed = true;
            steps.Stop();
            abilityVoice.Stop();
            if (Play(feedback, settings.death, settings.deathVolume)) DeathsPlayed++;
        }

        private void Update()
        {
            if (deathPlayed && health && !health.IsDead) deathPlayed = false; // Explicit revival only.
            if (!ability || !settings) return;
            // Existing abilities expose state, not events: a fresh cooldown is the activation moment.
            float cooldown = ability.CooldownRemaining;
            if (cooldown > previousCooldown + .5f && Time.timeScale > 0f)
            {
                var clip = ability.Kind == SurvivorKind.Heavy ? settings.heavyBash : ability.Kind == SurvivorKind.Medic ? settings.medicSecondWind :
                    ability.Kind == SurvivorKind.Scout ? settings.scoutReconScan : settings.navyOverdrive;
                if (Play(abilityVoice, clip, settings.abilityVolume)) AbilityCuesPlayed++;
            }
            previousCooldown = cooldown;
        }

        private void OnCarriedCargoChanged(CargoItem item)
        {
            // Null also means delivery/destruction; neither is a pickup or drop sound.
            if (item && settings) Play(cargo, settings.pickup, settings.cargoVolume);
        }

        private void OnCargoDropped(CargoItem item)
        {
            if (!settings) return;
            // CargoDropped fires after placement for both paths. Grip retains the slip flag
            // until the next pickup, even though CarriedCargo has already been cleared.
            bool slipped = carrier.Grip && carrier.Grip.SlipPending;
            Play(cargo, slipped ? settings.slip : settings.drop, settings.cargoVolume);
        }

        private static bool Play(AudioSource source, AudioClip clip, float volume)
        {
            if (!clip || !source) return false;
            source.clip = clip;
            source.volume = volume;
            source.Play(); // One voice per channel; rapid interactions cannot stack cargo impacts.
            return true;
        }

        private void TrackBash(float travelled)
        {
            bool charging = ability && ability.IsCharging;
            if (charging) chargeTravel += travelled;
            else if (wasCharging)
            {
                // A bash that stops clearly short of its full distance met a wall or target (the ability
                // zeroes its remaining distance on contact). Death, cargo and disable cancellations stay silent.
                bool cancelled = (health && health.IsDead) || (carrier && carrier.CarriedCargo) || !ability.isActiveAndEnabled;
                if (!cancelled && settings && chargeTravel < ability.ChargeDistance - .35f &&
                    Play(abilityVoice, settings.heavyBashImpact, settings.abilityVolume)) AbilityImpactsPlayed++;
                chargeTravel = 0f;
            }
            wasCharging = charging;
        }

        private void FixedUpdate()
        {
            Vector3 position = body.position;
            float travelled = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up).magnitude;
            previousPosition = position;
            TrackBash(travelled);
            bool active = settings && movement && movement.enabled && Time.timeScale > 0f &&
                (!health || !health.IsDead) && (!ability || !ability.IsCharging);
            // Measure resolved physics displacement, not requested velocity (e.g. walking into walls).
            // Ignore teleports and reset cadence on stopping, air time, menus, and death.
            if (!active || travelled < .001f || travelled > .5f || !IsGrounded())
            {
                distanceSinceStep = 0f;
                steps.Stop();
                return;
            }
            distanceSinceStep += travelled;
            if (distanceSinceStep < settings.metresPerStep || settings.footsteps.Length == 0) return;
            distanceSinceStep %= settings.metresPerStep;
            Play(steps, settings.footsteps[stepIndex++ % settings.footsteps.Length], settings.footstepVolume);
        }

        private bool IsGrounded()
        {
            Bounds bounds = capsule.bounds;
            Vector3 origin = new Vector3(bounds.center.x, bounds.min.y + .16f, bounds.center.z);
            foreach (var hit in Physics.SphereCastAll(origin, .06f, Vector3.down, .22f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.attachedRigidbody == body) continue;
                if (hit.normal.y > .55f) return true;
            }
            return false;
        }
    }
}
