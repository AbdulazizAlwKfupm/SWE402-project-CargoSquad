using System;
using UnityEngine;

namespace CargoSquad.Maps
{
    /// <summary>A short-range 3D presentation voice. The invisible voice projects the emitter-to-survivor displacement
    /// around the existing camera listener, so environmental ranges use survivor distance without moving the listener
    /// or changing attenuation of any weapon, survivor, cargo or enemy sound. No GameplayNoise is emitted.</summary>
    [DefaultExecutionOrder(12000), DisallowMultipleComponent]
    public sealed class IndustrialLoopEmitter : MonoBehaviour
    {
        public enum Role { Bed, Helicopter, Machinery }
        IndustrialSoundscape owner;
        AudioSource source;
        float baseVolume, level;
        public Role Kind { get; private set; }
        public AudioSource Source => source;
        public float Level => level;
        public string ModuleId { get; private set; }
        public float SurvivorDistance { get; private set; } = float.PositiveInfinity;

        public void Initialize(IndustrialSoundscape soundscape, Role role, string moduleId, AudioClip clip, float volume,
            float spatialBlend, float minDistance, float maxDistance)
        {
            if (role == Role.Bed || spatialBlend != 1f)
                throw new InvalidOperationException("Environmental loops must be local 3D sources; global ambience is disabled.");
            owner = soundscape; Kind = role; ModuleId = moduleId; baseVolume = volume;
            var voice = new GameObject("Local Spatial Voice"); voice.transform.SetParent(transform, false);
            source = voice.AddComponent<AudioSource>();
            source.playOnAwake = false; source.loop = true; source.clip = clip; source.spatialBlend = 1f;
            source.dopplerLevel = 0f; source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance; source.maxDistance = Mathf.Max(minDistance + .1f, maxDistance);
            source.spread = 0f; source.priority = 200; source.volume = 0f; level = 0f;
        }
        void LateUpdate()
        {
            if (!owner || !source) return;
            bool positioned = owner.ListenerFocus && owner.ListenerTransform;
            if (positioned)
            {
                var displacement = transform.position - owner.ListenerFocus.position;
                SurvivorDistance = displacement.magnitude;
                source.transform.SetPositionAndRotation(owner.ListenerTransform.position + displacement, transform.rotation);
            }
            else SurvivorDistance = float.PositiveInfinity;
            bool inRange = positioned && SurvivorDistance < source.maxDistance;
            float target = inRange ? owner.TargetLevel(Kind) : 0f;
            float seconds = Mathf.Max(.05f, owner.FadeSeconds(Kind, target < level));
            level = Mathf.MoveTowards(level, target, Mathf.Min(Time.unscaledDeltaTime, .05f) / seconds);
            // Linear 3D rolloff reaches zero at the range edge. Stop beyond it as an additional hard silence guarantee.
            source.volume = inRange ? baseVolume * level : 0f;
            if (!inRange || level <= .00001f || !source.clip)
            {
                if (source.isPlaying) source.Stop();
                return;
            }
            if (!source.isPlaying) source.Play();
        }
        void OnDisable()
        {
            level = 0; if (source) { source.volume = 0; source.Stop(); }
        }
    }
}
