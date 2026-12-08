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
        [Header("Cautious solo retreat")]
        [Tooltip("A visible survivor closer than this makes a lone spitter back away.")]
        [SerializeField, Min(.5f)] float retreatTrigger = 4f;
        [Tooltip("Retreat ends once the survivor is at least this far (hysteresis above the trigger).")]
        [SerializeField, Min(.5f)] float safeDistance = 5.5f;
        [Tooltip("How far each retreat leg tries to move along the navigation surface.")]
        [SerializeField, Min(.5f)] float retreatDistance = 3.5f;
        [Tooltip("Pause before another retreat leg, or before retrying after no safe destination was found.")]
        [SerializeField, Min(0f)] float retreatCooldown = .6f;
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
        /// <summary>Spawned spitters walk to a fixed, approximate encounter area and hold it there (their new home).
        /// They engage only through normal detection (range and line of sight); no forced pursuit.</summary>
        public void ApproachEncounterArea(Vector3 area) { home = area; returnRequested = false; }
        NavMeshAgent agent;
        CapsuleCollider bodyCollider;
        Health health, survivor;
        PlayerController player;
        Vector3 home, aimPoint;
        Quaternion homeRotation;
        float lastHealth, nextPath, nextAttack, recoverAt, immuneUntil;
        bool spent, returnRequested, retreating;
        float retreatUntil, nextRetreat;
        NavMeshPath returnPath, retreatPath;
        static readonly float[] RetreatAngles = { 0f, 35f, -35f, 70f, -70f, 100f, -100f };
        /// <summary>True while backing away from a survivor who came too close.</summary>
        public bool Retreating => retreating;
        /// <summary>Retreat legs started, and searches that found no safe destination (diagnostics).</summary>
        public int RetreatsStarted { get; private set; }
        public int RetreatsBlocked { get; private set; }
        public Vector3 RetreatDestination { get; private set; }
        /// <summary>A lone spitter never presses the attack; nearby engaged allies make it advance to firing range.</summary>
        bool PressAttack => supported;

        [Header("Group support")]
        [Tooltip("Allies within this radius that are fighting the survivor make the spitter advance and press the attack.")]
        [SerializeField, Min(1f)] float supportRadius = 12f;
        [Tooltip("How often nearby support is re-evaluated (seconds).")]
        [SerializeField, Min(.1f)] float supportInterval = .5f;
        [Tooltip("When supported and the survivor slips out of sight, how long to check the last seen spot before giving up.")]
        [SerializeField, Min(0f)] float lastSeenSearch = 3f;
        [Tooltip("Keep at least this far from another spitter's firing position.")]
        [SerializeField, Min(0f)] float allySpacing = 2.5f;
        static readonly System.Collections.Generic.List<AcidSpitterAI> Spitters = new System.Collections.Generic.List<AcidSpitterAI>();
        static readonly System.Collections.Generic.List<Health> Nearby = new System.Collections.Generic.List<Health>(16);
        EnemySpawnDirector director;
        bool supported, seesTarget, hasLastSeen, lastSeenResolved;
        float nextSupportCheck, lastSeenAt;
        Vector3 lastSeen, firingSpot;
        /// <summary>True while nearby support makes this spitter advance (aggressive-support mode).</summary>
        public bool Supported => supported;
        /// <summary>What currently counts as support (diagnostics), and how often the mode has changed.</summary>
        public Object SupportSource { get; private set; }
        public int SupportChanges { get; private set; }
        public Vector3 FiringSpot => firingSpot;
        /// <summary>Read-only: alive, not stunned, and fighting a survivor it can see within its range.</summary>
        public bool InCombat => isActiveAndEnabled && !health.IsDead && State != SpitterState.Stunned && seesTarget;

        /// <summary>Re-evaluates support on a fixed interval. Never counts itself, the dead, the stunned, idle or
        /// investigating wolves, guarding armored creatures, or anything outside the support radius.</summary>
        void EvaluateSupport()
        {
            if (Time.time < nextSupportCheck) return;
            nextSupportCheck = Time.time + supportInterval;
            Object source = null;
            Vector3 at = transform.position;
            float r2 = supportRadius * supportRadius;
            foreach (var other in Spitters)
                if (other != this && other.InCombat && (other.transform.position - at).sqrMagnitude <= r2) { source = other; break; }
            if (!source)
            {
                if (!director) director = FindFirstObjectByType<EnemySpawnDirector>();
                if (director) director.GetActiveEnemies(Nearby);
                else Nearby.Clear();
                foreach (var monster in Nearby)
                {
                    if ((monster.transform.position - at).sqrMagnitude > r2) continue;
                    if (monster.TryGetComponent<MutatedWolfAI>(out var wolf) && wolf.isActiveAndEnabled &&
                        wolf.State is WolfState.Chase or WolfState.Attack) { source = wolf; break; }
                    if (monster.TryGetComponent<ArmoredCreatureAI>(out var armored) && armored.isActiveAndEnabled && armored.Engaged &&
                        armored.State is not (ArmoredState.Stunned or ArmoredState.Death)) { source = armored; break; }
                }
                Nearby.Clear();
            }
            bool now = source;
            SupportSource = source;
            if (now == supported) return;
            supported = now;
            SupportChanges++;
            // Support lost: drop any aggressive destination (a retreat in progress is kept).
            if (!supported && !retreating && State is SpitterState.Run or SpitterState.Walk) StopMoving();
            if (!supported) hasLastSeen = false;
        }

        /// <summary>Supported spitters fire from the preferred band, on their own side of the survivor, spaced from other spitters.</summary>
        Vector3 FiringSpotFor(Vector3 target)
        {
            Vector3 dir = Vector3.ProjectOnPlane(transform.position - target, Vector3.up);
            dir = dir.sqrMagnitude > .01f ? dir.normalized : -transform.forward;
            float band = (preferredNear + preferredFar) * .5f;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            Vector3 fallback = transform.position; bool haveFallback = false;
            foreach (float angle in FiringAngles)
            {
                Vector3 spot = target + Quaternion.Euler(0f, angle, 0f) * dir * band;
                if (!NavMesh.SamplePosition(spot, out var hit, 1.5f, filter)) continue;
                spot = hit.position;
                bool crowded = false;
                foreach (var other in Spitters)
                    if (other != this && other.isActiveAndEnabled &&
                        ((other.firingSpot - spot).sqrMagnitude < allySpacing * allySpacing ||
                         (other.transform.position - spot).sqrMagnitude < allySpacing * allySpacing)) { crowded = true; break; }
                if (crowded) continue;
                // Usable: reachable by a complete path, and the acid would have a clear flight to the survivor
                // (walls and other monsters both stop a glob, so both rule a spot out).
                if (!agent.CalculatePath(spot, spotPath) || spotPath.status != NavMeshPathStatus.PathComplete) continue;
                if (MonsterNavigation.Clear(spot + Vector3.up * 1f, target, transform, player.transform, monstersBlock: true, radius: .15f))
                    return spot;
                if (!haveFallback) { fallback = spot; haveFallback = true; }
            }
            return fallback; // reachable but without a clear shot yet, or simply hold where it stands
        }

        static readonly float[] FiringAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f };
        NavMeshPath spotPath;
        readonly StuckWatch watch = new StuckWatch();
        Vector3 plannedSpot;
        bool spotPlanned;
        float pressBlockedUntil, nextShotCheck;
        /// <summary>Navigation and firing diagnostics (AI Task 5).</summary>
        public int NavigationRecoveries { get; private set; }
        public int UnreachableGoals { get; private set; }
        public int BlockedShots { get; private set; }

        /// <summary>Would a glob from the mouth reach the survivor? Walls and living monsters both stop it.</summary>
        bool ClearShot() => MonsterNavigation.Clear(mouth ? mouth.position : bodyCollider.bounds.center, player.transform.position,
            transform, player.transform, monstersBlock: true, radius: .15f);

        /// <summary>Supported advance: plan a path only when the firing spot changes; an unplannable spot is not
        /// re-requested (the spitter holds and spits for a moment instead).</summary>
        bool AdvanceTo(Vector3 spot)
        {
            if (Time.time < pressBlockedUntil) return false;
            if (!spotPlanned || (spot - plannedSpot).sqrMagnitude > 1f || !agent.hasPath)
            {
                if ((spot - transform.position).sqrMagnitude < .36f) return false;
                if (!MonsterNavigation.TrySetPath(agent, spot, retreatPath, out _, out bool partial, 1.5f) || partial)
                {
                    UnreachableGoals++;
                    StopMoving();
                    pressBlockedUntil = Time.time + 1f;
                    return false;
                }
                spotPlanned = true; plannedSpot = spot;
            }
            agent.updateRotation = true; agent.isStopped = false; agent.speed = moveSpeed;
            Enter(SpitterState.Run);
            return true;
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            bodyCollider = GetComponent<CapsuleCollider>();
            returnPath = new NavMeshPath();
            retreatPath = new NavMeshPath();
            spotPath = new NavMeshPath();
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
            if (!Spitters.Contains(this)) Spitters.Add(this);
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
            Spitters.Remove(this);
            supported = false; seesTarget = false;
            returnRequested = false;
            StopMoving();
        }

        void StopMoving()
        {
            nextPath = 0f;
            spotPlanned = false;
            watch.Reset();
            retreating = false;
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
            if (agent.enabled && agent.isOnNavMesh) agent.velocity = Vector3.zero; // stop a retreat dead, no slide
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
            // Keep sight independent of model facing. The ray starts inside our own capsule. Walls block sight;
            // other living monsters do not (they do block the glob itself; see ClearShot).
            return MonsterNavigation.Clear(bodyCollider.bounds.center, player.transform.position, transform, player.transform,
                monstersBlock: false);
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

        /// <summary>Backs away from a visible survivor who came inside the retreat trigger. One path per leg; a leg ends
        /// at a safe distance, on arrival, or on a time limit, so an unreachable spot is never chased forever.
        /// Returns false when the spitter should stand and fight (no threat, cooling down, or no safe destination).</summary>
        bool Retreat(Vector3 offset, float distance)
        {
            if (retreating)
            {
                bool arrived = !agent.pathPending && agent.remainingDistance <= Mathf.Max(.3f, agent.stoppingDistance);
                if (distance < safeDistance && !arrived && Time.time < retreatUntil) { Enter(SpitterState.Run); return true; }
                StopMoving();
                nextRetreat = Time.time + retreatCooldown;
                return false;
            }
            if (distance >= retreatTrigger || Time.time < nextRetreat) return false;
            // Away from the survivor's currently visible position; then wider angles, then sideways.
            Vector3 from = player.transform.position, away = -offset.normalized;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            float best = distance + .75f; bool found = false; Vector3 target = default;
            foreach (float angle in RetreatAngles)
            {
                Vector3 probe = transform.position + Quaternion.Euler(0f, angle, 0f) * away * retreatDistance;
                if (!NavMesh.SamplePosition(probe, out var hit, 1f, filter) ||
                    !agent.CalculatePath(hit.position, retreatPath) || retreatPath.status != NavMeshPathStatus.PathComplete)
                    continue;
                float length = 0f;
                for (int i = 1; i < retreatPath.corners.Length; i++) length += Vector3.Distance(retreatPath.corners[i - 1], retreatPath.corners[i]);
                float separation = Vector3.ProjectOnPlane(hit.position - from, Vector3.up).magnitude;
                // Reject detours around obstacles and spots that do not actually open the gap.
                if (length > retreatDistance * 1.6f || separation <= best) continue;
                best = separation; target = hit.position; found = true;
                if (angle == 0f && separation >= safeDistance) break;
            }
            if (!found || !agent.CalculatePath(target, retreatPath) || !agent.SetPath(retreatPath))
            {
                RetreatsBlocked++;
                nextRetreat = Time.time + retreatCooldown;
                return false;
            }
            retreating = true; RetreatsStarted++; RetreatDestination = target;
            retreatUntil = Time.time + retreatDistance * 1.6f / moveSpeed + .75f;
            agent.updateRotation = true; agent.isStopped = false; agent.speed = moveSpeed;
            Enter(SpitterState.Run);
            return true;
        }

        bool FinishAction()
        {
            var pose = animator.GetCurrentAnimatorStateInfo(0);
            if (pose.fullPathHash != Clips[(int)State]) return false;
            if (State == SpitterState.SpitWindup && pose.normalizedTime >= 1f)
            {
                // A monster stepping into the line of fire cancels the spit rather than wasting it on (or through) them.
                if (!TargetAlive || !CanSee() || !ClearShot()) { Enter(SpitterState.Idle); return false; }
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
            EvaluateSupport(); // every interval, even mid-attack or stunned, so support never goes stale
            if (State == SpitterState.Stunned && Time.time < recoverAt) return;
            if (State is SpitterState.SpitWindup or SpitterState.SpitAttack or SpitterState.MeleeSwipe or SpitterState.Hurt)
                if (!FinishAction()) return;
            Vector3 offset = TargetAlive ? Vector3.ProjectOnPlane(player.transform.position - transform.position, Vector3.up) : Vector3.zero;
            float distance = offset.magnitude;
            seesTarget = TargetAlive && distance <= detectionRange && CanSee();
            if (!seesTarget)
            {
                retreating = false;
                // Supported: briefly check only the spot it last saw the survivor at (never their live position).
                if (PressAttack && hasLastSeen && Time.time - lastSeenAt < lastSeenSearch &&
                    Vector3.ProjectOnPlane(lastSeen - transform.position, Vector3.up).sqrMagnitude > .36f)
                {
                    if (!lastSeenResolved)
                    {
                        // Plan the hunt once: the remembered spot on the walkable surface, or as close as a path gets.
                        lastSeenResolved = true;
                        if (MonsterNavigation.TrySetPath(agent, lastSeen, retreatPath, out var end, out huntPartial))
                        {
                            lastSeen = end;
                            if (huntPartial) UnreachableGoals++;
                        }
                        else { UnreachableGoals++; hasLastSeen = false; ReturnHome(); return; }
                    }
                    // Reached as close as it can get: the hunt is over.
                    if (huntPartial && MonsterNavigation.AtPathEnd(agent, .4f)) { hasLastSeen = false; ReturnHome(); return; }
                    returnRequested = false;
                    firingSpot = lastSeen;
                    agent.updateRotation = true; agent.isStopped = false; agent.speed = moveSpeed;
                    Enter(SpitterState.Run);
                    Unstick();
                    return;
                }
                hasLastSeen = false;
                firingSpot = transform.position;
                ReturnHome(); // no live knowledge of a hidden survivor: fall back to the encounter area
                Unstick();
                return;
            }
            returnRequested = false;
            lastSeen = player.transform.position; lastSeenAt = Time.time; hasLastSeen = true; lastSeenResolved = false;
            // Too close: retreat first, supported or not.
            if (Retreat(offset, distance)) { firingSpot = RetreatDestination; Unstick(); return; }
            // Alone, the spitter never closes in. Supported, it advances to its firing band between spits
            // (when the spit is ready it stops and fires from where it stands, up to its normal range), and
            // also moves when another monster stands in its line of fire.
            bool lineBlocked = Time.time < shotBlockedUntil;
            if (PressAttack && ((distance > preferredFar && Time.time < nextAttack) || lineBlocked))
            {
                firingSpot = FiringSpotFor(player.transform.position);
                if (AdvanceTo(firingSpot)) { Unstick(); return; }
            }
            firingSpot = transform.position;
            StopMoving();
            if (distance > .01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(offset), 320f * Time.deltaTime);
            if (Time.time >= nextAttack && Vector3.Angle(transform.forward, offset) < 18f)
            {
                if (distance <= meleeReach) Enter(SpitterState.MeleeSwipe);
                else if (Time.time >= nextShotCheck)
                {
                    // Never spit into a wall or another monster: hold (solo) or reposition (supported) instead.
                    nextShotCheck = Time.time + .2f;
                    if (ClearShot()) Enter(SpitterState.SpitWindup);
                    else { BlockedShots++; shotBlockedUntil = Time.time + 1f; Enter(SpitterState.Idle); }
                }
                else Enter(SpitterState.Idle);
            }
            else Enter(SpitterState.Idle);
        }

        float shotBlockedUntil;
        bool huntPartial;

        /// <summary>Stuck while travelling (not attacking, stunned, or deliberately still): stop, pause retreats and
        /// advances briefly, and let the normal logic plan afresh. Never teleports and never retries every frame.</summary>
        void Unstick()
        {
            bool travelling = State is SpitterState.Run or SpitterState.Walk && !agent.isStopped && agent.hasPath &&
                !agent.pathPending && agent.remainingDistance > agent.stoppingDistance + .4f;
            if (!watch.Check(agent, travelling)) return;
            NavigationRecoveries++;
            StopMoving();
            returnRequested = false;
            nextRetreat = Time.time + retreatCooldown;
            pressBlockedUntil = Time.time + 1.5f;
            hasLastSeen = false;
        }
    }
}
