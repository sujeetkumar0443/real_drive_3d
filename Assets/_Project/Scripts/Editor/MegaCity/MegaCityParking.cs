using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_58: bakes the parked cars of World_MegaCity: rows in the car parks and yards of the pack, and single file along the kerb where the road is wide enough beside the driven lanes. Everything is tested against the colliders of the city.</summary>
    public static class MegaCityParking
    {
        public const float LaneHalf = 1.1f, LaneClear = 0.3f, StopClear = ParkedCarPlanner.RingClearance, BusClear = 14f, JunctionClear = 16f, ZebraClear = 7f;
        public const int MostCars = 400, MostPerYard = 42;
        const int Cell = 2; const float BayWidth = 2.8f, BayLength = 5.4f, Aisle = 6.6f;

        public struct Model { public int fleet; public Vector3 size, centre; }

        /// <summary>Zebra crossings of the pack: centre, walking direction (unit), half length along it (kerb to kerb), half width.</summary>
        public struct Zebra { public Vector3 centre; public Vector2 across; public float halfLength, halfWidth; }

        public static List<Zebra> Zebras()
        {
            var tris = new List<Vector3[]>();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath("Assets/_Project/Art/Generated/MegaCity/CityMeshes.asset").OfType<Mesh>().Where(m => m.name.Contains("ZebraCrossing")))
            { var v = m.vertices; var t = m.triangles; for (int i = 0; i < t.Length; i += 3) tris.Add(new[] { v[t[i]], v[t[i + 1]], v[t[i + 2]] }); }
            var parent = Enumerable.Range(0, tris.Count).ToArray(); int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < tris.Count; i++) foreach (var p in tris[i]) { var k = Vector3Int.RoundToInt(p * 5f); if (at.TryGetValue(k, out int j)) parent[Find(i)] = Find(j); else at[k] = i; }
            var list = new List<Zebra>();
            foreach (var g in Enumerable.Range(0, tris.Count).GroupBy(Find))
            {
                var pts = g.SelectMany(i => tris[i]).ToArray(); var flat = pts.Select(p => new Vector2(p.x, p.z)).ToArray(); Box(flat, out var c, out var axis, out var half);
                var z = new Zebra { centre = new Vector3(c.x, pts.Average(p => p.y), c.y), across = axis, halfLength = half.x, halfWidth = half.y }; list.Add(z);
            }
            return list;
        }

        /// <summary>Smallest rectangle round points: centre, direction of the long side, half sizes (long, short).</summary>
        static void Box(Vector2[] p, out Vector2 centre, out Vector2 axis, out Vector2 half)
        {
            float best = float.MaxValue; centre = axis = half = default;
            for (int deg = 0; deg < 90; deg += 1)
            {
                float r = deg * Mathf.Deg2Rad; Vector2 a = new Vector2(Mathf.Cos(r), Mathf.Sin(r)), b = new Vector2(-a.y, a.x); float a0 = float.MaxValue, a1 = -a0, b0 = a0, b1 = -a0;
                foreach (var q in p) { float x = Vector2.Dot(q, a), y = Vector2.Dot(q, b); a0 = Mathf.Min(a0, x); a1 = Mathf.Max(a1, x); b0 = Mathf.Min(b0, y); b1 = Mathf.Max(b1, y); }
                float area = (a1 - a0) * (b1 - b0); if (area >= best - 0.01f) continue; best = area; centre = a * (a0 + a1) * 0.5f + b * (b0 + b1) * 0.5f; bool longA = a1 - a0 >= b1 - b0; axis = longA ? a : b; half = longA ? new Vector2(a1 - a0, b1 - b0) * 0.5f : new Vector2(b1 - b0, a1 - a0) * 0.5f;
            }
        }

        public static List<ParkedCar> Plan(RoadNetworkData net, LaneGraphData lanes, Vector2[] stops, Vector2[] buses, Model[] models, List<ParkedCar> already, float roadY, StringBuilder log)
        {
            var rng = new System.Random(5801); var cars = new List<ParkedCar>(already); var prints = already.Select(c => Print(c, models)).ToList(); var zebras = Zebras(); int colours = TrafficPaint.Palette.Length;
            // lane points in a coarse grid
            var laneCells = new Dictionary<Vector2Int, List<Vector3>>(); foreach (var l in lanes.lanes) for (float s = 0f; s <= l.Length; s += 1f) { var q = l.PointAt(s); var k = Vector2Int.FloorToInt(q / 8f); if (!laneCells.TryGetValue(k, out var list)) laneCells[k] = list = new List<Vector3>(); list.Add(new Vector3(q.x, l.HeightAt(s), q.y)); }
            float ToLane(Vector2 p) { float b = 99f; var k = Vector2Int.FloorToInt(p / 8f); for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) if (laneCells.TryGetValue(k + new Vector2Int(x, y), out var list)) foreach (var q in list) b = Mathf.Min(b, Vector2.Distance(p, new Vector2(q.x, q.z))); return b; }

            bool Fits(Vector2 p, float yaw, in Model m, float y0, out float y)
            {
                y = 0f; var f = Footprint.Of(p, yaw, 0f, 0f, m.size.x, m.size.z); Vector2 right = new Vector2(f.f.y, -f.f.x);
                if (stops.Any(s => Vector2.Distance(s, p) < StopClear) || buses.Any(s => Vector2.Distance(s, p) < BusClear)) return false;
                foreach (var z in zebras) { Vector2 d = p - new Vector2(z.centre.x, z.centre.z); if (Mathf.Abs(Vector2.Dot(d, z.across)) < z.halfLength + 4f && Mathf.Abs(d.x * z.across.y - d.y * z.across.x) < z.halfWidth + ZebraClear) return false; }
                float low = float.MaxValue, high = float.MinValue;
                for (int i = -1; i <= 1; i++) for (int k = -2; k <= 2; k++)
                    {
                        Vector2 q = p + right * (i * (f.hw + 0.1f)) + f.f * (k * 0.5f * (f.hl + 0.1f));
                        if (!MegaCityRoads.Surface(new Vector3(q.x, y0, q.y), out var hit, out var type) || type != SurfaceType.Asphalt) return false; low = Mathf.Min(low, hit.point.y); high = Mathf.Max(high, hit.point.y);
                        if (ToLane(q) < LaneHalf + LaneClear) return false;
                    }
                if (high - low > 0.12f) return false; y = (low + high) * 0.5f;
                if (Physics.OverlapBox(new Vector3(p.x, y + 1f, p.y), new Vector3(m.size.x * 0.5f + 0.25f, 0.8f, m.size.z * 0.5f + 0.25f), Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore).Any(c => MegaCityRoads.IsSolid(c) || c.name == "Trunks")) return false;
                foreach (var o in prints) if ((o.c - p).sqrMagnitude < 64f && Footprint.Penetration(Grow(f, 0.3f), o) > 0f) return false;
                return true;
            }
            int[] recentModel = { -1, -1, -1 }, recentColour = { -1, -1 };
            void Add(Vector2 p, float yaw, int model, float y)
            {
                int c; do c = rng.Next(colours); while (c == recentColour[0] || c == recentColour[1]); recentColour[1] = recentColour[0]; recentColour[0] = c; recentModel[2] = recentModel[1]; recentModel[1] = recentModel[0]; recentModel[0] = model;
                float r = yaw * Mathf.Deg2Rad; Vector2 fw = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fw.y, -fw.x); var m = models[model];
                cars.Add(new ParkedCar { pos = p - fw * m.centre.z - right * m.centre.x, yaw = yaw, model = (byte)model, colour = (byte)c, y = y - roadY }); prints.Add(Footprint.Of(p, yaw, 0f, 0f, m.size.x, m.size.z));
            }
            int Pick() { int m; do m = rng.Next(models.Length); while (Array.IndexOf(recentModel, m) >= 0); return m; }

            // ---- kerbs ----
            int kerb = 0;
            foreach (var l in lanes.lanes)
            {
                if (l.isConnector || net.segments[l.segment].elevated || l.Length < 2f * JunctionClear + 6f) continue;
                for (float s = JunctionClear; s < l.Length - JunctionClear;)
                {
                    int model = Pick(); var m = models[model]; float half = m.size.z * 0.5f; Vector2 q = l.PointAt(s), d = l.DirectionAt(s), right = new Vector2(d.y, -d.x); float free = Free(q, right, l.HeightAt(s)), need = LaneHalf + LaneClear + m.size.x + 0.15f;
                    bool ok = free >= need && free < 7f;                                                             // 7 m and more: the mouth of a yard or driveway
                    for (int k = -1; k <= 1 && ok; k += 2) { float at = s + k * (half + 1f); Vector2 o = l.PointAt(at), e = l.DirectionAt(at); float other = Free(o, new Vector2(e.y, -e.x), l.HeightAt(at)); ok = other >= need && Mathf.Abs(other - free) < 0.6f; }
                    if (!ok) { s += 2f; continue; }
                    if (rng.NextDouble() < 0.25) { s += 6f; continue; }                                               // a free place now and then
                    float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg; Vector2 p = q + right * (free - 0.15f - m.size.x * 0.5f);
                    if (Fits(p, yaw, m, l.HeightAt(s), out float y)) { Add(p, yaw, model, y); kerb++; s += m.size.z + 1.2f + (float)rng.NextDouble() * 2.5f; } else s += 2f;
                }
            }

            // ---- yards: asphalt that is not road ----
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity; foreach (var n in net.nodes) { min = Vector2.Min(min, n.pos); max = Vector2.Max(max, n.pos); } min -= Vector2.one * 170f; max += Vector2.one * 60f; int w = Mathf.CeilToInt((max.x - min.x) / Cell), h = Mathf.CeilToInt((max.y - min.y) / Cell);
            var road = new bool[w * h]; for (int i = 0; i < net.segments.Count; i++) { var line = net.Centerline(i); float reach = net.WidthOf(i) * 0.5f + 1.5f; int span = Mathf.CeilToInt(reach / Cell); for (float s = 0f; s <= line.Length; s += 1f) { var q = (line.PointAt(s) - min) / Cell; int cx = (int)q.x, cy = (int)q.y; for (int y = -span; y <= span; y++) for (int x = -span; x <= span; x++) { int u = cx + x, v = cy + y; if (u >= 0 && v >= 0 && u < w && v < h && x * x + y * y <= reach * reach / Cell / Cell) road[v * w + u] = true; } } }
            var yard = new byte[w * h];       // 1 asphalt, 2 something solid
            // every fourth place first; only round asphalt found there every place is tested
            const int Block = 4; int bw = w / Block + 1, bh = h / Block + 1; var near = new bool[bw * bh];
            for (int v = 0; v < h; v += Block) for (int u = 0; u < w; u += Block) { Vector2 q = min + new Vector2(u + 0.5f, v + 0.5f) * Cell; if (road[v * w + u] || !Physics.Raycast(new Vector3(q.x, 5f, q.y), Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)) continue; var mark = hit.collider.GetComponent<SurfaceMarker>(); if (mark == null || mark.Surface != SurfaceType.Asphalt) continue; for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) { int a = u / Block + x, b = v / Block + y; if (a >= 0 && b >= 0 && a < bw && b < bh) near[b * bw + a] = true; } }
            for (int v = 0; v < h; v++) for (int u = 0; u < w; u++) { if (road[v * w + u] || !near[v / Block * bw + u / Block]) continue; Vector2 q = min + new Vector2(u + 0.5f, v + 0.5f) * Cell; if (!Physics.Raycast(new Vector3(q.x, 5f, q.y), Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)) continue; var mark = hit.collider.GetComponent<SurfaceMarker>(); yard[v * w + u] = MegaCityRoads.IsSolid(hit.collider) ? (byte)2 : mark != null && mark.Surface == SurfaceType.Asphalt ? (byte)1 : (byte)0; }
            var seen = new bool[w * h]; int yards = 0;
            for (int start = 0; start < yard.Length; start++)
            {
                if (seen[start] || yard[start] != 1) continue; var cells = new List<int>(); int solid = 0; var stack = new Stack<int>(); stack.Push(start); seen[start] = true;
                while (stack.Count > 0) { int k = stack.Pop(); cells.Add(k); int x = k % w, y = k / w; for (int n = 0; n < 4; n++) { int u = x + (n == 0 ? 1 : n == 1 ? -1 : 0), v = y + (n == 2 ? 1 : n == 3 ? -1 : 0); if (u < 0 || v < 0 || u >= w || v >= h) continue; int o = v * w + u; if (yard[o] == 2) solid++; if (seen[o] || yard[o] != 1) continue; seen[o] = true; stack.Push(o); } }
                if (cells.Count * Cell * Cell < 260) continue;
                var pts = cells.Select(k => min + new Vector2(k % w + 0.5f, k / w + 0.5f) * Cell).ToArray(); Box(pts, out var c, out var axis, out var half); var side = new Vector2(-axis.y, axis.x); half += Vector2.one * (Cell * 0.5f); Physics.Raycast(new Vector3(pts[0].x, 5f, pts[0].y), Vector3.down, out var ground, 8f); float y0 = ground.point.y; int before = cars.Count;
                bool busy = solid > cells.Count * 0.12f; float fill = busy ? 0.3f : 0.62f;      // a yard full of pumps or walls gets only a few cars
                int row = 0;
                for (float v = 0.6f + BayLength * 0.5f; v < half.y * 2f - 0.6f - BayLength * 0.5f + 0.1f && cars.Count - before < MostPerYard; row++)
                {
                    for (float u = 1f + BayWidth * 0.5f; u < half.x * 2f - 1f; u += BayWidth)
                    {
                        if (rng.NextDouble() > fill || cars.Count >= MostCars || cars.Count - before >= MostPerYard) continue; Vector2 p = c + axis * (u - half.x) + side * (v - half.y); if (ToLane(p) < 7f) continue;
                        int model = Pick(); if (models[model].size.z > BayLength - 0.2f) continue; float yaw = Mathf.Atan2(side.x, side.y) * Mathf.Rad2Deg + (row % 2 == 0 ? 180f : 0f) + (rng.NextDouble() < 0.25 ? 180f : 0f) + ((float)rng.NextDouble() - 0.5f) * 3f;
                        if (Fits(p, yaw, models[model], y0, out float y)) Add(p, yaw, model, y);
                    }
                    v += row % 2 == 0 ? BayLength + Aisle : BayLength + 0.3f;       // edge row, aisle, two rows back to back, aisle ...
                }
                if (cars.Count > before) { yards++; log.AppendLine($"  yard at ({c.x:0}, {c.y:0}), {cells.Count * Cell * Cell} m2{(busy ? ", with obstacles" : "")}: {cars.Count - before} cars"); }
            }
            log.AppendLine($"PARKED CARS: {cars.Count} = {already.Count} on the pack's own places, {kerb} along kerbs, {cars.Count - already.Count - kerb} in {yards} car parks and yards; {zebras.Count} zebra crossings kept free");
            return cars;
        }

        static float Free(Vector2 q, Vector2 right, float y)
        {
            float free = 0f; for (float r = 0.25f; r < 9f; r += 0.25f) { var o = q + right * r; if (!MegaCityRoads.Surface(new Vector3(o.x, y, o.y), out var hit, out var type) || type != SurfaceType.Asphalt || Mathf.Abs(hit.point.y - y) > 0.1f) break; free = r; }
            return free;
        }
        static Footprint Grow(Footprint f, float by) { f.hw += by; f.hl += by; return f; }
        public static Footprint Print(ParkedCar c, Model[] models) { var m = models[c.model]; return Footprint.Of(c.pos, c.yaw, m.centre.x, m.centre.z, m.size.x, m.size.z); }
    }
}
