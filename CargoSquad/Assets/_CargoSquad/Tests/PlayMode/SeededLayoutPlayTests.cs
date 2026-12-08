#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CargoSquad.AI;
using CargoSquad.Bunker;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Maps;
using CargoSquad.Missions;
using CargoSquad.Player;
using CargoSquad.UI;
using CargoSquad.Visuals;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CargoSquad.Tests
{
    /// <summary>Verifies the seeded layout through the real loaded scene: world-space module and cargo transforms,
    /// navigation built from the moved geometry, and complete Heavy/Medic missions on several layouts.</summary>
    public sealed class SeededLayoutPlayTests
    {
        const string ScenePath = "Assets/_CargoSquad/Scenes/Main/IndustrialExpansionLargePrototype.unity";
        const string EvidenceFolder = "ValidationResults/FinalMapPolish";
        const string CargoKey = "mission-cargo";
        static readonly int[] ApprovedSeeds = { 101, 202, 303 };
        Keyboard keyboard;
        Gamepad gamepad;
        Rigidbody body;
        CargoInteractor carrier;
        CargoExtraction mission;
        SeededMapGenerator generator;

        struct WorldPose { public Vector3 Position; public float Yaw; }

        string previousSave;
        [SetUp] public void Reset()
        {
            previousSave = BunkerRepository.FilePathOverride;
            BunkerRepository.FilePathOverride = Path.Combine(Application.temporaryCachePath, "Layout-validation-" + Guid.NewGuid() + ".json");
            DeploymentSeeds.ResetSession();
        }
        [UnityTearDown] public IEnumerator Cleanup()
        {
            BunkerRepository.FilePathOverride = previousSave;
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (gamepad != null && gamepad.added) InputSystem.RemoveDevice(gamepad);
            keyboard = null; gamepad = null;
            Time.timeScale = 1; yield return null;
        }

        IEnumerator Load(int? replay)
        {
            int before = DeploymentSeeds.Session.DeploymentCount;
            if (replay.HasValue) DeploymentSeeds.ReplayNextForDebug(replay.Value);
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            generator = Object.FindFirstObjectByType<SeededMapGenerator>();
            Assert.That(DeploymentSeeds.Session.DeploymentCount, Is.EqualTo(before + 1), "Exactly one generation per deployment");
            AssertLoadedDeployment();
            if (replay.HasValue) Assert.That(generator.Plan.Seed, Is.EqualTo(replay.Value));
            Assert.That(generator.UsedDebugReplay, Is.EqualTo(replay.HasValue));
        }

        void AssertLoadedDeployment()
        {
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(ScenePath));
            Assert.That(Object.FindObjectsByType<SeededMapGenerator>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            carrier = Object.FindFirstObjectByType<CargoInteractor>(); body = carrier.GetComponent<Rigidbody>();
            mission = Object.FindFirstObjectByType<CargoExtraction>();
            if (keyboard == null || !keyboard.added) keyboard = InputSystem.AddDevice<Keyboard>();
            if (gamepad == null || !gamepad.added) gamepad = InputSystem.AddDevice<Gamepad>();
            Assert.That(generator.Generated && generator.NavigationReady, Is.True, "Generation and final navigation before deployment");
            Assert.That(Time.timeScale, Is.Zero);
            // Two authored packages share one extraction authority/trigger, soundscape and helicopter loop.
            Assert.That(Object.FindObjectsByType<CargoItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(2), "Primary and secret packages from the shared-loot integration");
            Assert.That(Object.FindObjectsByType<CargoExtraction>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<ExtractionMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<IndustrialSoundscape>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<IndustrialLoopEmitter>(FindObjectsSortMode.None).Count(e => e.Kind == IndustrialLoopEmitter.Role.Helicopter), Is.EqualTo(1));
            var director = Object.FindFirstObjectByType<EnemySpawnDirector>();
            Assert.That(director, Is.Not.Null);
            foreach (var type in new[] { typeof(MutatedWolfAI), typeof(ArmoredCreatureAI), typeof(AcidSpitterAI) })
                Assert.That(director.Entries.Any(e => e.prefab && e.prefab.GetComponent(type)), Is.True, type.Name + " approved encounter prefab");
            Assert.That(director.AliveCount, Is.Zero, "Selection has no spawned encounters");
            foreach (var agent in Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None)) Assert.That(agent.isOnNavMesh, Is.True, agent.name);
            // The live scene objects sit exactly where the plan says; the cargo is the one existing instance at its socket.
            var poses = generator.Plan.Poses;
            foreach (var binding in generator.Bindings)
            {
                var pose = poses[generator.Catalog.Index(binding.placementId)];
                Assert.That(Vector3.Distance(binding.module.transform.position, pose.Position), Is.LessThan(.0001f), binding.placementId);
                Assert.That(Mathf.DeltaAngle(binding.module.transform.eulerAngles.y, pose.Yaw), Is.EqualTo(0).Within(.01f), binding.placementId);
            }
            Assert.That(generator.FloorRoutes.Main[0], Is.EqualTo(new Vector3(-24, 0, -17)));
            Assert.That(generator.FloorRoutes.Main.Last(), Is.EqualTo(generator.ExtractionGroup.position));
            Assert.That(generator.FloorRoutes.Branches.Count, Is.EqualTo(3));
            Assert.That(generator.FloorRoutes.GetComponentsInChildren<Collider>(), Is.Empty);
            var pad = generator.Bindings.Single(b => b.placementId == "helicopter-landing-pad").module.transform;
            var heli = generator.Bindings.Single(b => b.placementId == "extraction-helicopter").module.transform;
            var marker = Object.FindFirstObjectByType<ExtractionMarker>();
            foreach (var t in new[] { heli, mission.transform, marker.transform })
            {
                Assert.That(Flat(t.position - pad.position), Is.LessThan(.001f));
                Assert.That(t.parent, Is.SameAs(generator.ExtractionGroup));
            }
            foreach (var branch in generator.FloorRoutes.Branches) CompletePath(generator.FloorRoutes.Main[0], branch.Last());
            var cargo = generator.MissionCargo;
            Assert.That(cargo, Is.Not.Null);
            Assert.That(Vector3.Distance(cargo.transform.position, generator.Plan.CargoPosition), Is.LessThan(.0001f));
            // The cargo sits inside an approved enclosed room, centred in its floor-marked 3 x 3 m bay with a clear doorway.
            var host = generator.Bindings.Single(b => b.placementId == generator.Plan.CargoHostId).module;
            IndoorCargoBay.AssertInside(host, cargo.transform.position, "seed " + generator.Plan.Seed + " " + generator.Plan.CargoHostId);
            Assert.That((CargoItem)new UnityEditor.SerializedObject(carrier).FindProperty("cargo").objectReferenceValue, Is.SameAs(cargo));
            Assert.That((CargoItem)new UnityEditor.SerializedObject(mission).FindProperty("primaryCargo").objectReferenceValue, Is.SameAs(cargo));
            // Navigation was built after the geometry moved: routes to the selected cargo are complete and solid module
            // walls at their generated positions are not walkable at ground level.
            var points = generator.Planner.RequiredPoints(generator.Plan);
            foreach (var point in points.Skip(1)) CompletePath(points[0], point);
            foreach (var id in new[] { "warehouse-01", "warehouse-02", "bulk-storage-shed", "power-room", "security-office" })
            {
                var module = generator.Bindings.Single(b => b.placementId == id).module;
                var wall = module.GetComponentsInChildren<BoxCollider>().Where(b => !b.isTrigger && b.bounds.size.y > 2.5f).OrderByDescending(b => b.bounds.size.x * b.bounds.size.z).First();
                var ground = new Vector3(wall.bounds.center.x, 0, wall.bounds.center.z);
                // Box sources bake sealed islands inside large solid volumes, so the check is reachability from deployment:
                // had navigation been built before the move, this generated position would still be open, reachable yard.
                bool reachable = false;
                if (NavMesh.SamplePosition(ground, out var hit, .3f, NavMesh.AllAreas) && hit.position.y < .3f && NavMesh.SamplePosition(points[0], out var start, .65f, NavMesh.AllAreas))
                {
                    var route = new NavMeshPath();
                    reachable = NavMesh.CalculatePath(start.position, hit.position, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete;
                }
                Assert.That(reachable, Is.False, id + " solid geometry must block ground navigation at its generated position " + ground);
            }
        }

        static void CompletePath(Vector3 a, Vector3 b)
        {
            Assert.That(NavMesh.SamplePosition(a, out var from, .65f, NavMesh.AllAreas), Is.True, a.ToString());
            Assert.That(NavMesh.SamplePosition(b, out var to, .65f, NavMesh.AllAreas), Is.True, b.ToString());
            var path = new NavMeshPath(); Assert.That(NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path), Is.True);
            Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete), a + " -> " + b);
        }

        Dictionary<string, WorldPose> Snapshot()
        {
            var result = generator.Bindings.ToDictionary(b => b.placementId, b => new WorldPose { Position = b.module.transform.position, Yaw = b.module.transform.eulerAngles.y }, StringComparer.Ordinal);
            var cargo = generator.MissionCargo.transform;
            result.Add(CargoKey, new WorldPose { Position = cargo.position, Yaw = cargo.eulerAngles.y });
            return result;
        }
        /// <summary>Major modules in <paramref name="a"/> with no module of the same catalogue type within 2 m in
        /// <paramref name="b"/>: rotations and swaps of identical copies (warehouse-01/02) do not count.</summary>
        int MovedMajor(Dictionary<string, WorldPose> a, Dictionary<string, WorldPose> b)
        {
            string Type(string id) => generator.Catalog.Modules[generator.Catalog.Index(id)].CatalogueId;
            return SeededLayoutSlots.Major.Count(id => !SeededLayoutSlots.Major.Any(other => Type(other) == Type(id) && Flat(a[id].Position - b[other].Position) < 2f && Mathf.Abs(Mathf.DeltaAngle(a[id].Yaw, b[other].Yaw)) < 1));
        }
        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        [UnityTest] public IEnumerator SameDebugSeedReproducesIdenticalWorldTransformsAndCargo()
        {
            yield return Load(101); var first = Snapshot(); string host = generator.Plan.CargoHostId;
            yield return Load(202);
            yield return Load(101); var again = Snapshot();
            Assert.That(generator.Plan.CargoHostId, Is.EqualTo(host));
            Assert.That(again.Keys, Is.EquivalentTo(first.Keys));
            foreach (var key in first.Keys)
            {
                Assert.That(Vector3.Distance(first[key].Position, again[key].Position), Is.LessThan(.0001f), key);
                Assert.That(Mathf.DeltaAngle(first[key].Yaw, again[key].Yaw), Is.EqualTo(0).Within(.01f), key);
            }
        }

        [UnityTest] public IEnumerator ApprovedSeedsProduceVisiblyDifferentWorldLayoutsWithEvidence()
        {
            var snapshots = new List<Dictionary<string, WorldPose>>(); var hosts = new List<string>(); var images = new List<Texture2D>(); var rooms = new List<Texture2D>();
            try
            {
                foreach (int seed in ApprovedSeeds)
                {
                    yield return Load(seed);
                    Assert.That(generator.Plan.UsedFallback, Is.False, "Approved seeds must be real generated layouts");
                    snapshots.Add(Snapshot()); hosts.Add(generator.Plan.CargoHostId);
                    var image = new Texture2D(2, 2); images.Add(image);
                    yield return Capture(new Vector3(0, 80, 0), 25.5f, 1500, 1200, generator.Plan.CargoPosition, image);
                    File.WriteAllBytes(EvidenceFolder + "/seed-" + seed + "-full-map.png", image.EncodeToPNG());
                    // Close-up of the selected cargo room: same camera rotation, orthographic size and resolution for every seed.
                    var room = new Texture2D(2, 2); rooms.Add(room); var cargoAt = generator.Plan.CargoPosition;
                    yield return Capture(new Vector3(cargoAt.x, 40, cargoAt.z), 7f, 1000, 1000, null, room);
                    File.WriteAllBytes(EvidenceFolder + "/seed-" + seed + "-cargo-room.png", room.EncodeToPNG());
                    File.AppendAllText(EvidenceFolder + "/runtime-log.txt", generator.Describe() + Environment.NewLine);
                }
                WriteContactSheet(images, EvidenceFolder + "/seeds-101-202-303-contact-sheet.png");
                WriteContactSheet(rooms, EvidenceFolder + "/seeds-101-202-303-cargo-rooms.png");
                WriteTransformTable(snapshots, hosts);
                for (int i = 0; i < snapshots.Count; i++) for (int j = i + 1; j < snapshots.Count; j++)
                {
                    string pair = ApprovedSeeds[i] + " vs " + ApprovedSeeds[j];
                    int changed = MovedMajor(snapshots[i], snapshots[j]);
                    File.AppendAllText(EvidenceFolder + "/runtime-log.txt", "visibly changed major modules " + pair + ": " + changed + " of " + SeededLayoutSlots.Major.Length + Environment.NewLine);
                    Assert.That(changed, Is.GreaterThanOrEqualTo(6), pair + ": several major modules must be in visibly different places");
                }
                Assert.That(hosts.Distinct().Count(), Is.EqualTo(3), "Each approved seed selects a different indoor cargo bay: " + string.Join(", ", hosts));
            }
            finally { foreach (var image in images.Concat(rooms)) Object.Destroy(image); }
        }

        [UnityTest] public IEnumerator RoomWallFadesSmoothlyRestoresAndKeepsCollision()
        {
            yield return Load(101);
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            var host = generator.Bindings.Single(b => b.placementId == "warehouse-01").module;
            var colliders = host.GetComponentsInChildren<Collider>().ToDictionary(c => c, c => (c.enabled, c.isTrigger, c.bounds));
            var camera = Camera.main; camera.GetComponent<TopDownCameraFollow>().enabled = false;
            var inside = host.transform.TransformPoint(new Vector3(-3, 1, -3.7f));
            body.position = inside; body.transform.position = inside; body.linearVelocity = Vector3.zero;
            camera.orthographicSize = 7; camera.transform.SetPositionAndRotation(inside + new Vector3(0, 15, -15), Quaternion.Euler(45, 0, 0));
            var occlusion = generator.GetComponent<RoomWallOcclusion>();
            yield return null;
            Assert.That(occlusion.FadedCount, Is.GreaterThan(0), "A foreground wall starts fading");
            var block = new MaterialPropertyBlock();
            var wall = host.GetComponentsInChildren<FadeableWall>().Where(t => !t.roof).Select(t => t.GetComponent<Renderer>()).First(r => r.sharedMaterial.renderQueue >= 3000);
            wall.GetPropertyBlock(block, 0); float early = block.GetColor("_BaseColor").a;
            Assert.That(early, Is.InRange(.35f, 1f), "Fade starts smoothly");
            yield return new WaitForSecondsRealtime(1f);
            wall.GetPropertyBlock(block, 0); Assert.That(block.GetColor("_BaseColor").a, Is.EqualTo(.28f).Within(.02f));
            yield return CaptureGameplay(camera, EvidenceFolder + "/wall-faded-inside.png");
            var outside = host.transform.TransformPoint(new Vector3(-3, 1, -7));
            body.position = outside; body.transform.position = outside; body.linearVelocity = Vector3.zero;
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(occlusion.FadedCount, Is.Zero, "All walls restore outside");
            Assert.That(wall.sharedMaterial.renderQueue, Is.LessThan(3000));
            yield return CaptureGameplay(camera, EvidenceFolder + "/wall-restored-outside.png");
            Physics.SyncTransforms();
            foreach (var pair in colliders)
            {
                Assert.That(pair.Key.enabled, Is.EqualTo(pair.Value.Item1)); Assert.That(pair.Key.isTrigger, Is.EqualTo(pair.Value.Item2));
                Assert.That(pair.Key.bounds, Is.EqualTo(pair.Value.Item3));
            }
            var centre = generator.ExtractionGroup.position;
            camera.orthographicSize = 9; camera.transform.SetPositionAndRotation(centre + new Vector3(0, 20, -20), Quaternion.Euler(45, 0, 0));
            yield return CaptureGameplay(camera, EvidenceFolder + "/extraction-centred-on-H.png");
        }
        static IEnumerator CaptureGameplay(Camera camera, string path)
        {
            yield return null;
            var previous = RenderTexture.active; var target = camera.targetTexture;
            var rt = new RenderTexture(1200, 1000, 24); var image = new Texture2D(1200, 1000, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, 1200, 1000), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally { camera.targetTexture = target; RenderTexture.active = previous; Object.Destroy(rt); Object.Destroy(image); }
        }

        [UnityTest] public IEnumerator HeavyCollectsAndExtractsOnThreeLayouts() => CarrySeeds(0);
        [UnityTest] public IEnumerator MedicCollectsAndExtractsOnThreeLayouts() => CarrySeeds(1);
        [UnityTest] public IEnumerator ScoutCollectsAndExtractsOnThreeLayouts() => CarrySeeds(2);
        [UnityTest] public IEnumerator NavyCollectsAndExtractsOnThreeLayouts() => CarrySeeds(3);
        IEnumerator CarrySeeds(int role)
        {
            foreach (int seed in ApprovedSeeds)
            {
                yield return Load(seed);
                var selection = Object.FindFirstObjectByType<CharacterSelection>();
                int count = DeploymentSeeds.Session.DeploymentCount;
                selection.SelectCharacter(role); selection.StartSelectedCharacter(); yield return null;
                Object.FindFirstObjectByType<EnemySpawnDirector>().EndRound(); // Route/carry validation; combat is covered by the enemy event tests.
                Assert.That(DeploymentSeeds.Session.DeploymentCount, Is.EqualTo(count), "Start must not allocate a second seed.");
                var cargo = generator.MissionCargo;
                yield return WalkTo(cargo.transform.position, 1.2f, "cargo at " + generator.Plan.CargoHostId);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E)); yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null;
                Assert.That(carrier.CarriedCargo, Is.SameAs(cargo), "Pick up at " + generator.Plan.CargoHostId + " seed " + seed); yield return new WaitForSecondsRealtime(.2f);
                yield return WalkTo(generator.ExtractionGroup.position, .18f, "extraction");
                yield return null; yield return null;
                Assert.That(mission.Result.Outcome, Is.EqualTo(MissionOutcome.CargoRecovered), "seed " + seed); Assert.That(cargo.IsDelivered, Is.True);
                Assert.That(mission.Result.CargoCondition, Is.EqualTo(cargo.Condition.Current));
                Assert.That(mission.Result.CargoCondition, Is.GreaterThan(0), "Extraction preserves the actual delivered cargo condition");
                Assert.That(Object.FindFirstObjectByType<MissionResultPanel>().Visible, Is.True);
                if (role == 0 && seed == 303) yield return RestartAndAssertOnce();
            }
        }

        [UnityTest] public IEnumerator RetryAfterDeathSelectsOneNewSeedAndVisiblyDifferentLayout()
        {
            yield return Load(null); Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            var health = body.GetComponent<Health>(); health.ApplyDamage(health.Maximum); yield return null; yield return null;
            Assert.That(mission.Result.Outcome, Is.EqualTo(MissionOutcome.SurvivorKilled));
            Assert.That(Object.FindFirstObjectByType<MissionResultPanel>().Heading, Is.EqualTo("MISSION FAILED"));
            yield return RestartAndAssertOnce();
        }
        IEnumerator RestartAndAssertOnce()
        {
            var old = generator; var oldPlan = generator.Plan; var before = Snapshot(); int count = DeploymentSeeds.Session.DeploymentCount;
            // Gameplay may have carried or delivered the cargo; compare against where this deployment placed it.
            before[CargoKey] = new WorldPose { Position = oldPlan.CargoPosition, Yaw = oldPlan.CargoYaw };
            var flow = Object.FindFirstObjectByType<SeededDeploymentFlow>(); var panel = Object.FindFirstObjectByType<MissionResultPanel>();
            panel.RestartButton.onClick.Invoke(); panel.RestartButton.onClick.Invoke();
            Assert.That(flow.AcceptedRestartRequests, Is.EqualTo(1));
            float deadline = Time.realtimeSinceStartup + 15;
            do
            {
                yield return null; generator = Object.FindFirstObjectByType<SeededMapGenerator>();
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline));
            } while (!generator || generator == old || !generator.NavigationReady);
            yield return null;
            AssertLoadedDeployment();
            Assert.That(DeploymentSeeds.Session.DeploymentCount, Is.EqualTo(count + 1), "Restart requests exactly one new seed");
            Assert.That(generator.UsedDebugReplay, Is.False);
            Assert.That(generator.Plan.Seed, Is.Not.EqualTo(oldPlan.Seed));
            var after = Snapshot();
            Assert.That(MovedMajor(before, after), Is.GreaterThanOrEqualTo(SeededLayoutPlanner.MinimumMovedMajorModules), "Restart layout must visibly change");
            Assert.That(Flat(before[CargoKey].Position - after[CargoKey].Position), Is.GreaterThanOrEqualTo(SeededLayoutPlanner.MinimumCargoMove), "Restart cargo must move");
            Assert.That(generator.Plan.CargoHostId, Is.Not.EqualTo(oldPlan.CargoHostId), "Restart moves the cargo to another indoor bay");
            Assert.That(Object.FindFirstObjectByType<CharacterSelection>().HasStarted, Is.False);
            Object.FindFirstObjectByType<CharacterSelection>().StartSelectedCharacter();
            generator.GenerateOnce(); generator.GenerateOnce();
            Assert.That(DeploymentSeeds.Session.DeploymentCount, Is.EqualTo(count + 1));
        }

        [UnityTest] public IEnumerator NormalDeploymentAndGenerationGuardUseOneSeedAndKeepUnityRandom()
        {
            yield return Load(null); var plan = generator.Plan; var first = Snapshot();
            string before = JsonUtility.ToJson(UnityEngine.Random.state); int count = DeploymentSeeds.Session.DeploymentCount;
            Assert.That(count, Is.EqualTo(1), "Initial normal deployment uses one fresh seed exactly once");
            generator.GenerateOnce(); generator.GenerateOnce();
            Assert.That(JsonUtility.ToJson(UnityEngine.Random.state), Is.EqualTo(before));
            Assert.That(DeploymentSeeds.Session.DeploymentCount, Is.EqualTo(count));
            Assert.That(generator.Plan, Is.SameAs(plan));
            var again = Snapshot();
            foreach (var key in first.Keys) Assert.That(Vector3.Distance(first[key].Position, again[key].Position), Is.LessThan(.0001f), key);
        }

        [UnityTest] public IEnumerator CertifiedFallbacksHaveReadyNativeNavigation()
        {
            foreach (int seed in new[] { unchecked((int)SeededLayoutPlanner.FallbackPrefix), unchecked((int)SeededLayoutPlanner.FallbackPrefix) + 1 })
            {
                yield return Load(seed);
                Assert.That(generator.Plan.UsedFallback, Is.True);
                Assert.That(generator.Planner.Validate(generator.Plan, out string reason), Is.True, reason);
            }
        }

        IEnumerator WalkTo(Vector3 target, float tolerance, string label)
        {
            float until = Time.realtimeSinceStartup + 60; var path = new NavMeshPath();
            while (!mission.IsComplete)
            {
                var here = body.position; float remaining = Flat(target - here);
                if (remaining <= tolerance) break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "Blocked heading to " + label + " " + target + " at " + here);
                var next = target;
                if (NavMesh.SamplePosition(here, out var a, 1.5f, NavMesh.AllAreas) && NavMesh.SamplePosition(target, out var b, 1.5f, NavMesh.AllAreas) &&
                    NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.corners.Length > 1)
                {
                    int k = 1; while (k < path.corners.Length - 1 && Flat(path.corners[k] - here) < .3f) k++;
                    next = path.corners[k];
                }
                var direction = new Vector2(next.x - here.x, next.z - here.z).normalized;
                float speed = remaining < 1.2f ? Mathf.Max(.4f, remaining / 1.2f) : 1f;
                InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = direction * speed });
                yield return null;
            }
            InputSystem.QueueStateEvent(gamepad, new GamepadState()); yield return null;
        }

        // ---- Evidence: identical top-down camera settings for every seed; the cargo beacon exists only during the capture. ----
        static IEnumerator Capture(Vector3 position, float size, int width, int height, Vector3? beacon, Texture2D output)
        {
            // A temporary evidence-only camera: identical rotation, orthographic size and resolution for every seed,
            // independent of gameplay cameras (the gameplay camera culls everything during character selection).
            var oldActive = RenderTexture.active;
            var rt = new RenderTexture(width, height, 24); var marker = beacon.HasValue ? CargoBeacon(beacon.Value) : null;
            var rig = new GameObject("Evidence Overview Camera (capture only)"); var camera = rig.AddComponent<Camera>();
            try
            {
                camera.enabled = false; camera.orthographic = true; camera.orthographicSize = size;
                camera.nearClipPlane = .3f; camera.farClipPlane = 200; camera.cullingMask = ~(1 << 5); // Everything except UI.
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .12f, .13f);
                rig.transform.SetPositionAndRotation(position, Quaternion.Euler(90, 0, 0));
                yield return null;
                camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                output.Reinitialize(width, height, TextureFormat.RGB24, false);
                output.ReadPixels(new Rect(0, 0, width, height), 0, 0); output.Apply();
                var pixels = output.GetPixels32(); double mean = pixels.Average(p => (p.r + p.g + p.b) / 3.0);
                double deviation = Math.Sqrt(pixels.Average(p => { double v = (p.r + p.g + p.b) / 3.0 - mean; return v * v; }));
                Assert.That(deviation, Is.GreaterThan(8), "Overview capture must contain visible geometry, not a blank frame");
            }
            finally
            {
                camera.targetTexture = null; RenderTexture.active = oldActive; Object.Destroy(rt); if (marker) Object.Destroy(marker); Object.Destroy(rig);
            }
        }
        static GameObject CargoBeacon(Vector3 cargo)
        {
            var root = new GameObject("Evidence Cargo Beacon (capture only)");
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var material = new Material(shader); material.color = new Color(1f, 0f, .85f); if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(1f, 0f, .85f));
            void Part(PrimitiveType type, Vector3 local, Vector3 scale)
            {
                var g = GameObject.CreatePrimitive(type); Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(root.transform, false); g.transform.localPosition = local; g.transform.localScale = scale;
                g.GetComponent<Renderer>().sharedMaterial = material;
            }
            root.transform.position = new Vector3(cargo.x, 6, cargo.z);
            Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.6f, .05f, 1.6f));
            foreach (var arm in new[] { new Vector3(1.6f, 0, 0), new Vector3(-1.6f, 0, 0), new Vector3(0, 0, 1.6f), new Vector3(0, 0, -1.6f) })
                Part(PrimitiveType.Cube, arm, new Vector3(Mathf.Abs(arm.x) > 0 ? 1.4f : .35f, .05f, Mathf.Abs(arm.z) > 0 ? 1.4f : .35f));
            return root;
        }
        static void WriteContactSheet(List<Texture2D> images, string path)
        {
            const int gutter = 24;
            int width = images.Sum(i => i.width) + gutter * (images.Count + 1), height = images.Max(i => i.height) + gutter * 2;
            var sheet = new Texture2D(width, height, TextureFormat.RGB24, false);
            var fill = Enumerable.Repeat(new Color32(18, 18, 18, 255), width * height).ToArray(); sheet.SetPixels32(fill);
            int x = gutter; foreach (var image in images) { sheet.SetPixels32(x, gutter, image.width, image.height, image.GetPixels32()); x += image.width + gutter; }
            sheet.Apply(); File.WriteAllBytes(path, sheet.EncodeToPNG()); Object.Destroy(sheet);
        }
        static void WriteTransformTable(List<Dictionary<string, WorldPose>> snapshots, List<string> hosts)
        {
            string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            var roles = new[] {
                ("Primary warehouse", "warehouse-01"), ("Secondary warehouse", "warehouse-02"), ("Container storage (outdoor, no cargo)", "west-container-corner"),
                ("Container storage (encounter alley)", "enemy-container-alley"), ("Cargo yard", "main-yard-alley"), ("Cargo yard freight", "east-freight-tower"),
                ("Cargo yard freight", "west-freight-row"), ("Loading dock", "storage-loading-dock"), ("Power/service", "power-room"),
                ("Power/service", "south-machinery"), ("Security", "security-office"), ("Bulk storage", "bulk-storage-shed"), ("Water tank", "water-tower"),
                ("Cover cluster", "west-route-cover"), ("Cover cluster", "west-encounter-cover"), ("Crates", "north-storage-freight"),
                ("Cable spools", "service-cable-spools"), ("Floodlights", "yard-floodlights"), ("Service pipe bridge", "utility-pipe-bridge"),
                ("Helicopter", "extraction-helicopter"), ("Helipad H", "helicopter-landing-pad"), ("Extraction presentation", "extraction-presentation"), ("Mission cargo", CargoKey) };
            var csv = new StringBuilder("role,placement");
            var md = new StringBuilder("| Role | Placement |");
            foreach (int seed in ApprovedSeeds) { csv.Append(",seed").Append(seed).Append("_x,seed").Append(seed).Append("_z,seed").Append(seed).Append("_yaw"); md.Append(" Seed ").Append(seed).Append(" (x, z, yaw) |"); }
            csv.AppendLine(); md.AppendLine().Append("|---|---|").Append(string.Concat(ApprovedSeeds.Select(_ => "---|"))).AppendLine();
            foreach (var (role, id) in roles)
            {
                csv.Append(role).Append(',').Append(id); md.Append("| ").Append(role).Append(" | ").Append(id).Append(" |");
                for (int s = 0; s < snapshots.Count; s++)
                {
                    var p = snapshots[s][id]; int yaw = Mathf.RoundToInt(p.Yaw) % 360;
                    csv.Append(',').Append(F(p.Position.x)).Append(',').Append(F(p.Position.z)).Append(',').Append(yaw);
                    md.Append(' ').Append(F(p.Position.x)).Append(", ").Append(F(p.Position.z)).Append(", ").Append(yaw).Append('°');
                    if (id == CargoKey) md.Append(" — ").Append(hosts[s]);
                    md.Append(" |");
                }
                csv.AppendLine(); md.AppendLine();
            }
            File.WriteAllText(EvidenceFolder + "/seed-transforms.csv", csv.ToString());
            File.WriteAllText(EvidenceFolder + "/seed-transforms.md", md.ToString());
        }
        [OneTimeSetUp] public void PrepareEvidence()
        {
            Directory.CreateDirectory(EvidenceFolder);
            if (File.Exists(EvidenceFolder + "/runtime-log.txt")) File.Delete(EvidenceFolder + "/runtime-log.txt");
        }
    }

    /// <summary>Checks, on live scene geometry, that a cargo point sits in an approved enclosed room's marked bay.</summary>
    static class IndoorCargoBay
    {
        public static void AssertInside(EnvironmentModule host, Vector3 cargo, string label)
        {
            Assert.That(SeededLayoutCatalog.IndoorCargoBayTypes, Does.Contain(host.ModuleId), label + ": approved indoor bay type");
            var bay = host.transform.Find("Cargo Bay");
            Assert.That(bay, Is.Not.Null, label + ": floor-marked cargo bay");
            var lines = bay.Cast<Transform>().Where(t => t.name == "Cargo Bay Line").Select(t => t.GetComponent<Renderer>().bounds).ToArray();
            Assert.That(lines.Length, Is.EqualTo(4), label + ": four bay boundary lines");
            Assert.That(bay.Cast<Transform>().Where(t => t.name == "Cargo Bay Line").All(t => t.gameObject.activeInHierarchy && t.GetComponent<Renderer>().enabled), Is.True, label + ": bay lines are visible");
            var frame = lines[0]; foreach (var line in lines) frame.Encapsulate(line);
            Assert.That(frame.size.x, Is.GreaterThanOrEqualTo(3f), label); Assert.That(frame.size.z, Is.GreaterThanOrEqualTo(3f), label);
            Assert.That(Vector2.Distance(new Vector2(frame.center.x, frame.center.z), new Vector2(cargo.x, cargo.z)), Is.LessThan(.05f), label + ": cargo centred in its marked bay");
            Assert.That(bay.GetComponentInChildren<TMPro.TMP_Text>(true).text, Is.EqualTo("CARGO BAY"), label);
            Physics.SyncTransforms();
            var rotation = Quaternion.Euler(0, host.transform.eulerAngles.y, 0);
            var blockers = Physics.OverlapBox(new Vector3(cargo.x, 1.3f, cargo.z), new Vector3(1.5f, 1f, 1.5f), rotation, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => !c.GetComponentInParent<CargoItem>() && !c.GetComponentInParent<CargoInteractor>() && !c.GetComponentInParent<Health>()).Select(c => c.name).ToArray();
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
