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
        [Tooltip("Initial detection: a living survivor must be this close with clear line of sight.")]
        [SerializeField, Min(.1f)] private float detectionRange = 5.5f;
        [Tooltip("Once engaged, pursuit continues until the survivor is farther than this (never below detection range).")]
        [SerializeField, Min(.1f)] private float loseTargetDistance = 9f;
        [Tooltip("After line of sight is lost, head for the last seen position for this long, then return to guard.")]
        [SerializeField, Min(0f)] private float lastKnownMemory = 1.5f;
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

        /// <summary>Spawned creatures walk at guard speed to a fixed, approximate encounter area and guard it there.
        /// Pursuit still requires normal detection (range and line of sight).</summary>
        public void ApproachEncounterArea(Vector3 area) => guardPoint = area;
        private NavMeshAgent agent;
        private Health health;
        private PlayerController player;
        private Health survivor;
        private Vector3 guardPoint, lastSeen;
        private bool engaged;
        private float lastSeenTime;
        /// <summary>True while pursuing a legitimately detected survivor (including the short last-known memory).</summary>
        public bool Engaged => engaged;
        public Vector3 LastKnownPosition => lastSeen;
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
            navPath = new NavMeshPath();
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
            planned = false; // any later movement plans afresh
            watch.Reset();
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
            engaged = false; // after recovery the target is reassessed by the normal detection rules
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
            // Walls and props block; its own body, the survivor and other living monsters do not.
            return MonsterNavigation.Clear(eye, player.transform.position, transform, player.transform, monstersBlock: false);
        }

        private NavMeshPath navPath;
        private readonly StuckWatch watch = new StuckWatch();
        private Vector3 plannedGoal;
        private bool planned, plannedPartial;
        private float guardRetryAt;
        private int stuckStrikes;
        /// <summary>Navigation diagnostics: partial/unreachable goals met, and stuck recoveries performed.</summary>
        public int UnreachableGoals { get; private set; }
        public int NavigationRecoveries { get; private set; }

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
            bool sees = SeesSurvivor();
            float live = sees ? Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up).magnitude
                : float.MaxValue;
            if (!engaged && live <= detectionRange) engaged = true;
            if (engaged)
            {
                if (sees) { lastSeen = player.transform.position; lastSeenTime = Time.time; }
                // Disengage beyond the lose-target distance, when the hidden survivor's memory expires, or on death.
                if (!survivor || survivor.IsDead || (sees && live > Mathf.Max(loseTargetDistance, detectionRange)) ||
                    (!sees && Time.time - lastSeenTime > lastKnownMemory))
                    engaged = false;
            }
            bool pursuing = engaged;
            // Visible: chase the live position. Hidden: only the position it last legitimately saw.
            Vector3 target = pursuing ? (sees ? player.transform.position : lastSeen) : guardPoint;
            Vector3 toTarget = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (pursuing && sees && toTarget.magnitude <= reach * .91f)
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
            bool guardDone = !pursuing && (Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).magnitude < .35f ||
                // The guard point is out of reach: the end of the partial path is as close as it can get.
                (plannedPartial && planned && MonsterNavigation.AtPathEnd(agent, .5f)) || Time.time < guardRetryAt);
            if (!pursuing && plannedPartial && planned && MonsterNavigation.AtPathEnd(agent, .5f)) guardRetryAt = Time.time + 3f; // as close as it gets: re-check later, not every frame
            if (guardDone)
            {
                if (!agent.isStopped) StopMoving();
                planned = false;
                watch.Reset();
                Play(ArmoredState.Idle);
                return;
            }
            agent.isStopped = false;
            agent.speed = pursuing ? pursuitSpeed : guardSpeed;
            // Plan only when needed: no path yet, the goal moved, or (while chasing a visible survivor) on the usual cadence.
            bool goalMoved = !planned || (destination - plannedGoal).sqrMagnitude > .25f;
            if (goalMoved || (pursuing && sees && Time.time >= nextPath))
            {
                nextPath = Time.time + .18f;
                planned = true; plannedGoal = destination;
                if (!MonsterNavigation.TrySetPath(agent, destination, navPath, out _, out plannedPartial))
                {
                    UnreachableGoals++;
                    StopMoving(); planned = false;
                    // Unreachable: a hidden survivor's memory is dropped at once; an unreachable guard point is retried later.
                    if (pursuing && !sees) engaged = false;
                    else if (!pursuing) guardRetryAt = Time.time + 3f;
                    Play(ArmoredState.Idle);
                    return;
                }
                if (plannedPartial) UnreachableGoals++;
            }
            if (pursuing && !sees && plannedPartial && MonsterNavigation.AtPathEnd(agent, .5f)) engaged = false; // as close as it can get
            // Stuck while travelling: re-plan once, then give up on a hidden target / pause guarding and retry later.
            bool travelling = !agent.isStopped && agent.hasPath && !agent.pathPending && agent.remainingDistance > Mathf.Max(.5f, agent.stoppingDistance);
            if (watch.Check(agent, travelling))
            {
                NavigationRecoveries++;
                if (++stuckStrikes == 1) planned = false;
                else
                {
                    stuckStrikes = 0;
                    if (pursuing && !sees) engaged = false;
                    else if (!pursuing) guardRetryAt = Time.time + 3f;
                    StopMoving(); planned = false;
                }
            }
            Play(pursuing ? ArmoredState.Charge : ArmoredState.Walk);
        }
    }
}
