using System;
using System.Globalization;
using System.Linq;
using System.Text;
using CargoSquad.Cargo;
using UnityEngine;
using UnityEngine.AI;

namespace CargoSquad.Maps
{
    /// <summary>Moves the approved authored module instances to the plan's validated slots and places the existing mission
    /// cargo at the plan's cargo socket, once, before EnemyNavigation(-200) and CargoItem.Awake. No gameplay randomness.</summary>
    [DefaultExecutionOrder(-500), DisallowMultipleComponent]
    public sealed class SeededMapGenerator : MonoBehaviour
    {
        [SerializeField] LargePrototypeLayout layout;
        [SerializeField] SeededModuleBinding[] bindings = Array.Empty<SeededModuleBinding>();
        [SerializeField] Transform[] encounterAnchors = Array.Empty<Transform>();
        [SerializeField] string[] approvedCatalogueIds = Array.Empty<string>();
        [SerializeField] CargoItem missionCargo;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Header("Debug only — explicit replay may intentionally repeat a layout")]
        [SerializeField] bool replayKnownSeed;
        [SerializeField] int knownSeed = 101;
#endif
        public bool Generated { get; private set; }
        public bool NavigationReady { get; private set; }
        public bool UsedDebugReplay { get; private set; }
        public SeededLayoutPlan Plan { get; private set; }
        public SeededLayoutPlanner Planner { get; private set; }
        public SeededLayoutCatalog Catalog { get; private set; }
        public CargoItem MissionCargo => missionCargo;
        public SeededModuleBinding[] Bindings => (SeededModuleBinding[])bindings.Clone();
        public SeededLayoutCatalog CreateCatalog() => new SeededLayoutCatalog(layout, bindings, encounterAnchors, approvedCatalogueIds);
        void Awake() => GenerateOnce();
        public void GenerateOnce()
        {
            if (Generated) return;
            Catalog = CreateCatalog(); Planner = new SeededLayoutPlanner(Catalog);
            int? debug = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (replayKnownSeed) debug = knownSeed;
#endif
            Plan = DeploymentSeeds.Begin(Planner, debug);
            UsedDebugReplay = DeploymentSeeds.LastWasReplay;
            var references = bindings.ToDictionary(b => b.placementId, b => b.module, StringComparer.Ordinal);
            var generatedPoses = Plan.Poses;
            for (int i = 0; i < Catalog.Modules.Length; i++)
            {
                var pose = generatedPoses[i];
                references[Catalog.Modules[i].PlacementId].transform.SetPositionAndRotation(pose.Position, Quaternion.Euler(0, pose.Yaw, 0));
            }
            AlignExtraction(references);
            BuildFloorRoutes(references);
            if (!GetComponent<RoomWallOcclusion>()) gameObject.AddComponent<RoomWallOcclusion>();
            ResolveCargo();
            // The one existing cargo instance moves before CargoItem.Awake records its storage parent and ground rotation.
            missionCargo.transform.SetPositionAndRotation(Plan.CargoPosition, Quaternion.Euler(0, Plan.CargoYaw, 0));
            Physics.SyncTransforms(); Generated = true;
            Debug.Log(Describe());
        }
        public SeededFloorRoutes FloorRoutes { get; private set; }
        public Transform ExtractionGroup { get; private set; }
        void AlignExtraction(System.Collections.Generic.Dictionary<string, EnvironmentModule> references)
        {
            var pad = references["helicopter-landing-pad"].transform;
            ExtractionGroup = new GameObject("Modular Extraction Zone").transform;
            ExtractionGroup.SetParent(transform, true); ExtractionGroup.SetPositionAndRotation(pad.position, pad.rotation);
            foreach (string id in new[] { "extraction-helicopter", "helicopter-landing-pad", "extraction-presentation" })
                references[id].transform.SetParent(ExtractionGroup, true);
            var trigger = FindObjectsByType<CargoSquad.Missions.CargoExtraction>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(c => c.gameObject.scene == gameObject.scene);
            var marker = FindObjectsByType<CargoSquad.Visuals.ExtractionMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(c => c.gameObject.scene == gameObject.scene);
            trigger.transform.SetParent(ExtractionGroup, true); marker.transform.SetParent(ExtractionGroup, true);
            // Keep the existing vertical trigger span and marker settings, sharing the helipad's horizontal centre.
            trigger.transform.SetPositionAndRotation(pad.position + Vector3.up, pad.rotation);
            trigger.GetComponent<BoxCollider>().center = Vector3.zero;
            marker.transform.SetPositionAndRotation(pad.position, pad.rotation);
        }
        void BuildFloorRoutes(System.Collections.Generic.Dictionary<string, EnvironmentModule> references)
        {
            var fixedPaint = transform.Find("Fixed Route Paint - No Collision");
            if (fixedPaint) fixedPaint.gameObject.SetActive(false);
            var material = references["helicopter-landing-pad"].GetComponentsInChildren<Renderer>().First(r => r.name == "Landing H Crossbar").sharedMaterial;
            var root = new GameObject("Seeded Floor Navigation - No Collision"); root.transform.SetParent(transform, false);
            FloorRoutes = root.AddComponent<SeededFloorRoutes>(); FloorRoutes.Build(Catalog, Plan, material);
        }
        void ResolveCargo()
        {
            if (missionCargo && missionCargo.gameObject.scene == gameObject.scene) return;
            var found = FindObjectsByType<CargoItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.gameObject.scene == gameObject.scene).ToArray();
            if (found.Length != 1) throw new InvalidOperationException("The seeded mission scene must contain exactly one mission cargo; found " + found.Length + ".");
            missionCargo = found[0];
        }
        /// <summary>One log line of runtime evidence: scene, seed, replay state and the world transforms that were applied.</summary>
        public string Describe()
        {
            string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            var text = new StringBuilder("[SeededMap] scene=").Append(gameObject.scene.path)
                .Append(" deployment=").Append(DeploymentSeeds.Session.DeploymentCount).Append(" seed=").Append(Plan.Seed)
                .Append(" replay=").Append(UsedDebugReplay).Append(" version=").Append(SeededLayoutCatalog.AlgorithmVersion)
                .Append(" signature=").Append(Plan.Signature).Append(" fallback=").Append(Plan.UsedFallback).Append(" attempts=").Append(Plan.Attempts)
                .Append(" cargo=").Append(Plan.CargoHostId).Append("@(").Append(F(missionCargo.transform.position.x)).Append(',')
                .Append(F(missionCargo.transform.position.y)).Append(',').Append(F(missionCargo.transform.position.z)).Append(")");
            var references = bindings.ToDictionary(b => b.placementId, b => b.module, StringComparer.Ordinal);
            foreach (var id in SeededLayoutSlots.Major)
            {
                var t = references[id].transform;
                text.Append(" | ").Append(id).Append("=(").Append(F(t.position.x)).Append(',').Append(F(t.position.z)).Append(") yaw ").Append(Mathf.RoundToInt(t.eulerAngles.y) % 360);
            }
            return text.ToString();
        }
        void Start()
        {
            var points = Planner.RequiredPoints(Plan).Concat(new[] { ExtractionGroup.position }).Concat(FloorRoutes.Branches.Select(p => p[p.Length - 1])).ToArray();
            NavigationReady = points.All(p => NavMesh.SamplePosition(p, out _, .65f, NavMesh.AllAreas));
            if (NavigationReady)
            {
                NavMesh.SamplePosition(points[0], out var from, .65f, NavMesh.AllAreas);
                foreach (var point in points.Skip(1))
                {
                    NavMesh.SamplePosition(point, out var to, .65f, NavMesh.AllAreas);
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    { NavigationReady = false; break; }
                }
            }
            if (!NavigationReady) Debug.LogError("Seeded layout failed its final navigation readiness check: " + Plan.Seed, this);
        }
#if UNITY_EDITOR
        public void Configure(LargePrototypeLayout existingLayout, SeededModuleBinding[] authored, Transform[] anchors, string[] catalogueIds, CargoItem cargo)
        {
            layout = existingLayout; bindings = authored; encounterAnchors = anchors; approvedCatalogueIds = catalogueIds; missionCargo = cargo;
            replayKnownSeed = false;
        }
#endif
    }
}
