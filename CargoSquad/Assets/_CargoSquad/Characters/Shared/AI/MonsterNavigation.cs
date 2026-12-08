using CargoSquad.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.AI
{
    /// <summary>Small shared helpers for monster navigation reliability and line of sight (AI Task 5).</summary>
    public static class MonsterNavigation
    {
        static readonly RaycastHit[] Hits = new RaycastHit[32];
        /// <summary>Diagnostics: the collider that last blocked a Clear() check.</summary>
        public static Collider LastBlocker { get; private set; }

        /// <summary>Plans a path to <paramref name="goal"/> (snapped to the navmesh) and applies it if it leads anywhere.
        /// Complete: true. Partial: the agent walks to the closest reachable point (<paramref name="end"/>) and
        /// <paramref name="partial"/> is set. Invalid or off-mesh: nothing is applied, returns false.</summary>
        public static bool TrySetPath(NavMeshAgent agent, Vector3 goal, NavMeshPath buffer, out Vector3 end, out bool partial,
            float snap = 2f)
        {
            end = agent.transform.position; partial = false;
            if (!agent.isOnNavMesh) return false;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (!NavMesh.SamplePosition(goal, out var hit, snap, filter)) return false;
            if (!agent.CalculatePath(hit.position, buffer) || buffer.status == NavMeshPathStatus.PathInvalid || buffer.corners.Length == 0)
                return false;
            partial = buffer.status == NavMeshPathStatus.PathPartial;
            end = buffer.corners[buffer.corners.Length - 1];
            // A partial path that does not get meaningfully closer is useless; do not apply it.
            if (partial && Flat(end - agent.transform.position) < .3f) return false;
            return agent.SetPath(buffer);
        }

        /// <summary>True when the walked path is complete and has reached the end (never true for partial or invalid paths).</summary>
        public static bool ReachedCompleteGoal(NavMeshAgent agent, float tolerance = .3f) =>
            !agent.pathPending && agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete &&
            agent.remainingDistance <= Mathf.Max(tolerance, agent.stoppingDistance);

        /// <summary>True when the agent has stopped making progress on whatever path it has (complete or partial).</summary>
        public static bool AtPathEnd(NavMeshAgent agent, float tolerance = .3f) =>
            !agent.pathPending && (!agent.hasPath || agent.remainingDistance <= Mathf.Max(tolerance, agent.stoppingDistance));

        /// <summary>Line of sight that ignores the looker, the target and other living monsters' bodies, but is blocked
        /// by walls, props and any other solid scenery. Dead monsters disable their colliders, so corpses never block.
        /// With <paramref name="monstersBlock"/> a living monster in the way also blocks (used for projectile shots).</summary>
        public static bool Clear(Vector3 from, Vector3 to, Transform self, Transform target, bool monstersBlock, float radius = 0f)
        {
            Vector3 direction = to - from;
            float length = direction.magnitude;
            if (length < .001f) return true;
            direction /= length;
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(from, radius, direction, Hits, length, ~0, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(from, direction, Hits, length, ~0, QueryTriggerInteraction.Ignore);
            if (count == Hits.Length) return false; // too cluttered to judge: assume blocked
            for (int i = 0; i < count; i++)
            {
                var t = Hits[i].collider.transform;
                if (t.IsChildOf(self) || (target && t.IsChildOf(target))) continue;
                if (!monstersBlock && IsLivingMonster(Hits[i].collider)) continue;
                LastBlocker = Hits[i].collider;
                return false;
            }
            return true;
        }

        public static bool IsLivingMonster(Collider collider)
        {
            var stunnable = collider.GetComponentInParent<IStunnable>();
            if (stunnable == null) return false;
            var health = ((Component)stunnable).GetComponent<Health>();
            return health && !health.IsDead;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }

    /// <summary>Cheap stuck detector: samples progress every half second while the owner expects to be moving.
    /// Progress means the remaining path actually shrinking, so pushing against a wall and circling an
    /// unreachable goal (walking but never getting closer) are both caught.</summary>
    public sealed class StuckWatch
    {
        readonly float window, minProgress;
        float best, since, nextSample;
        bool armed;

        public StuckWatch(float window = 1.5f, float minProgress = .25f) { this.window = window; this.minProgress = minProgress; }

        public void Reset() => armed = false;

        /// <summary>Call every frame. Returns true once when, while <paramref name="expectMoving"/>, the remaining
        /// path has not shrunk by the minimum over the window. Deliberate pauses should pass false.</summary>
        public bool Check(NavMeshAgent agent, bool expectMoving)
        {
            if (!expectMoving) { armed = false; return false; }
            float remaining = agent.remainingDistance;
            if (!armed) { armed = true; best = remaining; since = Time.time; nextSample = Time.time + .5f; return false; }
            if (Time.time < nextSample) return false;
            nextSample = Time.time + .5f;
            if (remaining <= best - minProgress) { best = remaining; since = Time.time; return false; }
            if (Time.time - since < window) return false;
            armed = false;
            return true;
        }
    }
}
