using System;
using UnityEngine;

namespace CargoSquad.Maps
{
    /// <summary>Mix and clips for the seeded industrial map's environment audio. Loaded from Resources.</summary>
    [CreateAssetMenu(menuName = "Cargo Squad/Industrial Soundscape Settings")]
    public sealed class IndustrialSoundscapeSettings : ScriptableObject
    {
        public const string ResourceKey = "IndustrialSoundscape";

        [Serializable]
        public sealed class ModuleEmitter
        {
            [Tooltip("EnvironmentModule stable catalogue ID that receives this local emitter.")]
            public string moduleId;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = .3f;
            [Tooltip("Emitter position in the module's local space, so it follows seeded placement.")]
            public Vector3 localOffset = new Vector3(0f, 1.5f, 0f);
            [Min(0f)] public float minDistance = 1.2f;
            [Min(1f)] public float maxDistance = 4.5f;
        }

        [Header("Retired outdoor bed — never played at runtime")]
        public AudioClip ambienceBed;
        [Range(0f, 1f)] public float bedVolume = 0f;

        [Header("Mission phases (multipliers applied to every bed and machinery emitter)")]
        [Range(0f, 1f), Tooltip("Legacy field; environmental playback is silent during selection.")]
        public float selectionLevel = .55f;
        [Range(0f, 1f), Tooltip("Mission result pause: ducked so the report and success cue stay clear.")]
        public float resultLevel = .35f;
        [Min(.05f)] public float phaseFadeSeconds = 1.5f;

        [Header("Helicopter (3D loop on the HelicopterVisual module)")]
        public string helicopterModuleId = "industrial.helicopter.v1";
        public AudioClip helicopterLoop;
        [Range(0f, 1f)] public float helicopterVolume = .3f;
        public Vector3 helicopterLocalOffset = new Vector3(0f, 2.5f, 0f);
        [Min(0f)] public float helicopterMinDistance = 8f;
        [Min(1f)] public float helicopterMaxDistance = 12f;
        [Min(.05f)] public float helicopterFadeInSeconds = 3f;
        [Min(.05f)] public float helicopterFadeOutSeconds = 2f;

        [Header("Local machinery emitters")]
        public ModuleEmitter[] machinery = Array.Empty<ModuleEmitter>();
    }
}
