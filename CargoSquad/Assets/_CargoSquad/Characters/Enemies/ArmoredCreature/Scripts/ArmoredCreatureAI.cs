using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    public enum ArmoredState { Idle, Walk, Charge, HeavySwipe, GroundSmash, Hurt, Stunned, Death }

    [DisallowMultipleComponent, RequireComponent(typeof(Health), typeof(NavMeshAgent))]
    public sealed class ArmoredCreatureAI : MonoBehaviour, IStunnable
    {
        [SerializeField] private Animator animator;
        [Header("Guard and pursuit")]
        [SerializeField, Min(.1f)] private float detectionRange = 9f;
        [SerializeField, Min(.1f)] private float guardSpeed = 1.2f;
        [SerializeField, Min(.1f)] private float pursuitSpeed = 2.4f;
        [Header("Melee")]
        [SerializeField, Min(.25f)] private float reach = 2.1f;
        [SerializeField, Range(0, 90)] private float hitHalfAngle = 62f;
        [SerializeField, Min(0)] private float swipeDamage = 22f;
        [SerializeField, Min(0)] private float smashDamage = 32f;
        [SerializeField, Min(0)] private float attackRecovery = .65f;
        [Tooltip("Normalized contact frames in the two authored attacks.")]
        [SerializeField, Range(0, 1)] private float swipeContact = 23f / 42f;
        [SerializeField, Range(0, 1)] private float smashContact = 32f / 54f;
        [Header("Stun")]
        [SerializeField, Min(0)] private float stunRecoveryImmunity = 1.2f;
        [Header("Presentation (visual only)")]
        [Tooltip("Normalized frames where the claw visibly sweeps through and the fists visibly hit the ground. " +
                 "The clip is time-warped so these poses land on the contact times above; combat timing is unchanged.")]
        [SerializeField, Range(0, 1)] private float swipeImpactPose = 20f / 42f;
        [SerializeField, Range(0, 1)] private float smashImpactPose = 29f / 54f;
        [SerializeField] private MonsterPresentation presentation = new MonsterPresentation
        {
            fastEnter = 1.5f, fastExit = 1.2f, slowEnter = .25f, slowExit = .12f,
            fastClipSpeed = 2.04f, slowClipSpeed = 1.02f, maxGaitRate = 1f, gaitBlend = .3f, recoveryBlend = .35f,
            stunLoopStart = .5f, stunTrembleDegrees = 1f
        };
        private float attackStarted, swipeLength = 1.4f, smashLength = 1.8f;

        [System.NonSerialized] public bool SpawnEncounter;
        private NavMeshAgent agent;
        private Health health;
        private PlayerController player;
        private Health survivor;
        private Vector3 guardPoint;
        private bool nextIsSmash, contactSpent, started;
        private float nextAttack, recoverAt, immuneUntil, nextPath, previousHealth;
        public ArmoredState State { get; private set; }
        public float AttackReach => reach;
        public float AttackHalfAngle => hitHalfAngle;
        public event System.Action GroundSmashContact;
        /// <summary>Raised at the heavy swipe's contact frame (notification only).</summary>
        public event System.Action SwipeContact;

        public bool TryGetSmashWindup(out float progress)
        {
            progress = 0f;
            if (!isActiveAndEnabled || State != ArmoredState.GroundSmash || contactSpent || Time.timeScale <= 0f)
                return false;
            var pose = animator.GetCurrentAnimatorStateInfo(0);
            if (pose.fullPathHash == Clips[(int)ArmoredState.GroundSmash])
                progress = Mathf.Clamp01(AttackClock / Mathf.Max(.001f, smashContact));
            return true;
        }
        public MonsterPresentation Presentation => presentation;
        /// <summary>Attack progress in the authored clip's timeline (0..1), measured in real seconds since the attack began.</summary>
        public float AttackClock => (Time.time - attackStarted) / (State == ArmoredState.GroundSmash ? smashLength : swipeLength);
        public float SwipeContactTime => swipeContact * swipeLength;
        public float SmashContactTime => smashContact * smashLength;
        public float SwipeImpactPose => swipeImpactPose;
        public float SmashImpactPose => smashImpactPose;
        private static readonly int[] Clips = System.Array.ConvertAll(
            System.Enum.GetNames(typeof(ArmoredState)), name => Animator.StringToHash("Base Layer." + name));

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
            guardPoint = transform.position;
            EnemyAudio.Ensure(this);
            presentation.Initialize(animator, agent, Clips[(int)ArmoredState.Idle], Clips[(int)ArmoredState.Walk],
                Clips[(int)ArmoredState.Charge], Clips[(int)ArmoredState.Stunned], "Stunned");
            swipeLength = presentation.ClipLength("HeavySwipe", swipeLength);
            smashLength = presentation.ClipLength("GroundSmash", smashLength);
        }

        private void OnEnable()
        {
            previousHealth = health.Current;
            health.Changed += OnHealth;
        }

        private void Start()
        {
            player = FindFirstObjectByType<PlayerController>();
            if (player) survivor = player.GetComponent<Health>();
            started = true;
            if (health.IsDead) { Die(); return; }
            if (!agent.isOnNavMesh)
            {
                Debug.LogError("Place the armored creature on a baked navigation surface.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            health.Changed -= OnHealth;
            StopMoving();
            contactSpent = true;
        }

        private void StopMoving()
        {
            if (!agent.enabled || !agent.isOnNavMesh) return;
            agent.isStopped = true;
            agent.ResetPath();
        }

        private void Play(ArmoredState state)
        {
            if (State == state) return;
            State = state;
            // Attacks run on a real-time clock in the authored clip's timeline (same seconds as the clip at 1x).
            if (Attacking) attackStarted = Time.time;
            // Idle, Walk and Charge are shown by real agent speed in Present(); other states play directly.
            if (state is ArmoredState.Idle or ArmoredState.Walk or ArmoredState.Charge) return;
            presentation.ShowAction(Clips[(int)state], .065f);
        }

        private void Present()
        {
            if (!animator || health.IsDead || State == ArmoredState.Death) return;
            if (State == ArmoredState.Stunned) presentation.HoldStun();
            else if (Attacking)
            {
                // Time-warp only the visual: reach the impact pose exactly at the contact time, then finish on time.
                float contact = State == ArmoredState.HeavySwipe ? swipeContact : smashContact;
                float pose = State == ArmoredState.HeavySwipe ? swipeImpactPose : smashImpactPose;
                animator.speed = AttackClock < contact ? pose / Mathf.Max(.01f, contact) : (1f - pose) / Mathf.Max(.01f, 1f - contact);
            }
            else if (State != ArmoredState.Hurt) presentation.Locomotion();
        }

        private void LateUpdate()
        {
            if (!health.IsDead) presentation.Tremble();
        }

        private void OnHealth(float current, float maximum)
        {
            bool damaged = current < previousHealth;
            previousHealth = current;
            if (current <= 0) { Die(); return; }
            if (!started || !damaged || State == ArmoredState.Stunned || Attacking) return;
            StopMoving();
            Play(ArmoredState.Hurt);
        }

        private void Die()
        {
            contactSpent = true;
            StopMoving();
            GetComponent<CapsuleCollider>().enabled = false;
            Play(ArmoredState.Death);
        }

        public bool TryStun(float duration)
        {
            if (!isActiveAndEnabled || health.IsDead || !float.IsFinite(duration) ||
                duration <= 0 || Time.time < immuneUntil) return false;
            StopMoving();
            contactSpent = true;
            recoverAt = Time.time + duration;
            immuneUntil = recoverAt + stunRecoveryImmunity;
            nextAttack = Mathf.Max(nextAttack, recoverAt + attackRecovery);
            Play(ArmoredState.Stunned);
            presentation.StunEndsAt(recoverAt);
            return true;
        }

        private bool Attacking => State == ArmoredState.HeavySwipe || State == ArmoredState.GroundSmash;

        private bool SeesSurvivor()
        {
            if (!player || !player.isActiveAndEnabled || !survivor || survivor.IsDead) return false;
            Vector3 eye = transform.position + Vector3.up * 1.35f;
            return !Physics.Linecast(eye, player.transform.position, out var hit, ~0, QueryTriggerInteraction.Ignore)
                || hit.transform.IsChildOf(player.transform);
        }

        private void Update()
        {
            Think();
            if (Time.timeScale > 0) Present();
        }

        private void Think()
        {
            if (Time.timeScale <= 0 || health.IsDead || !agent.isOnNavMesh) return;
            if (State == ArmoredState.Stunned && Time.time < recoverAt) return;
            if (Attacking || State == ArmoredState.Hurt)
            {
                var pose = animator.GetCurrentAnimatorStateInfo(0);
                if (pose.fullPathHash != Clips[(int)State]) return;
                float clock = Attacking ? AttackClock : pose.normalizedTime;
                if (Attacking && !contactSpent && clock >=
                    (State == ArmoredState.HeavySwipe ? swipeContact : smashContact))
                {
                    contactSpent = true;
                    if (State == ArmoredState.GroundSmash) GroundSmashContact?.Invoke();
                    else SwipeContact?.Invoke();
                    if (SeesSurvivor())
                    {
                        Vector3 offset = Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up);
                        if (offset.magnitude <= reach && Vector3.Angle(transform.forward, offset) <= hitHalfAngle)
                            survivor.ApplyDamageFrom(State == ArmoredState.HeavySwipe ? swipeDamage : smashDamage,
                                -offset, powerful: true);
                    }
                }
                if (clock < 1f) return;
                if (Attacking) nextAttack = Time.time + attackRecovery;
            }
            Vector3 target = player ? player.transform.position : guardPoint;
            Vector3 toTarget = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            bool pursuing = SpawnEncounter && player && survivor && !survivor.IsDead || toTarget.sqrMagnitude <= detectionRange * detectionRange && SeesSurvivor();
            if (pursuing && toTarget.magnitude <= reach * .91f)
            {
                StopMoving();
                if (toTarget.sqrMagnitude > .001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation,
                        Quaternion.LookRotation(toTarget), agent.angularSpeed * Time.deltaTime);
                if (Time.time >= nextAttack && Vector3.Angle(transform.forward, toTarget) < 18f)
                {
                    contactSpent = false;
                    Play(nextIsSmash ? ArmoredState.GroundSmash : ArmoredState.HeavySwipe);
                    nextIsSmash = !nextIsSmash;
                }
                else Play(ArmoredState.Idle);
                return;
            }
            Vector3 destination = pursuing ? target : guardPoint;
            if (!pursuing && Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).magnitude < .35f)
            {
                if (!agent.isStopped) StopMoving();
                Play(ArmoredState.Idle);
                return;
            }
            agent.isStopped = false;
            agent.speed = pursuing ? pursuitSpeed : guardSpeed;
            if (!agent.hasPath || Time.time >= nextPath)
            {
                agent.SetDestination(destination);
                nextPath = Time.time + .18f;
            }
            Play(pursuing ? ArmoredState.Charge : ArmoredState.Walk);
        }
    }
}
