using System.Collections.Generic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>
    /// PROMPT_55: builds the lane graph of a traced city (<see cref="RoadNetworkData"/> with polylines, heights and own widths). One lane per direction on the right, a Bezier connector for every turn, U-turns only at road
    /// ends. Junctions are joined only through shared nodes, so a flyover and the road below it can never connect. Junctions named in `signalNodes` get lights; the arm that lies along the widest road is phase 0.
    /// </summary>
    public static class TracedLaneGraphBuilder
    {
        public const float Step = 5f, DeadEndTrim = 11f, CornerMargin = 2f, MaxTrim = 34f;

        sealed class Arm { public int segment; public bool atStart; public Vector2 dir, from; public float half, trim, length; }

        /// <summary>Road length to leave free at both ends of every segment, so that the lanes stop where the junction area starts.</summary>
        public static void Trims(RoadNetworkData net, out float[] start, out float[] end)
        {
            int n = net.segments.Count; start = new float[n]; end = new float[n];
            var arms = new List<Arm>[net.nodes.Count];
            for (int i = 0; i < arms.Length; i++) arms[i] = new List<Arm>();
            for (int i = 0; i < n; i++)
            {
                var line = net.Centerline(i); var s = net.segments[i]; float half = net.WidthOf(i) * 0.5f, probe = Mathf.Min(20f, line.Length * 0.4f);
                arms[s.a].Add(new Arm { segment = i, atStart = true, dir = (line.PointAt(probe) - line.PointAt(0f)).normalized, from = line.PointAt(0f) - net.nodes[s.a].pos, half = half, length = line.Length });
                arms[s.b].Add(new Arm { segment = i, atStart = false, dir = (line.PointAt(line.Length - probe) - line.PointAt(line.Length)).normalized, from = line.PointAt(line.Length) - net.nodes[s.b].pos, half = half, length = line.Length });
            }
            for (int node = 0; node < arms.Length; node++)
            {
                var list = arms[node];
                foreach (var a in list)
                {
                    if (list.Count == 1) a.trim = DeadEndTrim;
                    else if (list.Count == 2) a.trim = 8f;
                    else
                    {
                        a.trim = 5f;
                        foreach (var b in list)
                        {
                            if (a == b) continue;
                            float cos = Vector2.Dot(a.dir, b.dir), sin = Mathf.Abs(a.dir.x * b.dir.y - a.dir.y * b.dir.x);
                            if (cos < -0.94f || (cos > 0.94f && Mathf.Abs(Cross(a.dir, b.from - a.from)) > a.half + b.half)) continue;   // straight on, or the other carriageway of the same road
                            // carriageways start beside the junction point: measured to where the two centre lines really cross
                            float shift = sin > 0.3f ? Mathf.Max(0f, Cross(b.from - a.from, b.dir) / Cross(a.dir, b.dir)) : 0f;
                            a.trim = Mathf.Max(a.trim, (b.half + a.half * cos) / Mathf.Max(0.2f, sin) + CornerMargin + shift);
                        }
                    }
                    a.trim = Mathf.Min(a.trim, MaxTrim, a.length * 0.4f);
                    if (a.atStart) start[a.segment] = a.trim; else end[a.segment] = a.trim;
                }
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        /// <summary>Height of the traced line at arc length s (measured on the ground plane).</summary>
        public static float HeightAt(Vector3[] line, float s)
        {
            float acc = 0f;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                float d = Vector2.Distance(new Vector2(line[i].x, line[i].z), new Vector2(line[i + 1].x, line[i + 1].z));
                if (s <= acc + d || i + 2 == line.Length) return Mathf.Lerp(line[i].y, line[i + 1].y, d > 1e-4f ? Mathf.Clamp01((s - acc) / d) : 0f);
                acc += d;
            }
            return line[0].y;
        }

        public static LaneGraphData Build(RoadNetworkData net, HashSet<int> signalNodes)
        {
            Trims(net, out var trimA, out var trimB);
            var lanes = new List<Lane>(); int nodes = net.nodes.Count;
            var inLanes = new List<int>[nodes]; var outLanes = new List<int>[nodes];
            for (int i = 0; i < nodes; i++) { inLanes[i] = new List<int>(); outLanes[i] = new List<int>(); }
            var junctions = new JunctionInfo[nodes];
            for (int i = 0; i < nodes; i++) { int d = net.Degree(i); junctions[i] = new JunctionInfo { position = net.nodes[i].pos, degree = d, signalised = d >= 3 && signalNodes != null && signalNodes.Contains(i) }; }

            for (int i = 0; i < net.segments.Count; i++)
            {
                var seg = net.segments[i]; var line = net.Centerline(i);
                float s0 = trimA[i], s1 = line.Length - trimB[i], off = net.LaneOffsetOf(i), w = net.WidthOf(i);
                int steps = Mathf.Max(2, Mathf.CeilToInt((s1 - s0) / Step));
                for (int dir = 0; dir < 2; dir++)
                {
                    bool fwd = dir == 0; var pts = new List<Vector2>(); var hs = new List<float>();
                    for (int k = 0; k <= steps; k++)
                    {
                        float s = fwd ? Mathf.Lerp(s0, s1, k / (float)steps) : Mathf.Lerp(s1, s0, k / (float)steps);
                        Vector2 tan = line.SmoothTangentAt(s, 6f); if (!fwd) tan = -tan;
                        // the middle of three neighbouring points: the traced corners become curves
                        Vector2 mid = (line.PointAt(s - 4f) + line.PointAt(s) * 2f + line.PointAt(s + 4f)) * 0.25f;
                        if (s < 4f || s > line.Length - 4f) mid = line.PointAt(s);
                        Vector2 p = mid + new Vector2(tan.y, -tan.x) * off;
                        // inside a tight bend the offset line can fold back: such points are dropped
                        if (pts.Count > 0 && k < steps && Vector2.Dot(p - pts[pts.Count - 1], tan) < 0.5f) continue;
                        pts.Add(p); hs.Add(seg.HasLine ? HeightAt(seg.line, s) : 0f);
                    }
                    int from = fwd ? seg.a : seg.b, to = fwd ? seg.b : seg.a;
                    var lane = new Lane { id = lanes.Count, segment = i, junction = to, points = pts.ToArray(), heights = hs.ToArray(), speedLimit = w >= 12f ? 14f : 11f };
                    lanes.Add(lane); outLanes[from].Add(lane.id); inLanes[to].Add(lane.id);
                }
            }

            // ---- signal phases: arms in line with the widest road are phase 0 ----
            for (int n = 0; n < nodes; n++)
            {
                Vector2 axis = Vector2.zero; float widest = -1f;
                foreach (int id in inLanes[n]) { var l = lanes[id]; float w = net.WidthOf(l.segment); if (w > widest) { widest = w; axis = EndDir(l); } }
                foreach (int id in inLanes[n]) lanes[id].phase = Mathf.Abs(Vector2.Dot(axis, EndDir(lanes[id]))) > 0.7071f ? 0 : 1;
            }

            var next = new Dictionary<int, List<int>>();
            for (int n = 0; n < nodes; n++)
                foreach (int a in inLanes[n])
                    foreach (int b in outLanes[n])
                    {
                        var la = lanes[a]; var lb = lanes[b]; bool uTurn = la.segment == lb.segment;
                        if (uTurn && inLanes[n].Count > 1) continue;
                        if (inLanes[n].Count > 2 && !Possible(la, lb)) continue;
                        Vector2 p0 = la.points[la.points.Length - 1], p3 = lb.points[0], t0 = EndDir(la), t3 = (lb.points[1] - lb.points[0]).normalized;
                        float gap = Vector2.Distance(p0, p3), k = uTurn ? gap * 0.67f : Mathf.Clamp(gap * 0.4f, 1f, 20f);
                        Vector2 p1 = p0 + t0 * k, p2 = p3 - t3 * k;
                        int m = Mathf.Max(6, Mathf.CeilToInt(gap / 2.5f) + 4);
                        var pts = new Vector2[m + 1]; var hs = new float[m + 1]; float h0 = la.heights[la.heights.Length - 1], h3 = lb.heights[0];
                        for (int q = 0; q <= m; q++)
                        {
                            float t = q / (float)m, u = 1f - t;
                            pts[q] = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3; hs[q] = Mathf.Lerp(h0, h3, t);
                            if (Mathf.Abs(h3 - h0) > 0.25f) hs[q] = SurfaceBetween(net, la.segment, lb.segment, pts[q]);
                        }
                        var c = new Lane { id = lanes.Count, isConnector = true, junction = n, points = pts, heights = hs, speedLimit = Mathf.Min(la.speedLimit, lb.speedLimit, 8f), next = new[] { b } };
                        lanes.Add(c);
                        if (!next.TryGetValue(a, out var l)) next[a] = l = new List<int>();
                        l.Add(c.id);
                    }
            foreach (var l in lanes) if (l.next == null) l.next = next.TryGetValue(l.id, out var x) ? x.ToArray() : new int[0];

            var data = ScriptableObject.CreateInstance<LaneGraphData>();
            data.rightHandTraffic = true; data.lanes = lanes.ToArray(); data.junctions = junctions; data.Prepare();
            return data;
        }

        /// <summary>No turn back over 120 degrees at a fork, and no swerve from one carriageway to the other inside a junction.</summary>
        static bool Possible(Lane a, Lane b)
        {
            Vector2 d = EndDir(a), e = (b.points[1] - b.points[0]).normalized, g = b.points[0] - a.points[a.points.Length - 1];
            float cos = Vector2.Dot(d, e); if (cos < -0.5f) return false;
            return cos < 0.9f || Mathf.Abs(Cross(d, g)) <= Mathf.Max(5f, Vector2.Dot(d, g) * 0.7f);
        }

        /// <summary>At the foot of a ramp: the height of the road whose centre line is nearer, blended where both are near.</summary>
        static float SurfaceBetween(RoadNetworkData net, int a, int b, Vector2 p)
        {
            float da = Project(net.Centerline(a), p, out float sa), db = Project(net.Centerline(b), p, out float sb);
            float wa = 1f / (0.2f + da * da), wb = 1f / (0.2f + db * db);
            return (HeightAt(net.segments[a].line, sa) * wa + HeightAt(net.segments[b].line, sb) * wb) / (wa + wb);
        }

        static float Project(Polyline2D line, Vector2 p, out float at)
        {
            float best = float.MaxValue; at = 0f;
            for (float s = 0f; s <= line.Length; s += 1f) { float d = (line.PointAt(s) - p).sqrMagnitude; if (d < best) { best = d; at = s; } }
            return Mathf.Sqrt(best);
        }

        static Vector2 EndDir(Lane l) => (l.points[l.points.Length - 1] - l.points[l.points.Length - 2]).normalized;

        /// <summary>Every lane can be reached from every other lane.</summary>
        public static bool StronglyConnected(LaneGraphData g)
        {
            if (g.lanes.Length == 0 || g.Reachable(0).Count != g.lanes.Length) return false;
            var back = new List<int>[g.lanes.Length];
            for (int i = 0; i < back.Length; i++) back[i] = new List<int>();
            foreach (var l in g.lanes) foreach (int n in l.next) back[n].Add(l.id);
            var seen = new HashSet<int>(); var stack = new Stack<int>(); stack.Push(0);
            while (stack.Count > 0) { int id = stack.Pop(); if (!seen.Add(id)) continue; foreach (int p in back[id]) stack.Push(p); }
            return seen.Count == g.lanes.Length;
        }
    }
}
