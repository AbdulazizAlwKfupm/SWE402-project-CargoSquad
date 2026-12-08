using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    public enum WolfState { Idle, Patrol, Investigate, Chase, Attack, Search, Return, Death, Stunned }

    [DisallowMultipleComponent, RequireComponent(typeof(NavMeshAgent), typeof(Health))]
    public sealed class MutatedWolfAI : MonoBehaviour, IStunnable
    {
        [SerializeField] private Transform[] patrolPoints;
        [SerializeField] private Animator animator;
        [SerializeField] private float patrolSpeed = 1.5f;
        [SerializeField] private float chaseSpeed = 4.5f;
        [SerializeField] private float detectionRange = 8f;
        [SerializeField] private float hearingMultiplier = 1f;
        [Tooltip("Movement speed while investigating a heard gunshot (between patrol and chase).")]
        [SerializeField, Min(.1f)] private float investigateSpeed = 3f;
        [Tooltip("Noises this close to the point already being investigated continue that investigation instead of restarting it.")]
        [SerializeField, Min(0f)] private float noiseCoalesceRadius = 2f;
        private bool investigatingNoise;
        /// <summary>Gunshot investigations actually started (coalesced duplicates are not counted).</summary>
        public int NoiseInvestigationsStarted { get; private set; }
        public bool InvestigatingNoise => State == WolfState.Investigate && investigatingNoise;
        [SerializeField] private float loseTargetAfter = 2.5f;
        [SerializeField] private float maximumChaseRange = 15f;
        [SerializeField] private float searchDuration = 3f;
        [SerializeField] private float patrolPause = 0.7f;
        [SerializeField] private float attackRange = 1.65f;
        [Header("Bite Damage")]
        [SerializeField, Min(0f), InspectorName("Player Bite Damage")] private float biteDamage = 15f;
        [SerializeField, Min(0f), InspectorName("Cargo Condition Damage")] private float cargoBiteDamage = 10f;
        [SerializeField, Min(0f), Tooltip("Immediate grip percentage points lost per bite. Continuous cargo drain is unchanged.")]
        private float gripLoss = 25f;
        [SerializeField, Min(0.01f), InspectorName("Bite Cooldown")] private float attackCooldown = 1.4f;
        [SerializeField, Range(0f, 1f)] private float biteImpactFraction = 0.45f;
        [SerializeField] private float biteDuration = 0.8f;
        [Header("Stun Recovery")]
        [SerializeField, Min(.1f)] private float maximumStunDuration = 3f;
        [SerializeField, Min(.1f)] private float stunRecoveryImmunity = 2f;
        private float stunUntil, nextStunAllowed;

        public bool TryStun(float duration)
        {
            if (!isActiveAndEnabled || health.IsDead || duration <= 0 || !float.IsFinite(duration) ||
                State == WolfState.Stunned || Time.time < nextStunAllowed || !agent.isOnNavMesh) return false;
            biteApplied = true; // Cancel this attack's pending hit, keeping its existing cooldown.
            State = WolfState.Stunned;
            stunUntil = Time.time + Mathf.Min(duration, maximumStunDuration);
            nextStunAllowed = stunUntil + stunRecoveryImmunity;
            agent.isStopped = true; agent.ResetPath();
            // Stopping alone lets the agent decelerate (~0.5 m at chase speed); a stun halts it on the spot.
            agent.velocity = Vector3.zero;
            Animate("Idle");
            return true;
        }

        public WolfState State { get; private set; }
        public Vector3 LastKnownPosition => lastKnown;
        public float AttackCooldown => attackCooldown;
        public float BiteDamage => biteDamage;
        // Read-only timing for presentation; gameplay keeps using the serialized values directly.
        public float BiteDuration => biteDuration;
        public float BiteImpactTime => biteDuration * biteImpactFraction;
        public float AttackRange => attackRange;
        public float StunRemaining => State == WolfState.Stunned ? Mathf.Max(0f, stunUntil - Time.time) : 0f;
        /// <summary>Raised at the bite's impact frame (not for bites cancelled by stun or death).</summary>
        public event System.Action BiteContact;
        private NavMeshAgent agent;
        private Health health;
        private PlayerController player;
        private Health targetHealth;
        private CargoInteractor noiseSource;
        private Vector3 home;
        private Vector3 lastKnown;
        private int patrolIndex;
        private float stateUntil;
        private float lastSeen;
        private float nextAttack;
        private float biteStarted;
        private float nextRepath;
        private bool biteApplied;
        private string animationName;
        private NavMeshPath navPath;
        private readonly StuckWatch stuck = new StuckWatch();
        private Vector3 searchCenter;
        private bool goalUnreachable, searchHere;
        private int stuckStrikes;
        /// <summary>Navigation diagnostics: goals that were partial/unreachable, and stuck recoveries performed.</summary>
        public int UnreachableGoals { get; private set; }
        public int NavigationRecoveries { get; private set; }
        /// <summary>True only when the current movement goal is fully reachable (a partial path never counts as arrival).</summary>
        public bool GoalReachable => !goalUnreachable;
        public Vector3 SearchCenter => searchCenter;
        /// <summary>Set when an investigation ends: true only if the agent really reached the investigated point.</summary>
        public bool ReachedInvestigationPoint { get; private set; }

        public void ConfigurePatrol(Transform[] points) => patrolPoints = points ?? new Transform[0];

        private bool approachPending, started;
        /// <summary>Spawned wolves walk once to a fixed, approximate encounter area (an ordinary Investigate).
        /// The survivor is not treated as detected: sight (8 m) or gunshot hearing must still find them.</summary>
        public void ApproachEncounterArea(Vector3 area)
        {
            if (!health || health.IsDead) return;
            lastKnown = area;
            investigatingNoise = false; // The spawn approach is not a gunshot investigation.
            home = area; // After searching it stays around the encounter area instead of walking back to its spawn.
            if (State == WolfState.Attack || State == WolfState.Chase || State == WolfState.Stunned) return;
            if (started && agent && agent.isOnNavMesh) Enter(WolfState.Investigate);
            else approachPending = true; // Applied in Start, which otherwise begins a patrol.
        }

        private void Awake()
        {
            if (!GetComponent<CargoSquad.UI.WolfHealthIndicator>()) gameObject.AddComponent<CargoSquad.UI.WolfHealthIndicator>();
            EnemyAudio.Ensure(this);
            agent = GetComponent<NavMeshAgent>();
            navPath = new NavMeshPath();
            health = GetComponent<Health>();
            home = transform.position;
            player = FindFirstObjectByType<PlayerController>();
            if (player)
            {
                targetHealth = player.GetComponent<Health>();
                noiseSource = player.GetComponent<CargoInteractor>();
            }
        }

        private void OnEnable()
        {
            if (health) health.Died += Die;
            if (noiseSource) noiseSource.NoiseEmitted += HearNoise;
        }

        private void Start()
        {
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out var hit, 2f, NavMesh.AllAreas))
                agent.Warp(hit.position);
            if (!agent.isOnNavMesh)
            {
                Debug.LogError("Mutated Wolf needs an EnemyNavigation surface under its spawn.", this);
                enabled = false;
                return;
            }
            started = true;
            if (health.IsDead) Die();
            else if (approachPending) { approachPending = false; Enter(WolfState.Investigate); }
            else Enter(WolfState.Patrol);
        }

        private void OnDisable()
        {
            if (health) health.Died -= Die;
            if (noiseSource) noiseSource.NoiseEmitted -= HearNoise;
            if (agent && agent.isOnNavMesh) agent.isStopped = true;
        }

        public void HearNoise(GameplayNoise noise)
        {
            if (!isActiveAndEnabled || health.IsDead || Time.timeScale <= 0f ||
                State == WolfState.Chase || State == WolfState.Attack ||
                Vector3.Distance(transform.position, noise.Position) > noise.Radius * hearingMultiplier) return;
            // Investigate where the noise happened (snapped to reachable ground); never the survivor's later position.
            Vector3 heard = NavMesh.SamplePosition(noise.Position, out var ground, 2f, agent.areaMask) ? ground.position : noise.Position;
            // Coalesce near-identical noises (e.g. Scout's three-round burst): the same investigation simply continues.
            if (State == WolfState.Investigate && investigatingNoise &&
                Vector3.Distance(heard, lastKnown) <= noiseCoalesceRadius) return;
            lastKnown = heard;
            if (State == WolfState.Stunned) return;
            investigatingNoise = true;
            NoiseInvestigationsStarted++;
            Enter(WolfState.Investigate);
        }

        private void Update()
        {
            if (Time.timeScale <= 0f || State == WolfState.Death || !agent.isOnNavMesh) return;
            if (health.IsDead) { Die(); return; }
            if (State == WolfState.Stunned)
            {
                if (Time.time >= stunUntil) Enter(WolfState.Search);
                return;
            }

            bool visible = CanSeeTarget();
            if (visible)
            {
                lastSeen = Time.time;
                lastKnown = player.transform.position;
                if (State != WolfState.Attack && State != WolfState.Chase) Enter(WolfState.Chase);
            }
            switch (State)
            {
                case WolfState.Idle:
                    if (Time.time >= stateUntil) Enter(WolfState.Patrol);
                    break;
                case WolfState.Patrol:
                case WolfState.Return:
                    if (Arrived())
                    {
                        patrolIndex = patrolPoints.Length == 0 ? 0 : (patrolIndex + 1) % patrolPoints.Length;
                        Enter(WolfState.Idle);
                    }
                    break;
                case WolfState.Investigate:
                    if (Arrived() || Time.time >= stateUntil)
                    {
                        // Only a complete path that ended at the point counts as reaching it. Otherwise search
                        // around the closest reachable spot it got to.
                        ReachedInvestigationPoint = !goalUnreachable && Arrived() &&
                            Vector3.ProjectOnPlane(lastKnown - transform.position, Vector3.up).magnitude <= 1f;
                        searchHere = !ReachedInvestigationPoint;
                        Enter(WolfState.Search);
                    }
                    break;
                case WolfState.Chase:
                    if (!targetHealth || targetHealth.IsDead ||
                        (!visible && Time.time - lastSeen >= loseTargetAfter) ||
                        Vector3.Distance(transform.position, player.transform.position) > maximumChaseRange)
                    {
                        Enter(WolfState.Search);
                        break;
                    }
                    if (visible && DistanceToTarget() <= attackRange && Time.time >= nextAttack)
                        Enter(WolfState.Attack);
                    else if (Time.time >= nextRepath)
                    {
                        Move(lastKnown, chaseSpeed);
                        nextRepath = Time.time + 0.15f;
                    }
                    break;
                case WolfState.Attack:
                    FaceTarget();
                    if (!biteApplied && Time.time >= biteStarted + biteDuration * biteImpactFraction)
                    {
                        biteApplied = true;
                        BiteContact?.Invoke(); // Notification only (audio); the bite resolves exactly as before.
                        if (targetHealth && !targetHealth.IsDead && DistanceToTarget() <= attackRange && CanSeeTarget())
                        {
                            // Capture the impact cargo before health events can end the mission.
                            CargoItem carried = noiseSource ? noiseSource.CarriedCargo : null;
                            targetHealth.ApplyDamageFrom(biteDamage, transform.position - player.transform.position);
                            if (noiseSource) noiseSource.ApplyCarriedImpact(carried, cargoBiteDamage, gripLoss);
                        }
                    }
                    if (Time.time >= biteStarted + biteDuration) Enter(WolfState.Chase);
                    break;
                case WolfState.Search:
                    if (Time.time >= stateUntil) Enter(WolfState.Return);
                    else if (Arrived() && Time.time >= nextRepath)
                    {
                        // Throttled, so an unplannable search point is never re-requested every frame.
                        nextRepath = Time.time + .5f;
                        Vector2 offset = Random.insideUnitCircle * 1.5f;
                        Move(searchCenter + new Vector3(offset.x, 0, offset.y), patrolSpeed);
                    }
                    break;
            }
            Unstick();
        }

        /// <summary>Stuck detection while the wolf expects to travel: re-plan once, then fall back to the
        /// natural next state. Attacks, idles, stuns and arrivals are never treated as stuck.</summary>
        private void Unstick()
        {
            bool moving = State is WolfState.Patrol or WolfState.Return or WolfState.Investigate or WolfState.Search or WolfState.Chase &&
                !agent.isStopped && agent.hasPath && !agent.pathPending &&
                agent.remainingDistance > agent.stoppingDistance + .4f;
            if (!stuck.Check(agent, moving)) return;
            NavigationRecoveries++;
            if (++stuckStrikes == 1) { Move(agent.destination, agent.speed); return; }
            switch (State)
            {
                case WolfState.Investigate: searchHere = true; Enter(WolfState.Search); break;
                case WolfState.Search: Enter(WolfState.Return); break;
                case WolfState.Chase: Enter(WolfState.Search); break;
                default: Enter(WolfState.Idle); break;
            }
        }

        private bool CanSeeTarget()
        {
            if (!player || !player.enabled || !targetHealth || targetHealth.IsDead ||
                Vector3.Distance(transform.position, player.transform.position) > detectionRange) return false;
            Vector3 eye = transform.position + Vector3.up * 0.8f;
            // Walls and props block sight; its own body, the survivor and other living monsters do not.
            return MonsterNavigation.Clear(eye, player.transform.position, transform, player.transform, monstersBlock: false);
        }

        private void Enter(WolfState state)
        {
            State = state;
            stuckStrikes = 0;
            stuck.Reset();
            switch (state)
            {
                case WolfState.Idle:
                    agent.isStopped = true;
                    stateUntil = Time.time + patrolPause;
                    Animate("Idle");
                    break;
                case WolfState.Patrol:
                case WolfState.Return:
                    Vector3 destination = patrolPoints.Length > 0 && patrolPoints[patrolIndex]
                        ? patrolPoints[patrolIndex].position : home;
                    Move(destination, patrolSpeed);
                    Animate("Walk");
                    break;
                case WolfState.Investigate:
                    // Gunshots are investigated with purpose; the spawn approach keeps the patrol pace.
                    float pace = investigatingNoise ? investigateSpeed : patrolSpeed;
                    Move(lastKnown, pace);
                    // Long enough to reach a distant spawn-area or gunshot point (spawns are up to 26 m away).
                    stateUntil = Time.time + Mathf.Max(10f, Vector3.Distance(transform.position, lastKnown) / Mathf.Max(.1f, pace) * 1.5f + 2f);
                    Animate("Walk");
                    break;
                case WolfState.Chase:
                    Move(lastKnown, chaseSpeed);
                    Animate("Run");
                    break;
                case WolfState.Attack:
                    agent.isStopped = true;
                    biteStarted = Time.time;
                    nextAttack = Time.time + Mathf.Max(attackCooldown, biteDuration);
                    biteApplied = false;
                    Animate("Bite", true);
                    break;
                case WolfState.Search:
                    // Search where it actually got to when the investigated point was out of reach.
                    searchCenter = searchHere ? transform.position : lastKnown;
                    searchHere = false;
                    Move(searchCenter, patrolSpeed);
                    stateUntil = Time.time + searchDuration;
                    Animate("Walk");
                    break;
            }
        }

        private void Move(Vector3 point, float speed)
        {
            agent.isStopped = false;
            agent.speed = speed;
            agent.stoppingDistance = State == WolfState.Chase ? attackRange * 0.8f : 0.2f;
            // Complete paths are walked as before; a partial path walks to the closest reachable point and is flagged
            // as unreachable; an invalid path leaves the wolf where it is (arrival then ends the state normally).
            bool ok = MonsterNavigation.TrySetPath(agent, point, navPath, out _, out bool partial);
            if (!ok) agent.ResetPath();
            bool unreachable = !ok || partial;
            if (unreachable && State != WolfState.Chase) UnreachableGoals++;
            goalUnreachable = unreachable;
        }

        private bool Arrived() => !agent.pathPending && (!agent.hasPath || agent.remainingDistance <= 0.25f);
        private float DistanceToTarget() => Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up).magnitude;

        private void FaceTarget()
        {
            if (!player) return;
            Vector3 direction = Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up);
            if (direction.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 500f * Time.deltaTime);
        }

        private void Animate(string state, bool restart = false)
        {
            if (!animator || (!restart && animationName == state)) return;
            animationName = state;
            animator.CrossFadeInFixedTime(state, 0.08f, 0, 0f);
        }

        private void Die()
        {
            State = WolfState.Death;
            biteApplied = true;
            if (agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
            // The approved pack has no death clip. Freeze idle and tip the visual as a clear corpse placeholder.
            if (animator)
            {
                animator.Play("Idle");
                animator.speed = 0f;
                animator.transform.localRotation *= Quaternion.Euler(0, 0, 75);
            }
            foreach (var collider in GetComponents<Collider>()) collider.enabled = false;
        }
    }
}
