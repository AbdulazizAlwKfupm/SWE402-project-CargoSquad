using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.Maps
{
    /// <summary>Presentation paths on a quarter-metre orthogonal grid, built after all module poses are final.</summary>
    public sealed class SeededFloorRoutes : MonoBehaviour
    {
        public Vector3[] Main { get; private set; }
        public readonly List<Vector3[]> Branches = new List<Vector3[]>();
        Material paint;
        const float Cell = .25f;
        public void Build(SeededLayoutCatalog catalog, SeededLayoutPlan plan, Material existingPaint)
        {
            paint = existingPaint;
            var paths = CreatePaths(catalog, plan.Poses);
            Main = paths[0]; Draw(Main, "Main Freight Route");
            Branches.AddRange(paths.Skip(1));
            int number = 0;
            foreach (string id in new[] { "warehouse-01", "warehouse-02", "bulk-storage-shed" })
            {
                var pose = plan.Poses[catalog.Index(id)]; var branch = Branches[number];
                Draw(branch, "Cargo Room Branch " + ++number);
                var entrance = branch.Last();
                var outward = LayoutPose.Rotate(id == "bulk-storage-shed" ? Vector3.forward : Vector3.back, pose.Yaw);
                var label = new GameObject("CARGO BAY " + number.ToString("00"), typeof(TextMeshPro));
                label.transform.SetParent(transform, false); label.transform.position = entrance + outward * .9f + Vector3.up * .09f;
                label.transform.rotation = Quaternion.Euler(90, pose.Yaw + (id == "bulk-storage-shed" ? 180 : 0), 0);
                var text = label.GetComponent<TextMeshPro>(); text.text = label.name; text.fontSize = 3; text.color = new Color(.87f, .59f, .15f);
                text.alignment = TextAlignmentOptions.Center; text.rectTransform.sizeDelta = new Vector2(3, .5f);
                text.textWrappingMode = TextWrappingModes.NoWrap;
            }
        }
        public static Vector3[][] CreatePaths(SeededLayoutCatalog catalog, LayoutPose[] poses)
        {
            var obstacles = new List<Bounds>();
            for (int i = 0; i < poses.Length; i++)
            {
                var m = catalog.Modules[i];
                if (m.Presentation || m.Headroom > 0) continue;
                if (!m.Boundary) obstacles.Add(poses[i].Bounds(m.Footprint));
                else obstacles.AddRange(m.LocalBoxes.Select(poses[i].Bounds));
            }
            Vector3 start = catalog.Reservations.Single(r => r.kind == LargePrototypeLayout.ReservationKind.Deployment).bounds.center;
            start.y = 0;
            var end = poses[catalog.Index("helicopter-landing-pad")].Position; end.y = 0;
            var main = Path(start, new[] { new Vector3(start.x, 0, -7) }, obstacles, catalog.Arena)
                .Concat(Path(new Vector3(start.x, 0, -7), new[] { new Vector3(20, 0, -7) }, obstacles, catalog.Arena).Skip(1))
                .Concat(Path(new Vector3(20, 0, -7), new[] { end }, obstacles, catalog.Arena).Skip(1)).ToArray();
            var paths = new List<Vector3[]> { main };
            foreach (string id in new[] { "warehouse-01", "warehouse-02", "bulk-storage-shed" })
            {
                int i = catalog.Index(id); var pose = poses[i];
                var entrance = pose.Point(new Vector3(0, 0, id == "bulk-storage-shed" ? 3.7f : -4.6f));
                var outward = LayoutPose.Rotate(id == "bulk-storage-shed" ? Vector3.forward : Vector3.back, pose.Yaw);
                var branch = Path(entrance + outward * 2, main, obstacles, catalog.Arena).Reverse().ToList();
                AppendOrthogonal(branch, entrance); paths.Add(branch.ToArray());
            }
            // Validate every segment against solid body-height geometry, including the doorway tail inside the host footprint.
            var boxes = catalog.Modules.SelectMany((m, i) => m.LocalBoxes.Select(poses[i].Bounds)).Where(b => b.max.y > .12f && b.min.y < 2.3f).ToArray();
            foreach (var path in paths) for (int i = 1; i < path.Length; i++)
            {
                var a = path[i - 1]; var b = path[i];
                foreach (var box in boxes)
                    if (Mathf.Max(a.x,b.x) > box.min.x - .08f && Mathf.Min(a.x,b.x) < box.max.x + .08f &&
                        Mathf.Max(a.z,b.z) > box.min.z - .08f && Mathf.Min(a.z,b.z) < box.max.z + .08f)
                        throw new InvalidOperationException("Floor route intersects solid geometry at " + a);
            }
            return paths.ToArray();
        }
        static void AppendOrthogonal(List<Vector3> points, Vector3 end)
        {
            var last = points[points.Count - 1];
            if (Mathf.Abs(last.x - end.x) > .001f && Mathf.Abs(last.z - end.z) > .001f) points.Add(new Vector3(end.x, 0, last.z));
            if ((points[points.Count - 1] - end).sqrMagnitude > .00001f) points.Add(end);
        }
        public static Vector3[] Path(Vector3 from, IEnumerable<Vector3> goals, List<Bounds> obstacles, Bounds arena)
        {
            int width = Mathf.RoundToInt(arena.size.x / Cell) + 1, depth = Mathf.RoundToInt(arena.size.z / Cell) + 1;
            int Index(Vector3 p) => Mathf.Clamp(Mathf.RoundToInt((p.z - arena.min.z) / Cell), 0, depth - 1) * width + Mathf.Clamp(Mathf.RoundToInt((p.x - arena.min.x) / Cell), 0, width - 1);
            Vector3 Point(int i) => new Vector3(arena.min.x + i % width * Cell, 0, arena.min.z + i / width * Cell);
            var blocked = new bool[width * depth];
            foreach (var box in obstacles)
            {
                int x0 = Mathf.Clamp(Mathf.FloorToInt((box.min.x - .2f - arena.min.x) / Cell) + 1, 0, width - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt((box.max.x + .2f - arena.min.x) / Cell) - 1, 0, width - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((box.min.z - .2f - arena.min.z) / Cell) + 1, 0, depth - 1);
                int z1 = Mathf.Clamp(Mathf.CeilToInt((box.max.z + .2f - arena.min.z) / Cell) - 1, 0, depth - 1);
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) blocked[z * width + x] = true;
            }
            bool Clear(int i) => !blocked[i];
            var goalArray = goals.ToArray(); var targets = new HashSet<int>(goalArray.Select(Index));
            int start = Index(from), found = -1;
            var parent = Enumerable.Repeat(-1, width * depth).ToArray(); var queue = new Queue<int>();
            parent[start] = start; queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(); if (targets.Contains(i)) { found = i; break; }
                void Visit(int n) { if (parent[n] < 0 && Clear(n)) { parent[n] = i; queue.Enqueue(n); } }
                int x = i % width, z = i / width;
                if (x > 0) Visit(i - 1); if (x < width - 1) Visit(i + 1);
                if (z > 0) Visit(i - width); if (z < depth - 1) Visit(i + width);
            }
            if (found < 0) throw new InvalidOperationException("No clear orthogonal floor route from " + from);
            var result = new List<Vector3>(); for (int i = found;; i = parent[i]) { result.Add(Point(i)); if (i == start) break; }
            result.Reverse();
            var exact = new List<Vector3> { from }; foreach (var p in result) AppendOrthogonal(exact, p);
            AppendOrthogonal(exact, goalArray.First(p => Index(p) == found));
            return exact.ToArray();
        }
        void Draw(IEnumerable<Vector3> path, string name)
        {
            var points = path.ToArray(); float along = 0;
            // Continuous dash phase survives corners. No primitive colliders are created.
            for (int i = 1; i < points.Length; i++)
            {
                var delta = points[i] - points[i - 1]; float length = delta.magnitude;
                for (float d = 0; d < length - .001f;)
                {
                    float phase = along % 1.8f; float step = Mathf.Min(length - d, (phase < 1.2f ? 1.2f : 1.8f) - phase);
                    if (step < .0001f) { along += .001f; continue; }
                    if (phase < 1.2f)
                    {
                        var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); g.transform.SetParent(transform, false);
                        g.transform.position = points[i - 1] + delta.normalized * (d + step * .5f) + Vector3.up * .075f;
                        g.transform.rotation = Quaternion.LookRotation(delta.normalized);
                        g.transform.localScale = new Vector3(.16f, 1, step);
                        g.GetComponent<MeshFilter>().sharedMesh = Quad;
                        var renderer = g.GetComponent<MeshRenderer>(); renderer.sharedMaterial = paint; renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    d += step; along += step;
                }
            }
        }
        static Mesh quad;
        static Mesh Quad
        {
            get
            {
                if (quad) return quad;
                quad = new Mesh { name = "Shared floor paint quad", vertices = new[] { new Vector3(-.5f,0,-.5f), new Vector3(-.5f,0,.5f), new Vector3(.5f,0,.5f), new Vector3(.5f,0,-.5f) }, triangles = new[] { 0,1,2,0,2,3 }, normals = Enumerable.Repeat(Vector3.up,4).ToArray(), uv = new[] { Vector2.zero,Vector2.up,Vector2.one,Vector2.right } };
                return quad;
            }
        }
    }
}
