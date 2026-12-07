using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CargoSquad.Maps
{
    [Serializable]
    public sealed class SeededModuleBinding
    {
        public string placementId;
        public EnvironmentModule module;
    }

    public readonly struct LayoutPose
    {
        public readonly Vector3 Position;
        public readonly int Yaw;
        public LayoutPose(Vector3 position, int yaw)
        {
            Position = new Vector3(Quantize(position.x), Quantize(position.y), Quantize(position.z));
            Yaw = ((yaw % 360) + 360) % 360;
        }
        static float Quantize(float value) => Mathf.RoundToInt(value * 1000) / 1000f;
        public Vector3 Point(Vector3 local) => Position + Rotate(local, Yaw);
        public Bounds Bounds(Bounds local)
        {
            var size = local.size;
            if (Yaw == 90 || Yaw == 270) size = new Vector3(size.z, size.y, size.x);
            return new Bounds(Point(local.center), size);
        }
        public static Vector3 Rotate(Vector3 p, int yaw)
        {
            switch (yaw)
            {
                case 0: return p;
                case 90: return new Vector3(p.z, p.y, -p.x);
                case 180: return new Vector3(-p.x, p.y, -p.z);
                case 270: return new Vector3(-p.z, p.y, p.x);
                default: throw new ArgumentException("Only metadata-approved quarter turns are supported.");
            }
        }
    }

    public sealed class LayoutModuleSpec
    {
        public readonly string PlacementId, CatalogueId;
        public readonly LayoutPose Baseline;
        public readonly Bounds Footprint;
        public readonly Bounds[] LocalBoxes;
        public readonly int[] AllowedYaw;
        public readonly EnvironmentModule.Socket[] Sockets;
        public readonly float Clearance, Headroom;
        public readonly bool Boundary, Presentation, Building;
        public LayoutModuleSpec(string id, EnvironmentModule module)
        {
            PlacementId = id; CatalogueId = module.ModuleId;
            if ((module.transform.lossyScale - Vector3.one).sqrMagnitude > .00001f)
                throw new InvalidOperationException(id + ": module roots must retain unit scale.");
            Baseline = new LayoutPose(module.transform.position, Mathf.RoundToInt(module.transform.eulerAngles.y / 90) * 90);
            Footprint = module.Footprint; AllowedYaw = module.AllowedYaw; Sockets = module.Sockets;
            Clearance = module.PlacementClearance; Headroom = module.MinimumHeadroom;
            Boundary = module.BoundaryJoin; Presentation = module.PresentationOnly;
            Building = new[] { "industrial.warehouse.v1", "industrial.storage-shed.v1", "industrial.security-office.v1", "industrial.power-room.v1" }.Contains(CatalogueId);
            var boxes = new List<Bounds>();
            foreach (var box in module.GetComponentsInChildren<BoxCollider>(true))
            {
                if (!box.enabled || box.isTrigger || box.attachedRigidbody) continue;
                var local = new Bounds(module.transform.InverseTransformPoint(box.transform.TransformPoint(box.center)), Vector3.zero);
                for (int i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    local.Encapsulate(module.transform.InverseTransformPoint(box.transform.TransformPoint(box.center + Vector3.Scale(sign, box.size * .5f))));
                }
                boxes.Add(local);
            }
            LocalBoxes = boxes.OrderBy(b => b.center.x).ThenBy(b => b.center.y).ThenBy(b => b.center.z).ThenBy(b => b.size.x).ToArray();
        }
    }

    public sealed class SeededLayoutCatalog
    {
        public const string AlgorithmVersion = "cargo-layout-v4-final-polish";
        public const string CargoSocketId = "cargo";
        /// <summary>The only module types allowed to own a cargo socket: enclosed rooms with a marked 3 x 3 m cargo bay.
        /// Outdoor modules (container corner, yards, freight) never hold the mission cargo.</summary>
        public static readonly string[] IndoorCargoBayTypes = { "industrial.warehouse.v1", "industrial.storage-shed.v1" };
        public readonly LayoutModuleSpec[] Modules;
        public readonly LargePrototypeLayout.Reservation[] Reservations;
        /// <summary>Every reservation except the authored cargo area, which follows the plan's selected cargo socket.</summary>
        public readonly LargePrototypeLayout.Reservation[] FixedReservations;
        /// <summary>Size of the clear area kept around whichever cargo socket a plan selects (from the authored cargo reservation).</summary>
        public readonly Vector3 CargoClearance;
        /// <summary>Module indices (ordinal placement-ID order) that own an authored cargo socket.</summary>
        public readonly int[] CargoHosts;
        /// <summary>Fixed required points: deployment/extraction route and enemy anchors. The cargo point is per plan.</summary>
        public readonly Vector3[] RequiredPoints;
        /// <summary>Fixed enemy encounter anchors (spawner, patrol points, guards), flattened to the ground plane.</summary>
        public readonly Vector3[] EncounterAnchors;
        public readonly Bounds Arena;
        public readonly string Fingerprint;
        readonly Dictionary<string, int> indices;
        public SeededLayoutCatalog(LargePrototypeLayout layout, SeededModuleBinding[] bindings, Transform[] encounterAnchors, string[] approvedIds)
        {
            if (!layout || bindings == null || bindings.Length == 0) throw new InvalidOperationException("Missing approved layout bindings.");
            Modules = bindings.OrderBy(b => b.placementId, StringComparer.Ordinal).Select(b => new LayoutModuleSpec(b.placementId, b.module)).ToArray();
            indices = new Dictionary<string, int>(StringComparer.Ordinal);
            var known = new HashSet<string>(approvedIds, StringComparer.Ordinal);
            for (int i = 0; i < Modules.Length; i++)
            {
                if (!known.Contains(Modules[i].CatalogueId) || indices.ContainsKey(Modules[i].PlacementId))
                    throw new InvalidOperationException("Unknown catalogue ID or duplicate placement: " + Modules[i].PlacementId);
                indices.Add(Modules[i].PlacementId, i);
            }
            foreach (var required in new[] { "warehouse-01", "warehouse-02", "bulk-storage-shed", "security-office", "power-room" }) Index(required);
            Reservations = layout.Reservations;
            var cargoArea = Reservations.Single(r => r.kind == LargePrototypeLayout.ReservationKind.Cargo).bounds;
            FixedReservations = Reservations.Where(r => r.kind != LargePrototypeLayout.ReservationKind.Cargo).ToArray();
            CargoClearance = cargoArea.size;
            CargoHosts = Enumerable.Range(0, Modules.Length).Where(i => Modules[i].Sockets.Any(s => s.id == CargoSocketId)).ToArray();
            foreach (int host in CargoHosts)
                if (Array.IndexOf(IndoorCargoBayTypes, Modules[host].CatalogueId) < 0)
                    throw new InvalidOperationException("Cargo sockets are only allowed in approved indoor cargo bays; " +
                        Modules[host].PlacementId + " (" + Modules[host].CatalogueId + ") is not one.");
            // The authored route's cargo pickup point belonged to the old fixed cargo; the selected socket replaces it per plan.
            EncounterAnchors = encounterAnchors.Select(t => new Vector3(t.position.x, 0, t.position.z)).ToArray();
            RequiredPoints = layout.CargoRoute.Where(p => new Vector2(p.x - cargoArea.center.x, p.z - cargoArea.center.z).magnitude > 2.5f)
                .Concat(encounterAnchors.Select(t => t.position)).Select(p => new Vector3(p.x, 0, p.z)).ToArray();
            Arena = new Bounds(Vector3.zero, new Vector3(layout.PlayableSize.x, 20, layout.PlayableSize.y));
            var fingerprint = new StringBuilder(AlgorithmVersion);
            foreach (var id in approvedIds.OrderBy(x => x, StringComparer.Ordinal)) fingerprint.Append('|').Append(id);
            foreach (var m in Modules)
            {
                fingerprint.Append('|').Append(m.PlacementId).Append('|').Append(m.CatalogueId);
                Append(fingerprint, m.Baseline.Position); fingerprint.Append(':').Append(m.Baseline.Yaw);
                Append(fingerprint, m.Footprint.center); Append(fingerprint, m.Footprint.size);
                foreach (int yaw in m.AllowedYaw) fingerprint.Append(':').Append(yaw);
                foreach (var box in m.LocalBoxes) { Append(fingerprint, box.center); Append(fingerprint, box.size); }
                foreach (var socket in m.Sockets) { fingerprint.Append(socket.id); Append(fingerprint, socket.position); Append(fingerprint, socket.outward); fingerprint.Append(':').Append(Mathf.RoundToInt(socket.clearance * 1000)); }
                fingerprint.Append(':').Append(Mathf.RoundToInt(m.Clearance * 1000)).Append(':').Append(Mathf.RoundToInt(m.Headroom * 1000)).Append(':').Append(m.Boundary).Append(':').Append(m.Presentation);
            }
            foreach (var r in Reservations) { fingerprint.Append(r.id).Append((int)r.kind); Append(fingerprint, r.bounds.center); Append(fingerprint, r.bounds.size); }
            foreach (var p in RequiredPoints) Append(fingerprint, p);
            fingerprint.Append(SeededLayoutSlots.Describe()).Append('|').Append(SeededLayoutPlanner.CargoStreamSalt.ToString(CultureInfo.InvariantCulture));
            Fingerprint = Digest(fingerprint.ToString());
        }
        public int Index(string id) => indices.TryGetValue(id, out int i) ? i : throw new InvalidOperationException("Missing authored placement ID: " + id);
        public LayoutPose[] Baseline() => Modules.Select(m => m.Baseline).ToArray();
        public string Signature(LayoutPose[] poses, bool buildingsOnly = false)
        {
            // Instance identity is excluded: exchanging identical copies at identical poses is not a new layout.
            var records = new List<string>();
            for (int i = 0; i < Modules.Length; i++)
            {
                if (buildingsOnly && !Modules[i].Building) continue;
                var record = new StringBuilder(Modules[i].CatalogueId); Append(record, poses[i].Position);
                if (!buildingsOnly) record.Append(':').Append(poses[i].Yaw);
                records.Add(record.ToString());
            }
            records.Sort(StringComparer.Ordinal);
            return Digest(Fingerprint + "|" + string.Join("|", records));
        }
        static void Append(StringBuilder text, Vector3 value)
        {
            text.Append(':').Append(Mathf.RoundToInt(value.x * 1000).ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(Mathf.RoundToInt(value.y * 1000).ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(Mathf.RoundToInt(value.z * 1000).ToString(CultureInfo.InvariantCulture));
        }
        public static string Digest(string text)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        }
    }
}
