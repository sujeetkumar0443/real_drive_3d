using System;
using System.Collections.Generic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>
    /// PROMPT_58: the traffic's own copy of the lane graph with a second (inner) lane per direction on wide roads. The driving graph (navigation, levels, stops) is not changed: its lanes keep their ids and come first
    /// in the copy, the inner lanes and their connectors are added behind them. Turns are made from the correct lane: straight on from both, right from the outer lane, left from the inner lane where there is one.
    /// Where a wide road becomes narrow the inner lane joins the outer one by turns. An inner lane that cannot go on (dead end) or that has no room is left out.
    /// </summary>
    public static class InnerLaneBuilder
    {
        public const float MinWidth = 12f, OuterSpeed = 13f, InnerSpeed = 15f, MinSpacing = 2.6f, MinLength = 30f;
        const float TurnAngle = 35f, TightBend = 25f;

        /// <summary>Middle of the painted lane beside the centre line.</summary>
        public static float InnerOffset(float width) => width >= RoadNetworkData.VeryWide ? width * 0.2f : Mathf.Min(width, RoadNetworkData.MaxPaintedWidth) * 0.125f;

        static Lane Copy(Lane l) => new Lane { id = l.id, isConnector = l.isConnector, segment = l.segment, junction = l.junction, points = (Vector2[])l.points.Clone(), heights = (float[])l.heights.Clone(), next = (int[])l.next.Clone(), speedLimit = l.speedLimit, phase = l.phase };
        static Vector2 EndDir(Lane l) => (l.points[l.points.Length - 1] - l.points[l.points.Length - 2]).normalized;
        static Vector2 StartDir(Lane l) => (l.points[1] - l.points[0]).normalized;
        /// <summary>Degrees from the end of a to the start of b, right positive.</summary>
        static float Turn(Lane a, Lane b) => -Vector2.SignedAngle(EndDir(a), StartDir(b));

        /// <summary>`fits` says whether a car has room on a lane (the editor asks the colliders of the city).</summary>
        public static LaneGraphData Extend(RoadNetworkData net, LaneGraphData driving, Func<Lane, bool> fits)
        {
            var lanes = new List<Lane>(); foreach (var l in driving.lanes) { var c = Copy(l); c.Prepare(); lanes.Add(c); }
            int outerCount = lanes.Count; var innerOf = new Dictionary<int, Lane>();

            for (int i = 0; i < outerCount; i++)
            {
                var o = lanes[i]; if (o.isConnector || net.WidthOf(o.segment) < MinWidth || o.Length < MinLength) continue;
                var line = net.Centerline(o.segment); float off = InnerOffset(net.WidthOf(o.segment)); var pts = new List<Vector2>(); var hs = new List<float>(); bool ok = true;
                int n = Mathf.Max(3, Mathf.CeilToInt(o.Length / 5f));
                for (int k = 0; k <= n && ok; k++)
                {
                    float s = o.Length * k / n; Vector2 p = o.PointAt(s), dir = o.DirectionAt(s); float at = Nearest(line, p);
                    Vector2 mid = (line.PointAt(at - 4f) + line.PointAt(at) * 2f + line.PointAt(at + 4f)) * 0.25f; if (at < 4f || at > line.Length - 4f) mid = line.PointAt(at);
                    Vector2 q = mid + new Vector2(dir.y, -dir.x) * off;
                    if (pts.Count > 0 && k < n && Vector2.Dot(q - pts[pts.Count - 1], dir) < 0.5f) continue;
                    ok = Vector2.Distance(p, q) >= MinSpacing; pts.Add(q); hs.Add(o.HeightAt(s));
                }
                if (!ok || pts.Count < 3) continue;
                for (float s = 3f; s < o.Length - 3f && ok; s += 2f) ok = Vector2.Angle(o.DirectionAt(s - 3f), o.DirectionAt(s + 3f)) < TightBend;      // side by side round a sharp corner the bodies would touch
                if (!ok) continue;
                var inner = new Lane { isConnector = false, segment = o.segment, junction = o.junction, phase = o.phase, speedLimit = InnerSpeed, points = pts.ToArray(), heights = hs.ToArray() }; inner.Prepare();
                if (fits == null || fits(inner)) innerOf[i] = inner;
            }

            // the ways out of every inner lane; a lane without one is dropped, which can take the way out of the lane before it
            var ways = new Dictionary<int, List<Lane>>();       // outer id -> connectors of its inner lane; the target is kept in `goal`
            var goal = new Dictionary<Lane, (int outer, bool inner)>();
            Lane Connector(Lane a, Lane b, int node)
            {
                Vector2 p0 = a.points[a.points.Length - 1], p3 = b.points[0]; float gap = Vector2.Distance(p0, p3), k = Mathf.Clamp(gap * 0.4f, 1f, 20f), h0 = a.heights[a.heights.Length - 1], h3 = b.heights[0];
                Vector2 p1 = p0 + EndDir(a) * k, p2 = p3 - StartDir(b) * k; int m = Mathf.Max(6, Mathf.CeilToInt(gap / 2.5f) + 4); var pts = new Vector2[m + 1]; var hs = new float[m + 1];
                for (int q = 0; q <= m; q++) { float t = q / (float)m, u = 1f - t; pts[q] = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3; hs[q] = Mathf.Lerp(h0, h3, t); }
                var c = new Lane { isConnector = true, junction = node, points = pts, heights = hs, speedLimit = Mathf.Min(a.speedLimit, b.speedLimit, 8f) }; c.Prepare(); return c;
            }
            bool changed = true;
            while (changed)
            {
                changed = false; ways.Clear(); goal.Clear();
                foreach (int id in new List<int>(innerOf.Keys))
                {
                    var a = innerOf[id]; int node = a.junction; var list = new List<Lane>(); int degree = driving.junctions[node].degree;
                    foreach (int c in lanes[id].next)
                    {
                        int target = lanes[c].next[0]; var road = lanes[target]; if (road.segment == a.segment) continue;
                        float turn = Turn(a, road); if (turn > TurnAngle) continue;                                    // right turns belong to the outer lane
                        bool toInner = innerOf.TryGetValue(target, out var other); if (!toInner && degree < 2) continue;
                        var way = Connector(a, toInner ? other : road, node); if (fits != null && !fits(way)) continue;
                        goal[way] = (target, toInner); list.Add(way);
                    }
                    if (list.Count == 0) { innerOf.Remove(id); changed = true; } else ways[id] = list;
                }
            }

            foreach (var kv in innerOf) { kv.Value.id = lanes.Count; lanes.Add(kv.Value); }
            foreach (var kv in ways)
            {
                var next = new List<int>(); foreach (var way in kv.Value) { var g = goal[way]; way.id = lanes.Count; way.next = new[] { g.inner ? innerOf[g.outer].id : g.outer }; lanes.Add(way); next.Add(way.id); }
                innerOf[kv.Key].next = next.ToArray();
                // the outer lane gives its left turns to the inner lane
                var outer = lanes[kv.Key]; outer.speedLimit = Mathf.Min(outer.speedLimit, OuterSpeed); var keep = new List<int>();
                foreach (int c in outer.next) { var road = lanes[lanes[c].next[0]]; bool left = Turn(outer, road) < -TurnAngle && kv.Value.Exists(w => goal[w].outer == road.id); if (!left) keep.Add(c); }
                if (keep.Count > 0) outer.next = keep.ToArray();
            }
            // from a road with one lane straight on into the inner lane of a wide one
            for (int i = 0; i < outerCount; i++)
            {
                if (lanes[i].isConnector || innerOf.ContainsKey(i)) continue; var add = new List<int>(lanes[i].next);
                foreach (int c in lanes[i].next)
                {
                    int target = lanes[c].next[0]; if (!innerOf.TryGetValue(target, out var other) || lanes[target].segment == lanes[i].segment || Mathf.Abs(Turn(lanes[i], other)) > TurnAngle) continue;
                    var way = Connector(lanes[i], other, lanes[i].junction); if (fits != null && !fits(way)) continue; way.id = lanes.Count; way.next = new[] { other.id }; lanes.Add(way); add.Add(way.id);
                }
                lanes[i].next = add.ToArray();
            }
            // nobody may be caught: in a small loop where every way out was a left turn the outer lanes keep it, and an inner lane that only leads round and round gets a way over to the outer lane
            var merged = new List<int>();
            for (int round = 0; round < 2; round++)
            {
                var home = LeadsHome(lanes); if (home.Count == lanes.Count) break;
                if (round == 0) { for (int i = 0; i < outerCount; i++) if (!home.Contains(i) && !lanes[i].isConnector) { var all = new List<int>(lanes[i].next); foreach (int c in driving.lanes[i].next) if (!all.Contains(c)) all.Add(c); lanes[i].next = all.ToArray(); } continue; }
                foreach (var kv in ways)
                {
                    var a = innerOf[kv.Key]; if (home.Contains(a.id)) continue; var next = new List<int>(a.next);
                    foreach (var g in new List<(int outer, bool inner)>(kv.Value.ConvertAll(q => goal[q]))) { if (!g.inner || !home.Contains(g.outer)) continue; var way = Connector(a, lanes[g.outer], a.junction); if (fits != null && !fits(way)) continue; way.id = lanes.Count; way.next = new[] { g.outer }; lanes.Add(way); next.Add(way.id); merged.Add(a.junction); }
                    a.next = next.ToArray();
                }
            }
            var data = ScriptableObject.CreateInstance<LaneGraphData>(); data.rightHandTraffic = true; data.lanes = lanes.ToArray(); data.junctions = (JunctionInfo[])driving.junctions.Clone();
            // two lanes become one: the point gets the priority rules of a junction, so the cars take turns
            foreach (var kv in ways) foreach (var way in kv.Value) if (!goal[way].inner && data.junctions[way.junction].degree < 3) data.junctions[way.junction].degree = 3;
            foreach (int j in merged) if (data.junctions[j].degree < 3) data.junctions[j].degree = 3;
            data.Prepare(); return data;
        }

        /// <summary>The lanes from which a car can reach lane 0, and with it the whole network of the navigation.</summary>
        static HashSet<int> LeadsHome(List<Lane> lanes)
        {
            var home = new HashSet<int> { 0 }; for (bool more = true; more;) { more = false; foreach (var l in lanes) if (!home.Contains(l.id) && Array.Exists(l.next, home.Contains)) { home.Add(l.id); more = true; } } return home;
        }

        static float Nearest(Polyline2D line, Vector2 p)
        {
            float best = float.MaxValue, at = 0f;
            for (float s = 0f; s <= line.Length; s += 1f) { float d = (line.PointAt(s) - p).sqrMagnitude; if (d < best) { best = d; at = s; } }
            for (float s = at - 1f; s <= at + 1f; s += 0.1f) { float d = (line.PointAt(s) - p).sqrMagnitude; if (d < best) { best = d; at = s; } }
            return at;
        }
    }
}
