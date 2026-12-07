using UnityEngine;

namespace CargoSquad.Player
{
    [CreateAssetMenu(menuName = "Cargo Squad/Player Audio Settings")]
    public sealed class PlayerAudioSettings : ScriptableObject
    {
        public AudioClip[] footsteps = new AudioClip[0];
        public AudioClip pickup, drop, slip;
        public AudioClip missionSuccess;
        [Range(0f, 1f)] public float missionSuccessVolume = .25f;
        [Range(0f, 1f)] public float footstepVolume = .22f;
        [Range(0f, 1f)] public float cargoVolume = .3f;
        [Min(.1f)] public float metresPerStep = 1.65f;

        [Header("Survivor feedback (presentation only; shared by every survivor)")]
        public AudioClip hurt;
        public AudioClip death;
        [Range(0f, 1f)] public float hurtVolume = .3f;
        [Range(0f, 1f)] public float deathVolume = .34f;
        [Tooltip("Minimum gap between hurt sounds, so overlapping hits in one burst play once.")]
        [Min(0f)] public float hurtInterval = .35f;

        [Header("Ability cues (existing abilities only)")]
        public AudioClip heavyBash;
        public AudioClip heavyBashImpact;
        public AudioClip medicSecondWind;
        public AudioClip scoutReconScan;
        public AudioClip navyOverdrive;
        [Range(0f, 1f)] public float abilityVolume = .3f;
    }
}
