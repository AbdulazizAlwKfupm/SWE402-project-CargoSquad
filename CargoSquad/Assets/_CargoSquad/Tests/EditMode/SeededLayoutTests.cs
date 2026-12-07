#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CargoSquad.AI;
using CargoSquad.Maps;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CargoSquad.Tests
{
    public sealed class SeededLayoutTests
    {
        static readonly string[] FixedForSafety = { "deployment-checkpoint", "security-fence-end", "security-fence-corner", "air-operations-support" };
        Scene scene;
        SeededMapGenerator generator;
        SeededLayoutPlanner planner;
        [SetUp] public void Load()
        {
            scene = EditorSceneManager.OpenScene("Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity", OpenSceneMode.Additive);
            generator = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SeededMapGenerator>(true)).Single();
            planner = new SeededLayoutPlanner(generator.CreateCatalog());
        }
        [TearDown] public void Close() { if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }

        /// <summary>Applies a plan to the scene's real module instances (as the runtime generator does) and reads the
        /// resulting world transforms back. The scene is closed without saving.</summary>
        Dictionary<string, Vector3> Apply(SeededLayoutPlan plan)
        {
            var poses = plan.Poses; var world = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            foreach (var b in generator.Bindings)
            {
                var pose = poses[planner.Catalog.Index(b.placementId)];
                b.module.transform.SetPositionAndRotation(pose.Position, Quaternion.Euler(0, pose.Yaw, 0));
                world[b.placementId] = b.module.transform.position;
            }
            var host = generator.Bindings.Single(b => b.placementId == plan.CargoHostId).module;
            var socket = host.Sockets.Single(s => s.id == SeededLayoutCatalog.CargoSocketId);
            world["mission-cargo"] = host.transform.TransformPoint(socket.position);
            return world;
        }
        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        int MovedMajor(Dictionary<string, Vector3> a, Dictionary<string, Vector3> b)
        {
            // Type-aware: a module only counts if no module of the same catalogue type stands within 2 m in the other layout.
            string Type(string id) => planner.Catalog.Modules[planner.Catalog.Index(id)].CatalogueId;
            return SeededLayoutSlots.Major.Count(id => !SeededLayoutSlots.Major.Any(o => Type(o) == Type(id) && Flat(a[id] - b[o]) < 2f));
        }

        [Test] public void SameSeedReproducesEveryPoseCargoAndSignatureAcrossCallsAndCulture()
        {
            var first = planner.Generate(101); planner.Generate(202);
            var culture = CultureInfo.CurrentCulture; SeededLayoutPlan again;
            try
            {
                // Build the second catalogue from the untouched authored scene, as the runtime does before moving anything.
                CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
                again = new SeededLayoutPlanner(generator.CreateCatalog()).Generate(101);
            }
            finally { CultureInfo.CurrentCulture = culture; }
            Assert.That(again.Signature, Is.EqualTo(first.Signature));
            Assert.That(again.CargoHostId, Is.EqualTo(first.CargoHostId));
            Assert.That(again.CargoPosition, Is.EqualTo(first.CargoPosition));
            var firstWorld = Apply(first); var againWorld = Apply(again);
            foreach (var key in firstWorld.Keys) Assert.That(Vector3.Distance(firstWorld[key], againWorld[key]), Is.LessThan(.0001f), key);
        }

        [Test] public void ApprovedSeedsProduceVisiblyDifferentWorldTransformsAndCargoSockets()
        {
            var plans = new[] { 101, 202, 303 }.Select(planner.Generate).ToArray();
            var worlds = plans.Select(Apply).ToArray();
            foreach (var plan in plans)
            {
                Assert.That(plan.UsedFallback, Is.False, plan.Seed.ToString());
                Assert.That(planner.Validate(plan, out string reason), Is.True, plan.Seed + ": " + reason);
            }
            for (int i = 0; i < 3; i++) for (int j = i + 1; j < 3; j++)
                Assert.That(MovedMajor(worlds[i], worlds[j]), Is.GreaterThanOrEqualTo(6), plans[i].Seed + " vs " + plans[j].Seed);
            // Each approved seed stores the cargo in a different indoor room. (Identical warehouses can stand in the same block on
            // different seeds; consecutive deployments additionally move the cargo at least 4 m, see the session tests.)
            Assert.That(plans.Select(p => p.CargoHostId).Distinct().Count(), Is.EqualTo(3), "Different indoor cargo bays");
        }

        [Test] public void VariedSeedsStayValidMoveEveryMajorFamilyAndUseEveryCargoSocket()
        {
            var plans = Enumerable.Range(0, 64).Select(i => i * 7919 - 100000).Concat(new[] { 101, 202, 303, int.MinValue, int.MaxValue }).Select(planner.Generate).ToArray();
            var rows = new List<string> { "seed,fallback,attempts,cargo_host,cargo_x,cargo_z,signature" };
            foreach (var plan in plans)
            {
                Assert.That(planner.Validate(plan, out string reason), Is.True, plan.Seed + ": " + reason);
                rows.Add(string.Join(",", plan.Seed, plan.UsedFallback, plan.Attempts, plan.CargoHostId,
                    plan.CargoPosition.x.ToString("0.###", CultureInfo.InvariantCulture), plan.CargoPosition.z.ToString("0.###", CultureInfo.InvariantCulture), plan.Signature));
            }
            Directory.CreateDirectory("ValidationResults/FinalMapPolish"); File.WriteAllLines("ValidationResults/FinalMapPolish/seed-sample.csv", rows);
            Assert.That(plans.Count(p => !p.UsedFallback), Is.GreaterThan(60), "Avoid silently collapsing seeds to the fallback pair.");
            Assert.That(plans.Select(p => p.CargoHostId).Distinct().Count(), Is.EqualTo(planner.Catalog.CargoHosts.Length), "Every indoor cargo bay is used");
            // Bays sit in both cargo-safe regions of the map (north-centre and south blocks), not one fixed area.
            Assert.That(plans.Any(p => p.CargoPosition.z > 5) && plans.Any(p => p.CargoPosition.z < -10), Is.True, "Cargo uses both safe regions");
            foreach (var id in SeededLayoutSlots.Major)
            {
                int i = planner.Catalog.Index(id);
                int places = plans.Select(p => p.Poses[i].Position).Select(v => new Vector2Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.z))).Distinct().Count();
                Assert.That(places, Is.GreaterThanOrEqualTo(3), id + " must visit several validated slots");
            }
            foreach (var id in FixedForSafety.Concat(planner.Catalog.Modules.Where(m => m.Boundary).Select(m => m.PlacementId)))
            {
                int i = planner.Catalog.Index(id);
                Assert.That(plans.All(p => p.Poses[i].Position == planner.Catalog.Modules[i].Baseline.Position), Is.True, id + " stays fixed for safety");
            }
        }

        [Test] public void CargoOnlySpawnsInsideApprovedFloorMarkedIndoorBays()
        {
            var hosts = planner.Catalog.CargoHosts.Select(i => planner.Catalog.Modules[i].PlacementId).ToArray();
            Assert.That(hosts, Is.EquivalentTo(new[] { "bulk-storage-shed", "warehouse-01", "warehouse-02" }));
            var corner = generator.Bindings.Single(b => b.placementId == "west-container-corner").module;
            Assert.That(corner.Sockets.Any(s => s.id == SeededLayoutCatalog.CargoSocketId), Is.False, "The outdoor container corner never holds cargo");
            int a = unchecked((int)SeededLayoutPlanner.FallbackPrefix);
            var seeds = new[] { 101, 202, 303, a, a + 1 }.Concat(Enumerable.Range(0, 24).Select(i => i * 104729 + 17));
            var used = new HashSet<string>();
            foreach (int seed in seeds)
            {
                var plan = planner.Generate(seed); var world = Apply(plan); used.Add(plan.CargoHostId);
                var host = generator.Bindings.Single(b => b.placementId == plan.CargoHostId).module;
                Assert.That(Vector3.Distance(world["mission-cargo"], plan.CargoPosition), Is.LessThan(.002f), seed + ": plan matches the real socket");
                IndoorCargoBay.AssertInside(host, plan.CargoPosition, seed + " " + plan.CargoHostId);
                foreach (var anchor in planner.Catalog.EncounterAnchors)
                    Assert.That(Flat(anchor - plan.CargoPosition), Is.GreaterThanOrEqualTo(SeededLayoutPlanner.MinimumCargoEncounterDistance), seed + ": cargo outside encounter range");
            }
            Assert.That(used, Is.EquivalentTo(hosts), "Every indoor bay is used");
        }

        [Test] public void ReturnedPosesCannotMutateAnAcceptedPlan()
        {
            var plan = planner.Generate(101); var copy = plan.Poses; copy[0] = new LayoutPose(new Vector3(999, 0, 999), 0);
            Assert.That(plan.Poses[0].Position, Is.Not.EqualTo(copy[0].Position));
            Assert.That(plan.Signature, Is.EqualTo(planner.Generate(101).Signature));
        }

        [Test] public void InvalidBoundsRotationsOverlapsAndReservationsAreRejected()
        {
            var baseline = planner.Catalog.Baseline(); int moved = planner.Catalog.Index("bulk-storage-shed");
            var poses = (LayoutPose[])baseline.Clone(); poses[moved] = new LayoutPose(new Vector3(100, 0, 100), 0);
            Assert.That(planner.Validate(poses, out _), Is.False);
            poses = (LayoutPose[])baseline.Clone(); poses[moved] = new LayoutPose(poses[moved].Position, 45);
            Assert.That(planner.Validate(poses, out _), Is.False);
            poses = (LayoutPose[])baseline.Clone(); poses[moved] = new LayoutPose(new Vector3(-24, 0, -17), 0);
            Assert.That(planner.Validate(poses, out _), Is.False);
            poses = (LayoutPose[])baseline.Clone(); poses[moved] = poses[planner.Catalog.Index("warehouse-01")];
            Assert.That(planner.Validate(poses, out _), Is.False);
            Assert.That(planner.Validate(baseline, out string reason), Is.True, reason);
        }

        [Test] public void CertifiedFallbacksAreDeterministicValidAndVisiblyDifferent()
        {
            int a = unchecked((int)SeededLayoutPlanner.FallbackPrefix), b = a + 1;
            var first = planner.Generate(a); var second = planner.Generate(b);
            Assert.That(first.UsedFallback && second.UsedFallback, Is.True);
            Assert.That(planner.Validate(first, out string r1), Is.True, r1); Assert.That(planner.Validate(second, out string r2), Is.True, r2);
            Assert.That(first.Signature, Is.EqualTo(planner.Generate(a + 2).Signature));
            Assert.That(planner.VisiblyDifferent(first, second), Is.True);
            Assert.That(Flat(second.CargoPosition - first.CargoPosition), Is.GreaterThanOrEqualTo(SeededLayoutPlanner.MinimumCargoMove), "Fallback cargo positions differ");
            // Fallback A is the authored baseline, including the original cargo socket.
            Assert.That(first.CargoHostId, Is.EqualTo("warehouse-01"));
            Assert.That(first.CargoPosition, Is.EqualTo(new Vector3(0, .225f, 13.4f)));
            Assert.That(second.CargoHostId, Is.EqualTo("bulk-storage-shed"), "Fallback B uses a different indoor bay");
        }

        [Test] public void ConsecutiveNormalDeploymentsAreAlwaysVisiblyDifferent()
        {
            var session = new DeploymentSeedSession(123456); var seeds = new HashSet<int>(); SeededLayoutPlan previous = null;
            for (int i = 0; i < 48; i++)
            {
                var plan = session.Begin(planner); Assert.That(seeds.Add(plan.Seed), Is.True);
                Assert.That(session.DeploymentCount, Is.EqualTo(i + 1));
                Assert.That(planner.Generate(plan.Seed).Signature, Is.EqualTo(plan.Signature), "History must never change a seed's result.");
                if (previous != null)
                {
                    Assert.That(planner.VisiblyDifferent(plan, previous), Is.True, "deployment " + i);
                    Assert.That(plan.CargoHostId, Is.Not.EqualTo(previous.CargoHostId), "Each redeployment moves the cargo to another indoor bay");
                    Assert.That(planner.VisiblyChangedMajorModules(plan, previous), Is.GreaterThanOrEqualTo(SeededLayoutPlanner.MinimumMovedMajorModules));
                }
                previous = plan;
            }
        }

        [Test] public void PlannerDoesNotConsumeOrResetUnityRandomAndOrderingPrecedesNavigation()
        {
            string before = JsonUtility.ToJson(UnityEngine.Random.state);
            planner.Generate(101); planner.Generate(202);
            Assert.That(JsonUtility.ToJson(UnityEngine.Random.state), Is.EqualTo(before));
            int generation = ((DefaultExecutionOrder)Attribute.GetCustomAttribute(typeof(SeededMapGenerator), typeof(DefaultExecutionOrder))).order;
            int navigation = ((DefaultExecutionOrder)Attribute.GetCustomAttribute(typeof(EnemyNavigation), typeof(DefaultExecutionOrder))).order;
            Assert.That(generation, Is.LessThan(navigation)); Assert.That(navigation, Is.EqualTo(-200));
            Assert.That(generator.MissionCargo, Is.Not.Null, "Scene wires the existing mission cargo to the generator");
        }

        [Test] public void ExplicitDebugReplayIntentionallyReproducesKnownSeedThenNormalDeploymentChangesIt()
        {
            var session = new DeploymentSeedSession(13);
            var first = session.ReplayForDebug(planner, 101); session.ReplayForDebug(planner, 202);
            var replay = session.ReplayForDebug(planner, 101); Assert.That(replay.Signature, Is.EqualTo(first.Signature));
            var next = session.Begin(planner); Assert.That(planner.VisiblyDifferent(next, replay), Is.True);
        }
    }

    /// <summary>Checks, on real scene geometry, that a cargo point sits in an approved enclosed room's marked bay.</summary>
    static class IndoorCargoBay
    {
        public static void AssertInside(EnvironmentModule host, Vector3 cargo, string label)
        {
            Assert.That(SeededLayoutCatalog.IndoorCargoBayTypes, Does.Contain(host.ModuleId), label + ": approved indoor bay type");
            var bay = host.transform.Find("Cargo Bay");
            Assert.That(bay, Is.Not.Null, label + ": floor-marked cargo bay");
            var lines = bay.Cast<Transform>().Where(t => t.name == "Cargo Bay Line").Select(t => t.GetComponent<Renderer>().bounds).ToArray();
            Assert.That(lines.Length, Is.EqualTo(4), label + ": four bay boundary lines");
            var frame = lines[0]; foreach (var line in lines) frame.Encapsulate(line);
            Assert.That(frame.size.x, Is.GreaterThanOrEqualTo(3f), label); Assert.That(frame.size.z, Is.GreaterThanOrEqualTo(3f), label);
            Assert.That(Vector2.Distance(new Vector2(frame.center.x, frame.center.z), new Vector2(cargo.x, cargo.z)), Is.LessThan(.05f), label + ": cargo centred in its marked bay");
            Assert.That(bay.GetComponentInChildren<TMPro.TMP_Text>(true).text, Is.EqualTo("CARGO BAY"), label);
            Physics.SyncTransforms();
            var rotation = Quaternion.Euler(0, host.transform.eulerAngles.y, 0);
            var blockers = Physics.OverlapBox(new Vector3(cargo.x, 1.3f, cargo.z), new Vector3(1.5f, 1f, 1.5f), rotation, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => !c.GetComponentInParent<CargoSquad.Cargo.CargoItem>()).Select(c => c.name).ToArray();
            Assert.That(blockers, Is.Empty, label + ": 3 x 3 m interaction area is clear");
            var socket = host.Sockets.Single(s => s.id == SeededLayoutCatalog.CargoSocketId);
            Vector3 entrance = host.transform.TransformDirection(socket.outward).normalized, side = Vector3.Cross(Vector3.up, entrance);
            var origin = new Vector3(cargo.x, .6f, cargo.z);
            foreach (var wall in new[] { -entrance, side, -side })
                Assert.That(HitsHost(origin, wall, host, 7f), Is.True, label + ": enclosed by the room toward " + wall);
            foreach (float offset in new[] { -1.4f, 0, 1.4f })
                Assert.That(HitsHost(origin + side * offset, entrance, host, 6.5f), Is.False, label + ": clear doorway at least 2.8 m wide");
        }
        static bool HitsHost(Vector3 origin, Vector3 direction, EnvironmentModule host, float range)
            => Physics.RaycastAll(origin, direction, range, ~0, QueryTriggerInteraction.Ignore)
                .Any(h => h.collider.GetComponentInParent<EnvironmentModule>() == host);
    }
}
#endif
