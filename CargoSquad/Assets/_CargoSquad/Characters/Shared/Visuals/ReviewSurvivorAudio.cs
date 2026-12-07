using CargoSquad.Player;
using UnityEngine;

namespace CargoSquad.Visuals
{
    /// <summary>
    /// Presentation-only audio for the Scout and Navy review drivers: footsteps from the survivor's real
    /// displacement, the shared hurt/death cues when those reactions are shown, and each review's existing
    /// ability. It never emits gameplay noise or changes movement, ammunition or timing.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ScoutReconPreview))]
    public sealed class ReviewSurvivorAudio : MonoBehaviour
    {
        PlayerAudioSettings settings;
        ScoutReconPreview preview;
        ScoutReconVisual visual;
        ScoutCargoScanner scanner;
        NavySoldierReviewInput navy;
        AudioSource steps, feedback, abilityVoice;
        Vector3 previousPosition;
        float distanceSinceStep, nextHurt;
        int stepIndex;
        bool abilityWasActive, deathPlayed;

        public int StepsPlayed { get; private set; }
        public int HurtsPlayed { get; private set; }
        public int DeathsPlayed { get; private set; }
        public int AbilityCuesPlayed { get; private set; }

        public static ReviewSurvivorAudio Ensure(GameObject host)
        {
            var existing = host.GetComponent<ReviewSurvivorAudio>();
            return existing ? existing : host.AddComponent<ReviewSurvivorAudio>();
        }

        void Awake()
        {
            settings = Resources.Load<PlayerAudioSettings>("CargoSquadPlayerAudio");
            preview = GetComponent<ScoutReconPreview>();
            visual = preview.Scout;
            scanner = GetComponent<ScoutCargoScanner>();
            navy = GetComponent<NavySoldierReviewInput>();
            steps = CreateSource();
            feedback = CreateSource();
            abilityVoice = CreateSource();
        }

        AudioSource CreateSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        void OnEnable()
        {
            if (visual)
            {
                previousPosition = visual.transform.position;
                visual.HitPresented += OnHit;
                visual.DeathPresented += OnDeath;
            }
            abilityWasActive = AbilityActive;
        }

        void OnDisable()
        {
            if (visual)
            {
                visual.HitPresented -= OnHit;
                visual.DeathPresented -= OnDeath;
            }
            if (steps) steps.Stop();
            if (feedback) feedback.Stop();
            if (abilityVoice) abilityVoice.Stop();
        }

        bool AbilityActive => (scanner && scanner.Active) || (navy && navy.Unlimited);

        void OnHit()
        {
            if (!settings || Time.unscaledTime < nextHurt) return;
            nextHurt = Time.unscaledTime + settings.hurtInterval;
            if (Play(feedback, settings.hurt, settings.hurtVolume)) HurtsPlayed++;
        }

        void OnDeath()
        {
            if (deathPlayed || !settings) return;
            deathPlayed = true;
            steps.Stop();
            if (Play(feedback, settings.death, settings.deathVolume)) DeathsPlayed++;
        }

        void Update()
        {
            if (!visual || !settings) return;
            if (deathPlayed && visual.CanTravel) deathPlayed = false; // review reset revives the pose
            bool active = AbilityActive;
            if (active && !abilityWasActive)
            {
                var clip = navy ? settings.navyOverdrive : settings.scoutReconScan;
                if (Play(abilityVoice, clip, settings.abilityVolume)) AbilityCuesPlayed++;
            }
            abilityWasActive = active;

            Vector3 position = visual.transform.position;
            float travelled = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up).magnitude;
            previousPosition = position;
            // Resets (teleports), stops, transfers, death and pauses restart the cadence.
            if (Time.timeScale <= 0f || !visual.CanTravel || travelled < .00001f || travelled > .5f ||
                settings.footsteps.Length == 0)
            {
                distanceSinceStep = 0f;
                return;
            }
            distanceSinceStep += travelled;
            if (distanceSinceStep < settings.metresPerStep) return;
            distanceSinceStep %= settings.metresPerStep;
            if (Play(steps, settings.footsteps[stepIndex++ % settings.footsteps.Length], settings.footstepVolume))
                StepsPlayed++;
        }

        static bool Play(AudioSource source, AudioClip clip, float volume)
        {
            if (!clip || !source) return false;
            source.clip = clip;
            source.volume = volume;
            source.Play();
            return true;
        }
    }
}
