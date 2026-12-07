using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CargoSquad.Maps
{
    public struct LayoutRandom
    {
        ulong state;
        public LayoutRandom(int seed) { state = unchecked((uint)seed); }
        public uint Next()
        {
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong value = state;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                return (uint)(value ^ (value >> 31));
            }
        }
        public int Range(int count) => (int)(Next() % (uint)count);
        public float Offset(float step, int radius = 2) => (Range(radius * 2 + 1) - radius) * step;
        public void Shuffle<T>(T[] items)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = Range(i + 1);
                var swap = items[i]; items[i] = items[j]; items[j] = swap;
            }
        }
    }

    /// <summary>One validated anchor of a slot group. Yaws/offsets can be narrowed per catalogue type (for example a
    /// warehouse door facing a corridor). An empty override forbids that type in the slot.</summary>
    public sealed class LayoutSlot
    {
        public readonly string Id;
        public readonly Vector3 Center;
        readonly int[] yaws;
        readonly SortedDictionary<string, KeyValuePair<Vector3, int[]>> overrides = new SortedDictionary<string, KeyValuePair<Vector3, int[]>>(StringComparer.Ordinal);
        public LayoutSlot(string id, float x, float z, params int[] defaultYaws) { Id = id; Center = new Vector3(x, 0, z); yaws = defaultYaws; }
        public LayoutSlot For(string catalogueId, float dx, float dz, params int[] typeYaws)
        {
            overrides[catalogueId] = new KeyValuePair<Vector3, int[]>(new Vector3(dx, 0, dz), typeYaws); return this;
        }
        public bool Options(string catalogueId, out Vector3 position, out int[] options)
        {
            position = Center; options = yaws;
            if (overrides.TryGetValue(catalogueId, out var o)) { position = Center + o.Key; options = o.Value; }
            return options.Length > 0;
        }
        public string Describe()
        {
            var text = new StringBuilder(Id).Append('@').Append(Center.x.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                .Append(Center.z.ToString("0.###", CultureInfo.InvariantCulture)).Append(':').Append(Join(yaws));
            foreach (var o in overrides)
                text.Append('[').Append(o.Key).Append(o.Value.Key.x.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                    .Append(o.Value.Key.z.ToString("0.###", CultureInfo.InvariantCulture)).Append(':').Append(Join(o.Value.Value)).Append(']');
            return text.ToString();
        }
        internal static string Join(int[] values) => string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));
    }

    public sealed class LayoutSlotGroup
    {
        public readonly string Id;
        public readonly string[] Placements;
        public readonly LayoutSlot[] Slots;
        public LayoutSlotGroup(string id, string[] placements, params LayoutSlot[] slots) { Id = id; Placements = placements; Slots = slots; }
    }

    /// <summary>The authored slot table. Every slot was checked against the fixed perimeter, deployment, extraction,
    /// protected corridors and enemy anchors; the planner still validates each concrete placement.</summary>
    public static class SeededLayoutSlots
    {
        const string Warehouse = "industrial.warehouse.v1", Shed = "industrial.storage-shed.v1", Corner = "industrial.container-corner.v1",
            Alley = "industrial.container-alley.v1", Dock = "industrial.loading-dock.v1", FreightRow = "industrial.freight-row.v1";
        static readonly int[] Any = { 0, 90, 180, 270 };
        public static readonly LayoutSlotGroup[] Groups =
        {
            new LayoutSlotGroup("large-buildings", new[] { "warehouse-01", "warehouse-02", "bulk-storage-shed", "west-container-corner" },
                new LayoutSlot("centre-block", 0, 12, 0).For(Shed, 0, 0, 180).For(Corner, 0, 0),
                new LayoutSlot("north-west-block", -18, 14, 0, 270).For(Shed, 0, -.5f, 180, 90).For(Corner, 0, 0, Any),
                new LayoutSlot("south-block", 9, -16.5f, 180, 90, 270).For(Shed, 0, -.5f, 0).For(Corner, 0, 0, Any),
                new LayoutSlot("west-block", -17, 0, 0, 270).For(Warehouse, 0, .4f, 0, 270).For(Shed, 0, .4f, 180, 90).For(Corner, 0, 0, Any)),
            new LayoutSlotGroup("service-buildings", new[] { "security-office", "power-room", "south-machinery", "main-yard-alley" },
                new LayoutSlot("south-west-yard", -15, -17.5f, Any).For(Alley, 0, 0), // Alley passages would end at the security fence.
                new LayoutSlot("south-centre-yard", -3.5f, -17, Any).For(Alley, 0, 0, 0, 180),
                new LayoutSlot("north-east-yard", 14.5f, 14.8f, Any).For(Alley, 0, 0, 0, 180),
                new LayoutSlot("east-yard", 15, 0, Any).For(Alley, 0, 0, 0, 180)),
            new LayoutSlotGroup("west-wall-freight", new[] { "west-freight-row", "storage-loading-dock" },
                new LayoutSlot("west-wall-south", -26.5f, -1, 0, 180).For(Dock, 0, 0, 90, 270),
                new LayoutSlot("west-wall-north", -26.5f, 14, 0, 180).For(Dock, 0, 0, 90, 270),
                new LayoutSlot("north-wall", -19.5f, 21.6f, 0, 180).For(FreightRow, 0, 0, 90, 270)),
            new LayoutSlotGroup("yard-props", new[] { "east-freight-tower", "west-route-cover", "service-cable-spools", "north-storage-freight", "west-encounter-cover", "water-tower" },
                new LayoutSlot("centre-south-east", 4, -2.5f, Any), new LayoutSlot("centre-south-west", -4, -3, Any),
                new LayoutSlot("centre-north-east", 4, 3.2f, Any), new LayoutSlot("centre-north-west", -4, 3.2f, Any),
                new LayoutSlot("north-west-corner", -26.5f, 21.3f, Any), new LayoutSlot("west-encounter", -26.3f, 5, Any),
                new LayoutSlot("north-east-tank", 16, 21, Any), new LayoutSlot("north-east-gap", 11.8f, 21.2f, Any),
                new LayoutSlot("far-north-east", 26.5f, 21.3f, Any), new LayoutSlot("east-helipad-gap", 27, 9.5f, Any),
                new LayoutSlot("south-west-gap", -11.2f, -12.5f, Any), new LayoutSlot("south-east-gap", 17, -12.5f, Any)),
            new LayoutSlotGroup("lights", new[] { "lamp--11-6", "lamp-10-5", "lamp-1.6--18", "lamp--8.5--13", "lamp-20-21", "yard-floodlights" },
                new LayoutSlot("west-bypass-north", -11, 6, Any), new LayoutSlot("east-bypass", 10, 5, Any),
                new LayoutSlot("south-centre", 1.6f, -18, Any), new LayoutSlot("south-west", -8.5f, -13, Any),
                new LayoutSlot("north-east", 20, 21, Any), new LayoutSlot("east-yard-edge", 18, 4.8f, Any),
                new LayoutSlot("west-bypass-south", -10.9f, -2, Any), new LayoutSlot("south-east-spine", 10.5f, -11, Any),
                new LayoutSlot("west-bypass-far-north", -11, 12, Any), new LayoutSlot("south-fence", -1, -22, Any),
                new LayoutSlot("air-operations-edge", 17, -11.5f, Any)),
            new LayoutSlotGroup("service-pipes", new[] { "utility-pipe-bridge" },
                new LayoutSlot("pipe-service-south", 14, 5, 0, 180),
                new LayoutSlot("pipe-service-centre", 14, 7.8f, 0, 180),
                new LayoutSlot("pipe-service-north", 14, 10.8f, 0, 180)),
            new LayoutSlotGroup("perimeter-lights", new[] { "lamp--28.5--16", "lamp-28--10" },
                new LayoutSlot("perimeter-west-deployment", -28.5f, -16, Any),
                new LayoutSlot("perimeter-west-spine", -28.5f, -9, Any),
                new LayoutSlot("perimeter-east-spine", 28, -10, Any),
                new LayoutSlot("perimeter-east-south", 28, -14, Any)),
        };
        /// <summary>Encounter and gantry modules stay on their protected anchors but may turn.</summary>
        public static readonly KeyValuePair<string, int[]>[] YawOnly =
        {
            new KeyValuePair<string, int[]>("enemy-container-alley", new[] { 0, 180 }),
        };
        /// <summary>Major modules used for the visible-difference rule and the evidence tables (lights excluded).</summary>
        public static readonly string[] Major = Groups.Where(g => g.Id != "lights" && g.Id != "service-pipes" && g.Id != "perimeter-lights").SelectMany(g => g.Placements).ToArray();
        public static string Describe()
        {
            var text = new StringBuilder();
            foreach (var g in Groups) text.Append('|').Append(g.Id).Append(':').Append(string.Join(",", g.Placements)).Append(':').Append(string.Join(";", g.Slots.Select(s => s.Describe())));
            foreach (var y in YawOnly) text.Append('|').Append(y.Key).Append(':').Append(LayoutSlot.Join(y.Value));
            return text.ToString();
        }
    }

    public sealed class SeededLayoutPlan
    {
        public readonly int Seed;
        readonly LayoutPose[] poses;
        public LayoutPose[] Poses => (LayoutPose[])poses.Clone();
        public readonly string Signature, BuildingPositionsSignature;
        public readonly bool UsedFallback;
        public readonly int Attempts;
        /// <summary>Placement ID of the module whose authored "cargo" socket holds the mission cargo.</summary>
        public readonly string CargoHostId;
        public readonly Vector3 CargoPosition;
        public readonly int CargoYaw;
        public SeededLayoutPlan(SeededLayoutCatalog catalog, int seed, LayoutPose[] poses, int cargoHost, bool fallback, int attempts)
        {
            Seed = seed; this.poses = (LayoutPose[])poses.Clone(); UsedFallback = fallback; Attempts = attempts;
            var host = catalog.Modules[cargoHost]; var socket = host.Sockets.Single(s => s.id == SeededLayoutCatalog.CargoSocketId);
            CargoHostId = host.PlacementId; CargoPosition = poses[cargoHost].Point(socket.position); CargoYaw = poses[cargoHost].Yaw;
            CargoPosition = new LayoutPose(CargoPosition, 0).Position;
            string Milli(float v) => Mathf.RoundToInt(v * 1000).ToString(CultureInfo.InvariantCulture);
            Signature = SeededLayoutCatalog.Digest(catalog.Signature(poses) + "|cargo:" + CargoHostId + ":" +
                Milli(CargoPosition.x) + "," + Milli(CargoPosition.y) + "," + Milli(CargoPosition.z));
            BuildingPositionsSignature = catalog.Signature(poses, true);
        }
    }

    public sealed class SeededLayoutPlanner
    {
        public const uint FallbackPrefix = 0x60000000u;
        public const int MaxAttempts = 96;
        /// <summary>Cargo host uses its own seed-derived stream, so the arrangement retry count never changes it.</summary>
        public const uint CargoStreamSalt = 0xC4A76019u;
        /// <summary>A layout counts as visibly different only if this many major modules moved at least this far.</summary>
        public const int MinimumMovedMajorModules = 10;
        public const float MinimumMajorMove = 2f, MinimumCargoMove = 4f;
        /// <summary>The cargo never spawns near an encounter anchor: the armored guard detects at 6.3 m and reaches 2.1 m, plus
        /// margin. The authored baseline kept its cargo further than this from every encounter anchor.</summary>
        public const float MinimumCargoEncounterDistance = 10f;
        readonly SeededLayoutCatalog catalog;
        readonly LayoutPose[][] fallbacks;
        readonly int[] fallbackHosts;
        readonly int[] movable;
        readonly int[] major;
        public SeededLayoutCatalog Catalog => catalog;
        public SeededLayoutPlanner(SeededLayoutCatalog definition)
        {
            catalog = definition;
            movable = SeededLayoutSlots.Groups.SelectMany(g => g.Placements).Select(catalog.Index).ToArray();
            major = SeededLayoutSlots.Major.Select(catalog.Index).ToArray();
            foreach (var y in SeededLayoutSlots.YawOnly) catalog.Index(y.Key);
            if (catalog.CargoHosts.Length < 3) throw new InvalidOperationException("At least three indoor cargo bays are required.");
            var original = catalog.Baseline();
            var alternate = Assign(catalog.Baseline(), new[] {
                "warehouse-01=centre-block:0", "warehouse-02=west-block:0", "bulk-storage-shed=south-block:0", "west-container-corner=north-west-block:0",
                "security-office=east-yard:0", "power-room=south-centre-yard:0", "south-machinery=south-west-yard:0", "main-yard-alley=north-east-yard:0",
                "west-freight-row=west-wall-north:0", "storage-loading-dock=west-wall-south:90",
                "east-freight-tower=centre-north-west:0", "west-route-cover=centre-south-east:0", "service-cable-spools=centre-south-west:0",
                "north-storage-freight=far-north-east:0", "west-encounter-cover=east-helipad-gap:0", "water-tower=north-west-corner:0",
                "lamp--11-6=west-bypass-far-north:0" });
            SetExtraction(original, 0); SetExtraction(alternate, 1);
            fallbacks = new[] { original, alternate };
            fallbackHosts = new[] { catalog.Index("warehouse-01"), catalog.Index("bulk-storage-shed") };
            for (int i = 0; i < fallbacks.Length; i++)
            {
                if (!Validate(fallbacks[i], out string reason)) throw new InvalidOperationException("Approved fallback " + i + " is invalid: " + reason);
                if (!CargoValid(fallbacks[i], fallbackHosts[i], out reason)) throw new InvalidOperationException("Approved fallback " + i + " cargo is invalid: " + reason);
            }
            if (!VisiblyDifferent(Fallback(0), Fallback(1))) throw new InvalidOperationException("Fallback layouts must be visibly different.");
        }
        public static bool IsCertifiedSeed(int seed) => (unchecked((uint)seed) & 0xF0000000u) == FallbackPrefix;
        public SeededLayoutPlan Generate(int seed)
        {
            if (IsCertifiedSeed(seed)) return Fallback(seed);
            var random = new LayoutRandom(seed);
            var cargoRandom = new LayoutRandom(unchecked(seed ^ (int)CargoStreamSalt));
            int first = cargoRandom.Range(catalog.CargoHosts.Length);
            int host = catalog.CargoHosts[first];
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                if (!Candidate(ref random, out var poses, out _) || !Validate(poses, out _)) continue;
                if (CargoValid(poses, host, out _)) return new SeededLayoutPlan(catalog, seed, poses, host, false, attempt);
            }
            return Fallback(seed);
        }
        SeededLayoutPlan Fallback(int seed)
        {
            int k = (int)(unchecked((uint)seed) & 1);
            return new SeededLayoutPlan(catalog, seed, fallbacks[k], fallbackHosts[k], true, MaxAttempts);
        }

        /// <summary>Number of major modules whose world-space position differs by at least <paramref name="distance"/> metres
        /// (by placement identity).</summary>
        public int MovedMajorModules(SeededLayoutPlan a, SeededLayoutPlan b, float distance = MinimumMajorMove)
        {
            var pa = a.Poses; var pb = b.Poses; int moved = 0;
            foreach (int i in major) if (Flat(pa[i].Position - pb[i].Position) >= distance) moved++;
            return moved;
        }
        /// <summary>What a player can actually see change: major modules in <paramref name="a"/> with no module of the same
        /// catalogue type at the same place (within <paramref name="distance"/>) in <paramref name="b"/>. Quarter turns count; swaps of identical copies at identical poses do not count.</summary>
        public int VisiblyChangedMajorModules(SeededLayoutPlan a, SeededLayoutPlan b, float distance = MinimumMajorMove)
        {
            var pa = a.Poses; var pb = b.Poses; int changed = 0;
            foreach (int i in major)
            {
                string type = catalog.Modules[i].CatalogueId;
                if (!major.Any(j => catalog.Modules[j].CatalogueId == type && Flat(pa[i].Position - pb[j].Position) < distance && pa[i].Yaw == pb[j].Yaw)) changed++;
            }
            return changed;
        }
        /// <summary>Several major modules moved, and the cargo is in a different indoor bay at least 4 m away.</summary>
        public bool VisiblyDifferent(SeededLayoutPlan a, SeededLayoutPlan b)
            => VisiblyChangedMajorModules(a, b) >= MinimumMovedMajorModules && a.BuildingPositionsSignature != b.BuildingPositionsSignature && a.CargoHostId != b.CargoHostId &&
               Flat(a.CargoPosition - b.CargoPosition) >= MinimumCargoMove &&
               Flat(a.Poses[catalog.Index("helicopter-landing-pad")].Position - b.Poses[catalog.Index("helicopter-landing-pad")].Position) >= 6f;
        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        /// <summary>Fixed required points plus this plan's cargo socket.</summary>
        public Vector3[] RequiredPoints(SeededLayoutPlan plan)
            => catalog.RequiredPoints.Concat(new[] { new Vector3(plan.CargoPosition.x, 0, plan.CargoPosition.z) }).ToArray();

        void SetExtraction(LayoutPose[] poses, int slot)
        {
            var centre = new Vector3(24, 0, slot == 0 ? 1 : -7);
            int yaw = slot == 0 ? 0 : 180;
            foreach (string id in new[] { "extraction-helicopter", "helicopter-landing-pad", "extraction-presentation" })
                poses[catalog.Index(id)] = new LayoutPose(centre + (id == "extraction-helicopter" ? Vector3.up * 5.8f : Vector3.zero), yaw);
        }
        LayoutSlot FindSlot(string id) => SeededLayoutSlots.Groups.SelectMany(g => g.Slots).Single(s => s.Id == id);
        LayoutPose[] Assign(LayoutPose[] poses, string[] table)
        {
            foreach (var row in table)
            {
                var parts = row.Split('=', ':'); int i = catalog.Index(parts[0]);
                if (!FindSlot(parts[1]).Options(catalog.Modules[i].CatalogueId, out var position, out _)) throw new InvalidOperationException(row);
                poses[i] = new LayoutPose(position, int.Parse(parts[2], CultureInfo.InvariantCulture));
            }
            return poses;
        }

        struct Placed { public Bounds Footprint; public Bounds[] Boxes; }
        bool Candidate(ref LayoutRandom random, out LayoutPose[] poses, out string reason)
        {
            poses = catalog.Baseline(); reason = "";
            var extractionRandom = random; SetExtraction(poses, extractionRandom.Range(2));
            foreach (var y in SeededLayoutSlots.YawOnly)
            {
                int i = catalog.Index(y.Key); poses[i] = new LayoutPose(poses[i].Position, y.Value[random.Range(y.Value.Length)]);
            }
            var placed = new List<KeyValuePair<int, Placed>>();
            var free = new HashSet<int>(movable);
            for (int i = 0; i < poses.Length; i++)
            {
                if (free.Contains(i)) continue;
                if (!ModuleOk(i, poses[i], out var p, out reason)) return false;
                placed.Add(new KeyValuePair<int, Placed>(i, p));
            }
            foreach (var group in SeededLayoutSlots.Groups)
            {
                var slots = (LayoutSlot[])group.Slots.Clone(); random.Shuffle(slots);
                var used = new bool[slots.Length];
                foreach (var id in group.Placements)
                {
                    int i = catalog.Index(id); var module = catalog.Modules[i]; bool done = false;
                    for (int s = 0; s < slots.Length && !done; s++)
                    {
                        if (used[s] || !slots[s].Options(module.CatalogueId, out var position, out var yaws)) continue;
                        var order = yaws.Where(module.AllowedYaw.Contains).ToArray(); random.Shuffle(order);
                        foreach (int yaw in order)
                        {
                            var pose = new LayoutPose(position, yaw);
                            if (!ModuleOk(i, pose, out var p, out _)) continue;
                            bool clear = true;
                            foreach (var other in placed) if (!PairOk(i, p, other.Key, other.Value, out _)) { clear = false; break; }
                            if (!clear) continue;
                            poses[i] = pose; placed.Add(new KeyValuePair<int, Placed>(i, p)); used[s] = done = true; break;
                        }
                    }
                    if (!done) { reason = id + " has no free valid slot"; return false; }
                }
            }
            return true;
        }

        bool ModuleOk(int i, LayoutPose pose, out Placed placed, out string reason)
        {
            var m = catalog.Modules[i]; reason = ""; placed = default;
            if (!m.AllowedYaw.Contains(pose.Yaw)) { reason = m.PlacementId + " rotation"; return false; }
            var f = pose.Bounds(m.Footprint); float margin = m.Boundary ? -.2f : .15f;
            if (f.min.x < catalog.Arena.min.x + margin || f.max.x > catalog.Arena.max.x - margin || f.min.z < catalog.Arena.min.z + margin || f.max.z > catalog.Arena.max.z - margin)
            { reason = m.PlacementId + " arena bounds"; return false; }
            if (m.Headroom > 0 && m.Headroom < 2.3f) { reason = m.PlacementId + " headroom"; return false; }
            var boxes = m.LocalBoxes.Select(pose.Bounds).ToArray();
            foreach (var r in catalog.FixedReservations)
            {
                if (r.kind == LargePrototypeLayout.ReservationKind.Encounter) continue; // Encounter zones contain cover; anchors are protected separately.
                var volume = Body(r.bounds);
                if (boxes.Any(b => Overlap(b, volume, .001f))) { reason = m.PlacementId + " reservation " + r.id; return false; }
            }
            placed = new Placed { Footprint = f, Boxes = boxes };
            return true;
        }
        bool PairOk(int i, Placed pa, int j, Placed pb, out string reason)
        {
            var a = catalog.Modules[i]; var b = catalog.Modules[j]; reason = "";
            if (a.Boundary && b.Boundary) return true; // Deliberate abutting fence-post joins.
            if (!a.Boundary && !b.Boundary && !a.Presentation && !b.Presentation && a.Headroom <= 0 && b.Headroom <= 0 && FlatOverlap(pa.Footprint, pb.Footprint, .001f))
            { reason = a.PlacementId + "/" + b.PlacementId + " footprints"; return false; }
            foreach (var aa in pa.Boxes) foreach (var bb in pb.Boxes)
            {
                if (Overlap(aa, bb, .001f)) { reason = a.PlacementId + "/" + b.PlacementId + " colliders"; return false; }
                if (aa.max.y > .12f && aa.min.y < 2.3f && bb.max.y > .12f && bb.min.y < 2.3f)
                {
                    var clearance = aa; float gap = Mathf.Max(a.Clearance, b.Clearance); clearance.Expand(new Vector3(gap * 2, 0, gap * 2));
                    if (Overlap(clearance, bb, .001f)) { reason = a.PlacementId + "/" + b.PlacementId + " physical clearance"; return false; }
                }
            }
            return true;
        }
        static Bounds Body(Bounds area)
        {
            area.SetMinMax(new Vector3(area.min.x, .1f, area.min.z), new Vector3(area.max.x, 2.3f, area.max.z)); return area;
        }

        /// <summary>Module placement validity: rotations, arena, reservations, overlaps, clearances, passages and fixed-route connectivity.</summary>
        public bool Validate(LayoutPose[] poses, out string reason)
        {
            reason = "";
            if (poses == null || poses.Length != catalog.Modules.Length) { reason = "Placement count"; return false; }
            var placed = new Placed[poses.Length];
            for (int i = 0; i < poses.Length; i++) if (!ModuleOk(i, poses[i], out placed[i], out reason)) return false;
            for (int i = 0; i < poses.Length; i++) for (int j = i + 1; j < poses.Length; j++)
                if (!PairOk(i, placed[i], j, placed[j], out reason)) return false;
            var obstacles = Obstacles(placed);
            foreach (int i in Enumerable.Range(0, poses.Length))
            foreach (var socket in catalog.Modules[i].Sockets.Where(s => s.id.Contains("passage")))
            {
                if (socket.clearance < 1.3f || !ClearPoint(poses[i].Point(socket.position), obstacles, .65f))
                { reason = catalog.Modules[i].PlacementId + " passage socket " + socket.id; return false; }
            }
            if (!Connected(obstacles, null, out reason)) return false;
            try { SeededFloorRoutes.CreatePaths(catalog, poses); }
            catch (InvalidOperationException error) { reason = error.Message; return false; }
            return true;
        }
        /// <summary>Full plan validity, including the selected cargo socket's clearance and reachability.</summary>
        public bool Validate(SeededLayoutPlan plan, out string reason)
        {
            var poses = plan.Poses;
            if (!Validate(poses, out reason)) return false;
            return CargoValid(poses, catalog.Index(plan.CargoHostId), out reason);
        }
        bool CargoValid(LayoutPose[] poses, int host, out string reason)
        {
            reason = "";
            var socket = catalog.Modules[host].Sockets.FirstOrDefault(s => s.id == SeededLayoutCatalog.CargoSocketId);
            if (socket.id == null) { reason = catalog.Modules[host].PlacementId + " has no cargo socket"; return false; }
            var point = poses[host].Point(socket.position);
            var zone = Body(new Bounds(new Vector3(point.x, 1, point.z), catalog.CargoClearance));
            if (!catalog.Arena.Contains(new Vector3(point.x, 0, point.z))) { reason = "Cargo outside arena"; return false; }
            foreach (var anchor in catalog.EncounterAnchors)
                if (Flat(anchor - point) < MinimumCargoEncounterDistance) { reason = "Cargo socket within encounter range of " + anchor; return false; }
            var placed = new Placed[poses.Length];
            for (int i = 0; i < poses.Length; i++) placed[i] = new Placed { Boxes = catalog.Modules[i].LocalBoxes.Select(poses[i].Bounds).ToArray() };
            for (int i = 0; i < poses.Length; i++)
                if (placed[i].Boxes.Any(b => Overlap(b, zone, .001f))) { reason = "Cargo socket blocked by " + catalog.Modules[i].PlacementId; return false; }
            foreach (var r in catalog.FixedReservations.Where(r => r.kind == LargePrototypeLayout.ReservationKind.Deployment || r.kind == LargePrototypeLayout.ReservationKind.Extraction))
                if (Overlap(Body(r.bounds), zone, .001f)) { reason = "Cargo inside " + r.id; return false; }
            return Connected(Obstacles(placed), new Vector3(point.x, 0, point.z), out reason);
        }
        static Bounds[] Obstacles(Placed[] placed) => placed.SelectMany(p => p.Boxes).Where(b => b.max.y > .12f && b.min.y < 2.3f).ToArray();
        static bool Overlap(Bounds a, Bounds b, float epsilon)
            => Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x) > epsilon &&
               Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z) > epsilon &&
               Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y) > epsilon;
        static bool FlatOverlap(Bounds a, Bounds b, float epsilon)
            => Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x) > epsilon && Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z) > epsilon;
        static bool ClearPoint(Vector3 p, Bounds[] obstacles, float radius)
            => !obstacles.Any(b => p.x > b.min.x - radius + .001f && p.x < b.max.x + radius - .001f && p.z > b.min.z - radius + .001f && p.z < b.max.z + radius - .001f);
        bool Connected(Bounds[] obstacles, Vector3? cargo, out string reason)
        {
            const float cell = .25f, radius = .65f;
            int width = Mathf.RoundToInt(catalog.Arena.size.x / cell), depth = Mathf.RoundToInt(catalog.Arena.size.z / cell);
            var blocked = new bool[width * depth]; var visited = new bool[blocked.Length];
            float minX = catalog.Arena.min.x, minZ = catalog.Arena.min.z;
            foreach (var box in obstacles)
            {
                int x0 = Mathf.Clamp(Mathf.FloorToInt((box.min.x - radius - minX) / cell), 0, width - 1), x1 = Mathf.Clamp(Mathf.FloorToInt((box.max.x + radius - minX) / cell), 0, width - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((box.min.z - radius - minZ) / cell), 0, depth - 1), z1 = Mathf.Clamp(Mathf.FloorToInt((box.max.z + radius - minZ) / cell), 0, depth - 1);
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float px = minX + (x + .5f) * cell, pz = minZ + (z + .5f) * cell;
                    if (px > box.min.x - radius && px < box.max.x + radius && pz > box.min.z - radius && pz < box.max.z + radius) blocked[z * width + x] = true;
                }
            }
            int Cell(Vector3 p) => Mathf.Clamp(Mathf.FloorToInt((p.z - minZ) / cell), 0, depth - 1) * width + Mathf.Clamp(Mathf.FloorToInt((p.x - minX) / cell), 0, width - 1);
            var points = catalog.RequiredPoints.Concat(catalog.FixedReservations.Where(r => r.kind == LargePrototypeLayout.ReservationKind.Corridor).Select(r => new Vector3(r.bounds.center.x, 0, r.bounds.center.z)))
                .Concat(cargo.HasValue ? new[] { cargo.Value } : Array.Empty<Vector3>()).ToArray();
            foreach (var p in points) if (!ClearPoint(p, obstacles, .45f) || blocked[Cell(p)]) { reason = "Blocked required point " + p; return false; }
            var queue = new Queue<int>(); int start = Cell(points[0]); queue.Enqueue(start); visited[start] = true;
            while (queue.Count > 0)
            {
                int v = queue.Dequeue(), x = v % width, z = v / width;
                void Visit(int n) { if (!blocked[n] && !visited[n]) { visited[n] = true; queue.Enqueue(n); } }
                if (x > 0) Visit(v - 1); if (x + 1 < width) Visit(v + 1); if (z > 0) Visit(v - width); if (z + 1 < depth) Visit(v + width);
            }
            foreach (var p in points) if (!visited[Cell(p)]) { reason = "Disconnected required point " + p; return false; }
            reason = ""; return true;
        }
    }
}
