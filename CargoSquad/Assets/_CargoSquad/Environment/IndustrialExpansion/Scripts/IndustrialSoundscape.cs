using System.Collections.Generic;
using CargoSquad.Missions;
using CargoSquad.UI;
using UnityEngine;

namespace CargoSquad.Maps
{
    public enum SoundscapePhase { Selection, Active, Result }

    /// <summary>
    /// Presentation-only local environment audio for the seeded industrial mission. After
    /// SeededMapGenerator has placed the modules, attaches one helicopter loop and the local machinery emitters as
    /// children of matching EnvironmentModule instances (by stable catalogue ID, never by scene-object name), so
    /// they follow seeded placement. The phase only reads CharacterSelection and CargoExtraction; nothing here
    /// changes gameplay, emits GameplayNoise or affects detection. Everything lives in the mission scene, so a
    /// restart or redeployment rebuilds exactly one set.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IndustrialSoundscape : MonoBehaviour
    {
        [SerializeField] IndustrialSoundscapeSettings settings;

        readonly List<IndustrialLoopEmitter> emitters = new List<IndustrialLoopEmitter>();
        CargoExtraction mission;
        CharacterSelection selection;
        bool built;

        public IndustrialSoundscapeSettings Settings => settings;
        public IReadOnlyList<IndustrialLoopEmitter> Emitters => emitters;
        // Kept as a read-only compatibility query: a global bed is never created.
        public IndustrialLoopEmitter Bed => null;
        public Transform ListenerFocus { get; private set; }
        public Transform ListenerTransform { get; private set; }
        public IndustrialLoopEmitter Helicopter { get; private set; }
        public SoundscapePhase Phase
        {
            get
            {
                if (mission && mission.Result.Outcome != MissionOutcome.None) return SoundscapePhase.Result;
                if (selection && !selection.HasStarted) return SoundscapePhase.Selection;
                return SoundscapePhase.Active;
            }
        }

        void Awake()
        {
            if (!settings) settings = Resources.Load<IndustrialSoundscapeSettings>(IndustrialSoundscapeSettings.ResourceKey);
            foreach (var other in FindObjectsByType<IndustrialSoundscape>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (other != this && other.gameObject.scene == gameObject.scene)
                {
                    Debug.LogWarning("Only one IndustrialSoundscape is used per mission scene; this duplicate is disabled.", this);
                    enabled = false;
                    return;
                }
        }

        // Start runs after every Awake, so SeededMapGenerator (-500) has already placed the modules.
        void Start()
        {
            if (!enabled) return;
            mission = FindFirstObjectByType<CargoExtraction>();
            selection = FindFirstObjectByType<CharacterSelection>();
            var survivor = FindFirstObjectByType<CargoSquad.Cargo.CargoInteractor>();
            var listener = FindFirstObjectByType<AudioListener>();
            ListenerFocus = survivor ? survivor.transform : null;
            ListenerTransform = listener ? listener.transform : null;
            Build();
        }

        public void Build()
        {
            if (built || !settings) return;
            built = true;
            // No global or non-spatial environment voice exists, even if an older settings asset still references a bed.
            foreach (var module in FindObjectsByType<EnvironmentModule>(FindObjectsSortMode.InstanceID))
            {
                if (module.gameObject.scene != gameObject.scene) continue;
                if (module.ModuleId == settings.helicopterModuleId && !Helicopter)
                    Helicopter = Create(module.transform, "Helicopter Rotor Audio", IndustrialLoopEmitter.Role.Helicopter,
                        module.ModuleId, settings.helicopterLoop, settings.helicopterVolume, 1f,
                        settings.helicopterMinDistance, settings.helicopterMaxDistance, settings.helicopterLocalOffset);
                foreach (var entry in settings.machinery)
                    if (entry != null && entry.moduleId == module.ModuleId)
                        Create(module.transform, "Machinery Audio (" + entry.moduleId + ")", IndustrialLoopEmitter.Role.Machinery,
                            entry.moduleId, entry.clip, entry.volume, 1f, entry.minDistance, entry.maxDistance, entry.localOffset);
            }
        }

        IndustrialLoopEmitter Create(Transform parent, string label, IndustrialLoopEmitter.Role role, string moduleId,
            AudioClip clip, float volume, float spatialBlend, float minDistance, float maxDistance, Vector3 localOffset)
        {
            if (!clip) return null;
            // A module never receives the same role twice, even if Build were invoked again.
            foreach (var existing in parent.GetComponentsInChildren<IndustrialLoopEmitter>(true))
                if (existing.Kind == role && existing.ModuleId == moduleId && existing.transform.parent == parent) return existing;
            var host = new GameObject(label);
            host.transform.SetParent(parent, false);
            host.transform.localPosition = localOffset;
            var emitter = host.AddComponent<IndustrialLoopEmitter>();
            emitter.Initialize(this, role, moduleId, clip, volume, spatialBlend, minDistance, maxDistance);
            emitters.Add(emitter);
            return emitter;
        }

        public float TargetLevel(IndustrialLoopEmitter.Role role)
        {
            if (!enabled || !settings || role == IndustrialLoopEmitter.Role.Bed) return 0f;
            return Phase == SoundscapePhase.Active ? 1f : 0f;
        }

        public float FadeSeconds(IndustrialLoopEmitter.Role role, bool fadingDown)
        {
            if (!settings) return 1f;
            if (role == IndustrialLoopEmitter.Role.Helicopter)
                return fadingDown ? settings.helicopterFadeOutSeconds : settings.helicopterFadeInSeconds;
            return settings.phaseFadeSeconds;
        }

        void OnDestroy()
        {
            // Module children are destroyed with the scene; remove any that would outlive an early teardown.
            foreach (var emitter in emitters)
                if (emitter && emitter.transform.parent != transform) Destroy(emitter.gameObject);
            emitters.Clear();
        }

#if UNITY_EDITOR
        public void Configure(IndustrialSoundscapeSettings asset) => settings = asset;
#endif
    }
}
