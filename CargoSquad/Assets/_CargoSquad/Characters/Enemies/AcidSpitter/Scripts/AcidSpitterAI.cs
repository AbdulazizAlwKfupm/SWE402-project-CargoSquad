using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    public enum SpitterState { Idle, Walk, Run, SpitWindup, SpitAttack, MeleeSwipe, Hurt, Stunned, Death }

    [DisallowMultipleComponent, RequireComponent(typeof(Health), typeof(NavMeshAgent), typeof(CapsuleCollider))]
    public sealed class AcidSpitterAI : MonoBehaviour, IStunnable
    {
        [SerializeField] Animator animator;
        [SerializeField] Transform mouth;
        [SerializeField] AcidGlob projectile;
        [Header("Spacing")]
        [SerializeField, Min(.5f)] float detectionRange = 13f;
        [SerializeField, Min(.5f)] float preferredNear = 4f;
        [SerializeField, Min(.5f)] float preferredFar = 7f;
        [SerializeField, Min(.1f)] float moveSpeed = 3.1f;
        [Header("Acid spit")]
        [SerializeField, Min(.1f)] float projectileSpeed = 7f;
        [SerializeField, Min(0)] float spitDamage = 14f;
        [SerializeField, Min(.1f)] float spitCooldown = 1.75f;
        [SerializeField, Range(0,1)] float launchFrame = 8f / 24f;
        [Header("Claw swipe")]
        [SerializeField, Min(.1f)] float meleeReach = 1.85f;
        [SerializeField, Min(0)] float swipeDamage = 11f;
        [SerializeField, Min(.1f)] float swipeCooldown = 1f;
        [SerializeField, Range(0,1)] float contactFrame = 23f / 42f;
        [SerializeField, Min(0)] float stunImmunity = 1.2f;
        [Header("Presentation (visual only)")]
        [SerializeField] MonsterPresentation presentation = new MonsterPresentation
        {
            fastEnter = 2.6f, fastExit = 2.3f, slowEnter = .3f, slowExit = .15f,
            fastClipSpeed = 3.1f, slowClipSpeed = 2.08f, maxGaitRate = 1.15f, gaitBlend = .2f, recoveryBlend = .3f,
            stunLoopStart = .5f, stunTrembleDegrees = 1.4f
        };
        [Tooltip("Normalized frame where the claw visibly sweeps through. The melee clip is time-warped so this pose " +
                 "lands on the contact time above; combat timing is unchanged.")]
        [SerializeField, Range(0, 1)] float meleeImpactPose = 20f / 42f;
        float meleeStarted, meleeLength = 1.4f;
        /// <summary>Melee progress in the authored clip's timeline (0..1), in real seconds since the swipe began.</summary>
        public float MeleeClock => (Time.time - meleeStarted) / meleeLength;
        public float MeleeContactTime => contactFrame * meleeLength;
        public float MeleeImpactPose => meleeImpactPose;
        public MonsterPresentation Presentation => presentation;
        public Transform Mouth => mouth;

        public SpitterState State { get; private set; }
        /// <summary>Raised when an acid glob actually leaves the mouth, and at the claw swipe's contact frame.</summary>
        public event System.Action SpitLaunched, SwipeContact;
        static readonly int[] Clips = System.Array.ConvertAll(System.Enum.GetNames(typeof(SpitterState)),
            name => Animator.StringToHash("Base Layer." + name));
        [System.NonSerialized] public bool SpawnEncounter;
        NavMeshAgent agent;
        CapsuleCollider bodyCollider;
        Health health, survivor;
        PlayerController player;
        Vector3 home, aimPoint;
        Quaternion homeRotation;
        float lastHealth, nextPath, nextAttack, recoverAt, immuneUntil;
        bool spent, returnRequested;
        NavMeshPath returnPath;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            bodyCollider = GetComponent<CapsuleCollider>();
            returnPath = new NavMeshPath();
            health = GetComponent<Health>();
            home = transform.position;
            homeRotation = transform.rotation;
            EnemyAudio.Ensure(this);
            presentation.Initialize(animator, agent, Clips[(int)SpitterState.Idle], Clips[(int)SpitterState.Walk],
                Clips[(int)SpitterState.Run], Clips[(int)SpitterState.Stunned], "Stunned");
            meleeLength = presentation.ClipLength("MeleeSwipe", meleeLength);
        }

        void OnEnable()
        {
            lastHealth = health.Current;
            health.Changed += React;
        }

        void Start()
        {
            lastHealth = health.Current;
            player = FindFirstObjectByType<PlayerController>();
            if (player) survivor = player.GetComponent<Health>();
        }

        void OnDisable()
        {
            health.Changed -= React;
            returnRequested = false;
            StopMoving();
        }

        void StopMoving()
        {
            nextPath = 0f;
            if (!agent.enabled || !agent.isOnNavMesh) return;
            agent.updateRotation = false;
            if (agent.isStopped) return;
            agent.isStopped = true;
            agent.ResetPath();
        }

        void Enter(SpitterState state)
        {
            if (State == state) return;
            State = state;
            spent = false;
            if (state == SpitterState.MeleeSwipe) meleeStarted = Time.time;
            // Idle, Walk and Run are shown by real agent speed in Present(); actions keep the clip as their clock.
            if (state is SpitterState.Idle or SpitterState.Walk or SpitterState.Run) return;
            presentation.ShowAction(Clips[(int)state], .055f);
        }

        void Present()
        {
            if (!animator || State == SpitterState.Death || health.IsDead) return;
            if (State == SpitterState.Stunned) presentation.HoldStun();
            else if (State == SpitterState.MeleeSwipe)
                // Time-warp only the visual: the claw reaches its sweep pose exactly at contact, then finishes on time.
                animator.speed = MeleeClock < contactFrame ? meleeImpactPose / Mathf.Max(.01f, contactFrame)
                    : (1f - meleeImpactPose) / Mathf.Max(.01f, 1f - contactFrame);
            else if (State is SpitterState.Idle or SpitterState.Walk or SpitterState.Run) presentation.Locomotion();
        }

        void LateUpdate()
        {
            if (!health.IsDead) presentation.Tremble();
        }

        void React(float current, float maximum)
        {
            bool lost = current < lastHealth;
            lastHealth = current;
            if (!lost) return;
            returnRequested = false;
            StopMoving();
            if (health.IsDead)
            {
                bodyCollider.enabled = false;
                agent.enabled = false;
                Enter(SpitterState.Death);
            }
            else if (State != SpitterState.Stunned) Enter(SpitterState.Hurt);
        }

        public bool TryStun(float seconds)
        {
            if (!isActiveAndEnabled || health.IsDead || !float.IsFinite(seconds) ||
                seconds <= 0f || Time.time < immuneUntil) return false;
            returnRequested = false;
            StopMoving();
            recoverAt = Time.time + seconds;
            immuneUntil = recoverAt + stunImmunity;
            nextAttack = Mathf.Max(nextAttack, recoverAt + .35f);
            Enter(SpitterState.Stunned);
            presentation.StunEndsAt(recoverAt);
            return true;
        }

        bool TargetAlive => player && player.isActiveAndEnabled && survivor && !survivor.IsDead;
        bool CanSee()
        {
            // Keep sight independent of model facing. The ray starts inside our own capsule.
            return !Physics.Linecast(bodyCollider.bounds.center, player.transform.position, out var hit, ~0,
                QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(player.transform);
        }

        void Move(Vector3 destination, SpitterState state)
        {
            agent.updateRotation = true;
            agent.isStopped = false;
            agent.speed = state == SpitterState.Run ? moveSpeed : moveSpeed * .67f;
            if (Time.time >= nextPath)
            {
                agent.SetDestination(destination);
                nextPath = Time.time + .16f;
            }
            Enter(state);
        }

        void ReturnHome()
        {
            float arrivalDistance = Mathf.Max(.4f, agent.stoppingDistance);
            if (!returnRequested)
            {
                returnRequested = true;
                // Resolve the authored spawn to the nearby navigation surface once per return.
                if (NavMesh.SamplePosition(home, out var destination, .5f,
                        new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask }) &&
                    agent.CalculatePath(destination.position, returnPath) &&
                    returnPath.status == NavMeshPathStatus.PathComplete &&
                    agent.SetPath(returnPath))
                {
                    agent.updateRotation = true;
                    agent.isStopped = false;
                    agent.speed = moveSpeed * .67f;
                    nextPath = 0f;
                }
                else StopMoving();
            }

            if (!agent.isStopped && (agent.pathPending ||
                (agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete &&
                 agent.remainingDistance > arrivalDistance)))
            {
                Enter(SpitterState.Walk);
                return;
            }

            StopMoving();
            Enter(SpitterState.Idle);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, homeRotation,
                agent.angularSpeed * Time.deltaTime);
        }

        bool FinishAction()
        {
            var pose = animator.GetCurrentAnimatorStateInfo(0);
            if (pose.fullPathHash != Clips[(int)State]) return false;
            if (State == SpitterState.SpitWindup && pose.normalizedTime >= 1f)
            {
                if (!TargetAlive || !CanSee()) { Enter(SpitterState.Idle); return false; }
                aimPoint = player.transform.position;
                Enter(SpitterState.SpitAttack);
                return false;
            }
            if (State == SpitterState.SpitAttack && !spent && pose.normalizedTime >= launchFrame)
            {
                spent = true;
                if (TargetAlive)
                {
                    Instantiate(projectile, mouth.position, Quaternion.identity)
                        .Launch(transform, aimPoint, projectileSpeed, spitDamage, detectionRange);
                    SpitLaunched?.Invoke(); // Notification only (audio).
                }
                nextAttack = Time.time + spitCooldown;
            }
            float clock = State == SpitterState.MeleeSwipe ? MeleeClock : pose.normalizedTime;
            if (State == SpitterState.MeleeSwipe && !spent && clock >= contactFrame)
            {
                spent = true;
                SwipeContact?.Invoke(); // Notification only (audio).
                if (TargetAlive)
                {
                    Vector3 offset = Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up);
                    if (offset.magnitude <= meleeReach && Vector3.Angle(transform.forward, offset) < 62f && CanSee())
                        survivor.ApplyDamageFrom(swipeDamage, -offset);
                }
                nextAttack = Time.time + swipeCooldown;
            }
            if (clock < 1f) return false;
            Enter(SpitterState.Idle);
            return true;
        }

        void Update()
        {
            Think();
            if (Time.timeScale > 0f) Present();
        }

        void Think()
        {
            if (Time.timeScale <= 0f || health.IsDead || !agent.enabled || !agent.isOnNavMesh) return;
            if (State == SpitterState.Stunned && Time.time < recoverAt) return;
            if (State is SpitterState.SpitWindup or SpitterState.SpitAttack or SpitterState.MeleeSwipe or SpitterState.Hurt)
                if (!FinishAction()) return;
            Vector3 offset = TargetAlive ? Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up) : Vector3.zero;
            float distance = offset.magnitude;
            if (SpawnEncounter && TargetAlive && (distance > detectionRange || !CanSee())) { Move(player.transform.position, SpitterState.Run); return; }
            if (!TargetAlive || distance > detectionRange || !CanSee())
            {
                ReturnHome();
                return;
            }
            returnRequested = false;
            if (distance > preferredFar) { Move(player.transform.position, SpitterState.Run); return; }
            if (distance > meleeReach && distance < preferredNear &&
                NavMesh.SamplePosition(transform.position - offset.normalized * 1.8f, out var retreat, 1f, agent.areaMask) &&
                !agent.Raycast(retreat.position, out _))
            {
                Move(retreat.position, SpitterState.Walk);
                return;
            }
            StopMoving();
            if (distance > .01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(offset), 320f * Time.deltaTime);
            if (Time.time >= nextAttack && Vector3.Angle(transform.forward, offset) < 18f)
                Enter(distance <= meleeReach ? SpitterState.MeleeSwipe : SpitterState.SpitWindup);
            else Enter(SpitterState.Idle);
        }
    }
}
