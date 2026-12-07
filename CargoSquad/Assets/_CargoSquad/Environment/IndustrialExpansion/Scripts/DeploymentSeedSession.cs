using System;
using System.Collections.Generic;
using UnityEngine;

namespace CargoSquad.Maps
{
    /// <summary>Seed selection is independent of layout generation. A replay never depends on session history.</summary>
    public sealed class DeploymentSeedSession
    {
        uint cursor;
        readonly HashSet<int> used = new HashSet<int>();
        public int DeploymentCount { get; private set; }
        public SeededLayoutPlan Current { get; private set; }
        public DeploymentSeedSession(uint initialSeed) { cursor = initialSeed; }
        public SeededLayoutPlan Begin(SeededLayoutPlanner planner) => Select(planner, null);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public SeededLayoutPlan ReplayForDebug(SeededLayoutPlanner planner, int seed) => Select(planner, seed);
#endif
        SeededLayoutPlan Select(SeededLayoutPlanner planner, int? explicitDebugReplay)
        {
            SeededLayoutPlan selected = null;
            if (explicitDebugReplay.HasValue) selected = planner.Generate(explicitDebugReplay.Value);
            else
            {
                while (selected == null)
                {
                    cursor = unchecked(cursor + 0x9E3779B9u);
                    int seed = unchecked((int)cursor);
                    if (SeededLayoutPlanner.IsCertifiedSeed(seed) || used.Contains(seed)) continue;
                    var candidate = planner.Generate(seed);
                    if (Different(planner, candidate)) selected = candidate;
                }
                // Keep searching ordinary deterministic seeds when the stricter transition rules reject a candidate.
                // A fixed fallback pair cannot cover every combination of previous cargo host and extraction slot.
            }
            used.Add(selected.Seed); Current = selected; DeploymentCount++;
            return selected;
        }
        // A redeployment must be visibly new: several major modules and the cargo move in world space, not just the hash.
        bool Different(SeededLayoutPlanner planner, SeededLayoutPlan candidate) => Current == null ||
            (candidate.Seed != Current.Seed && candidate.Signature != Current.Signature && planner.VisiblyDifferent(candidate, Current));
    }

    public static class DeploymentSeeds
    {
        static DeploymentSeedSession session;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static int? replayNext;
        public static void ReplayNextForDebug(int seed) => replayNext = seed;
#endif
        /// <summary>True when the most recent deployment used an explicit debug replay seed.</summary>
        public static bool LastWasReplay { get; private set; }
        public static DeploymentSeedSession Session => session ?? (session = new DeploymentSeedSession(unchecked((uint)DateTime.UtcNow.Ticks)));
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetSession()
        {
            session = null; LastWasReplay = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            replayNext = null;
#endif
        }
        public static SeededLayoutPlan Begin(SeededLayoutPlanner planner, int? inspectorReplay)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var replay = replayNext ?? inspectorReplay; replayNext = null; LastWasReplay = replay.HasValue;
            return replay.HasValue ? Session.ReplayForDebug(planner, replay.Value) : Session.Begin(planner);
#else
            LastWasReplay = false;
            return Session.Begin(planner);
#endif
        }
    }
}
