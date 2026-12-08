using CargoSquad.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    // Runs after AI.Update and before the Animator advances. This prefab owns
    // visual playback; navigation, bite contact and cooldown stay with the AI.
    [DefaultExecutionOrder(100), DisallowMultipleComponent]
    [RequireComponent(typeof(MutatedWolfAI), typeof(Health))]
    public sealed class PixelWolfAnimation : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [Header("Locomotion (visual only)")]
        [SerializeField, Tooltip("Planar agent speed (m/s) above which the wolf runs, and below which it drops back to a walk.")]
        private float runEnter = 2.4f, runExit = 1.7f;
        [SerializeField, Tooltip("Planar agent speed (m/s) above which the wolf walks, and below which it stands alert.")]
        private float walkEnter = .35f, walkExit = .18f;
        [SerializeField, Tooltip("Agent speed the authored Run and Walk cycles were made for.")]
        private float runClipSpeed = 4.5f, walkClipSpeed = 1.5f;
        [Header("Bite (visual only)")]
        [SerializeField, Tooltip("Time in the Bite clip (s) where the jaw is fully shut. Frame 14 of the 30 fps clip.")]
        private float biteSnapTime = 14f / 30f;
        [Header("Stun (visual only)")]
        [SerializeField, Tooltip("Clip time (s) the held-stun sway loops back to after the initial reaction.")]
        private float stunLoopStart = .4f;
        [SerializeField, Range(0f, 4f)] private float stunTrembleDegrees = 1.6f;
        [SerializeField] private float recoveryBlend = .25f;

        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        private static readonly int Run = Animator.StringToHash("Base Layer.Run");
        private static readonly int Bite = Animator.StringToHash("Base Layer.Bite");
        private static readonly int Hurt = Animator.StringToHash("Base Layer.Hurt");
        private static readonly int Stunned = Animator.StringToHash("Base Layer.Stunned");
        private static readonly int Death = Animator.StringToHash("Base Layer.Death");
        private MutatedWolfAI wolf;
        private Health health;
        private NavMeshAgent agent;
        private Transform chest, head;
        private float previousHP;
        private bool recoilPending;
        private int playing;
        private float speed, stunStarted, biteClipLength = 1f, stunClipLength = 1.2f;
        private bool running, walking;

        public float LocomotionSpeed => speed;
        public bool PlayingRun => playing == Run;
        public bool PlayingWalk => playing == Walk;
        public bool PlayingIdle => playing == Idle;
        public bool PlayingBite => playing == Bite;
        public bool PlayingStunned => playing == Stunned;
        public bool PlayingHurt => playing == Hurt;
        public bool PlayingDeath => playing == Death;
        /// <summary>When, after the bite starts, the visible jaw snap lands (s).</summary>
        public float BiteSnapAfterStart => (biteSnapTime - BiteStartOffset) / BiteRate;
        public bool StunHoldLooping => playing == Stunned && Time.time - stunStarted >= stunClipLength;

        private float BiteRate => wolf.BiteDuration > 0f ? biteClipLength / wolf.BiteDuration : 1f;
        // Start the clip slightly in so its jaw-shut frame lands exactly on the AI's contact frame.
        private float BiteStartOffset => Mathf.Clamp(biteSnapTime - wolf.BiteImpactTime * BiteRate, 0f, biteClipLength * .2f);

        private void Awake()
        {
            wolf = GetComponent<MutatedWolfAI>();
            health = GetComponent<Health>();
            agent = GetComponent<NavMeshAgent>();
            if (animator)
            {
                foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
                {
                    if (bone.name == "Chest") chest = bone;
                    else if (bone.name == "Head") head = bone;
                }
                if (animator.runtimeAnimatorController)
                    foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    {
                        if (clip.name == "Bite") biteClipLength = clip.length;
                        else if (clip.name == "Stunned") stunClipLength = clip.length;
                    }
            }
        }

        private void OnEnable()
        {
            playing = 0;
            speed = 0f; running = walking = false;
            previousHP = health.Current;
            health.Changed += OnHealthChanged;
        }

        private void OnDisable()
        {
            health.Changed -= OnHealthChanged;
            recoilPending = false;
            if (animator && !health.IsDead) animator.speed = 1f;
        }

        private void OnHealthChanged(float hp, float maximum)
        {
            recoilPending |= hp > 0 && hp < previousHP;
            previousHP = hp;
        }

        private void Update()
        {
            if (Time.timeScale <= 0f) return;
            // Smoothed planar agent speed, so the gait follows real movement rather than the AI state name.
            float raw = agent ? Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude : 0f;
            speed = Mathf.Lerp(speed, raw, 1f - Mathf.Exp(-12f * Time.deltaTime));
            running = speed > (running ? runExit : runEnter);
            walking = speed > (walking ? walkExit : walkEnter);

            int next;
            if (health.IsDead) next = Death;
            else if (wolf.State == WolfState.Stunned) next = Stunned;
            else if (wolf.State == WolfState.Attack) next = Bite;
            else if (recoilPending) next = Hurt;
            else if (playing == Hurt && (animator.IsInTransition(0) ||
                animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)) return;
            // Gunshot investigation moves at ~3 m/s, so it uses the same speed-based run/walk choice as a chase.
            else if (wolf.State is WolfState.Chase or WolfState.Investigate) next = running ? Run : walking ? Walk : Idle;
            else next = walking ? Walk : Idle;

            if (!health.IsDead)
                animator.speed = next == Run ? Mathf.Clamp(speed / runClipSpeed, .8f, 1.15f)
                    : next == Walk ? Mathf.Clamp(speed / walkClipSpeed, .75f, 1.3f)
                    : next == Bite ? BiteRate : 1f;

            bool restart = next == Hurt && recoilPending;
            recoilPending = false;
            if (playing == next && !restart)
            {
                if (next == Stunned) HoldStun();
                return;
            }
            int previous = playing;
            playing = next;
            if (next == Stunned) stunStarted = Time.time;
            if (next == Death && previous != 0) animator.speed = 1f; // Death plays at its authored rate, not the last gait rate.
            float blend = next == Bite || next == Hurt || next == Stunned || next == Death ? .045f
                : previous == Stunned ? recoveryBlend
                : previous == Bite ? .12f : .2f;
            animator.CrossFadeInFixedTime(next, blend, 0, next == Bite ? BiteStartOffset : 0f);
        }

        // After the authored reaction, sway back and forth through its settled half for the rest of the stun.
        private void HoldStun()
        {
            float elapsed = Time.time - stunStarted;
            if (elapsed < stunClipLength) return;
            float leg = stunClipLength - stunLoopStart;
            float t = Mathf.PingPong(elapsed - stunClipLength, leg);
            animator.Play(Stunned, 0, (stunClipLength - t) / stunClipLength);
        }

        private void LateUpdate()
        {
            if (playing != Stunned || health.IsDead || stunTrembleDegrees <= 0f) return;
            // Small electric tremble on the upper body only; legs and paws stay on their authored, grounded pose.
            float elapsed = Time.time - stunStarted;
            float fade = Mathf.Clamp01(wolf.StunRemaining / .3f) * Mathf.Clamp01(elapsed / .15f);
            float a = stunTrembleDegrees * fade;
            float x = (Mathf.Sin(elapsed * 71f) + .6f * Mathf.Sin(elapsed * 113f)) * .6f * a;
            float z = (Mathf.Sin(elapsed * 89f + 1.3f) + .5f * Mathf.Sin(elapsed * 131f)) * .6f * a;
            if (chest) chest.localRotation *= Quaternion.Euler(x * .6f, 0f, z * .6f);
            if (head) head.localRotation *= Quaternion.Euler(x, 0f, z);
        }
    }
}
