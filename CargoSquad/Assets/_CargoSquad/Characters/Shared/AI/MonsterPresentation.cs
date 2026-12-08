using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    /// Visual-only playback helper shared by the Armored Creature and Acid Spitter AIs.
    /// It never changes AI state, navigation or combat timing: it only picks which clip is shown,
    /// its playback rate, and adds a subtle stun tremble on top of the authored pose.
    [System.Serializable]
    public sealed class MonsterPresentation
    {
        [Tooltip("Planar agent speed (m/s) above which the fast gait plays, and below which it drops back.")]
        public float fastEnter = 1.8f, fastExit = 1.4f;
        [Tooltip("Planar agent speed (m/s) above which the slow gait plays, and below which the monster stands still.")]
        public float slowEnter = .3f, slowExit = .15f;
        [Tooltip("Agent speeds the authored fast and slow cycles were made for.")]
        public float fastClipSpeed = 2.4f, slowClipSpeed = 1.2f;
        [Tooltip("Upper limit for gait playback rate (heavier monsters keep this at or below 1).")]
        public float maxGaitRate = 1f;
        public float gaitBlend = .25f, recoveryBlend = .3f;
        [Tooltip("Clip time (s) the held-stun sway loops back to after the initial reaction.")]
        public float stunLoopStart = .45f;
        [Range(0f, 4f)] public float stunTrembleDegrees = 1.2f;

        Animator animator;
        NavMeshAgent agent;
        Transform torso, head;
        int idle, slow, fast, stunned;
        float stunClipLength = 1f, stunStarted, stunEnds;
        bool fastOn, slowOn;

        public float Speed { get; private set; }
        public int Shown { get; private set; }
        public bool StunLooping => Shown == stunned && Time.time - stunStarted >= stunClipLength;

        public void Initialize(Animator animator, NavMeshAgent agent, int idle, int slow, int fast, int stunned, string stunClip)
        {
            this.animator = animator; this.agent = agent;
            this.idle = idle; this.slow = slow; this.fast = fast; this.stunned = stunned;
            if (!animator) return;
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Torso") torso = bone;
                else if (bone.name == "Head") head = bone;
            }
            stunClipLength = ClipLength(stunClip, stunClipLength);
        }

        public float ClipLength(string clipName, float fallback)
        {
            if (animator && animator.runtimeAnimatorController)
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name == clipName) return clip.length;
            return fallback;
        }

        /// <summary>Show a non-locomotion state (attack, hurt, stun, death) at its authored rate.</summary>
        public void ShowAction(int state, float blend)
        {
            animator.speed = 1f;
            if (state == stunned) { stunStarted = Time.time; stunEnds = float.MaxValue; }
            Shown = state;
            animator.CrossFadeInFixedTime(state, blend, 0, 0f);
        }

        public void StunEndsAt(float time) => stunEnds = time;

        /// <summary>Call once per frame while the AI is in a locomotion or idle state.</summary>
        public void Locomotion()
        {
            float raw = agent && agent.enabled ? Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude : 0f;
            Speed = Mathf.Lerp(Speed, raw, 1f - Mathf.Exp(-10f * Time.deltaTime));
            fastOn = Speed > (fastOn ? fastExit : fastEnter);
            slowOn = Speed > (slowOn ? slowExit : slowEnter);
            int next = fastOn ? fast : slowOn ? slow : idle;
            animator.speed = next == fast ? Mathf.Clamp(Speed / fastClipSpeed, .75f, maxGaitRate)
                : next == slow ? Mathf.Clamp(Speed / slowClipSpeed, .7f, maxGaitRate) : 1f;
            if (next == Shown) return;
            float blend = Shown == stunned ? recoveryBlend : gaitBlend;
            Shown = next;
            animator.CrossFadeInFixedTime(next, blend, 0, 0f);
        }

        /// <summary>Keeps the stunned pose alive after its authored reaction ends.</summary>
        public void HoldStun()
        {
            if (Shown != stunned) return;
            animator.speed = 1f;
            float elapsed = Time.time - stunStarted;
            if (elapsed < stunClipLength) return;
            float leg = Mathf.Max(.1f, stunClipLength - stunLoopStart);
            float t = Mathf.PingPong(elapsed - stunClipLength, leg);
            animator.Play(stunned, 0, (stunClipLength - t) / stunClipLength);
        }

        /// <summary>LateUpdate: small electric tremble on the upper body only; legs keep their grounded pose.</summary>
        public void Tremble()
        {
            if (Shown != stunned || stunTrembleDegrees <= 0f) return;
            float elapsed = Time.time - stunStarted;
            float fade = Mathf.Clamp01(elapsed / .15f) * Mathf.Clamp01((stunEnds - Time.time) / .3f);
            float a = stunTrembleDegrees * fade;
            float x = (Mathf.Sin(elapsed * 67f) + .6f * Mathf.Sin(elapsed * 109f)) * .6f * a;
            float z = (Mathf.Sin(elapsed * 83f + 1.1f) + .5f * Mathf.Sin(elapsed * 127f)) * .6f * a;
            if (torso) torso.localRotation *= Quaternion.Euler(x * .5f, 0f, z * .5f);
            if (head) head.localRotation *= Quaternion.Euler(x, 0f, z);
        }
    }
}
