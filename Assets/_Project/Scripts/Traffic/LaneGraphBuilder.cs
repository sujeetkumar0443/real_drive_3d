using System.Collections.Generic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>
    /// Builds the lane graph from the road network: one lane per direction on the right-hand side (offset = RoadNetworkData.LaneOffset),
    /// and a Bezier connector through every junction for every allowed turn (no U-turns except at the cul-de-sac). Junctions with four or more
    /// roads are signalised. Deterministic; pure data out.
    /// </summary>
    public static class LaneGraphBuilder
    {
        public static LaneGraphData Build(RoadNetworkData net, MapSettings cfg)
        {
            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            var res = RoadGeometryBuilder.Build(net, cfg, geo);
            var lanes = new List<Lane>();
            var data = ScriptableObject.CreateInstance<LaneGraphData>();
            data.rightHandTraffic = true;

            var junctions = new JunctionInfo[net.nodes.Count];
            for (int n = 0; n < junctions.Length; n++)
            {
                int deg = net.Degree(n);
                junctions[n] = new JunctionInfo { position = net.nodes[n].pos, degree = deg, signalised = deg >= 4 };
            }

            // ---- road lanes ----
            var inLanes = new List<int>[net.nodes.Count]; var outLanes = new List<int>[net.nodes.Count];
            for (int n = 0; n < net.nodes.Count; n++) { inLanes[n] = new List<int>(); outLanes[n] = new List<int>(); }
            for (int i = 0; i < net.segments.Count; i++)
            {
                var seg = net.segments[i];
                var line = res.centerlines[i];
                float s0 = res.trimStart[i], s1 = line.Length - res.trimEnd[i];
                if (s1 - s0 < 2f) continue;
                float off = net.LaneOffset(seg.kind);
                float limit = seg.kind == RoadKind.Highway ? 22f : seg.kind == RoadKind.Ring ? 16f : seg.kind == RoadKind.Lane ? 8f : 11f;
                for (int dir = 0; dir < 2; dir++)
                {
                    bool fwd = dir == 0;
                    int steps = Mathf.Max(2, Mathf.CeilToInt((s1 - s0) / 5f));
                    var pts = new Vector2[steps + 1];
                    for (int k = 0; k <= steps; k++)
                    {
                        float t = k / (float)steps;
                        float s = fwd ? Mathf.Lerp(s0, s1, t) : Mathf.Lerp(s1, s0, t);
                        Vector2 tan = line.SmoothTangentAt(s); if (!fwd) tan = -tan;
                        Vector2 right = new Vector2(tan.y, -tan.x);
                        pts[k] = line.PointAt(s) + right * off;
                    }
                    int from = fwd ? seg.a : seg.b, to = fwd ? seg.b : seg.a;
                    var lane = new Lane { id = lanes.Count, segment = i, junction = to, points = pts, speedLimit = limit };
                    Vector2 endDir = (pts[pts.Length - 1] - pts[pts.Length - 2]).normalized;
                    lane.phase = Mathf.Abs(endDir.x) > Mathf.Abs(endDir.y) ? 0 : 1;
                    lanes.Add(lane);
                    outLanes[from].Add(lane.id); inLanes[to].Add(lane.id);
                }
            }

            // ---- connectors ----
            var nextLists = new Dictionary<int, List<int>>();
            for (int n = 0; n < net.nodes.Count; n++)
                foreach (int a in inLanes[n])
                    foreach (int b in outLanes[n])
                    {
                        var la = lanes[a]; var lb = lanes[b];
                        bool uTurn = la.segment == lb.segment;
                        if (uTurn && !net.nodes[n].culDeSac) continue;
                        Vector2 p0 = la.points[la.points.Length - 1], p3 = lb.points[0];
                        Vector2 t0 = (p0 - la.points[la.points.Length - 2]).normalized, t3 = (lb.points[1] - lb.points[0]).normalized;
                        float k = Mathf.Clamp(Vector2.Distance(p0, p3) * 0.4f, 2f, 20f);
                        if (uTurn) k = 15f;
                        Vector2 p1 = p0 + t0 * k, p2 = p3 - t3 * k;
                        int n2 = Mathf.Max(6, Mathf.CeilToInt(Vector2.Distance(p0, p3) / 2.5f) + 4);
                        var pts = new Vector2[n2 + 1];
                        for (int q = 0; q <= n2; q++)
                        {
                            float t = q / (float)n2, u = 1f - t;
                            pts[q] = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
                        }
                        var c = new Lane { id = lanes.Count, isConnector = true, junction = n, points = pts, speedLimit = Mathf.Min(la.speedLimit, lb.speedLimit, 8f), segment = -1 };
                        c.next = new[] { b };
                        lanes.Add(c);
                        if (!nextLists.TryGetValue(a, out var l)) nextLists[a] = l = new List<int>();
                        l.Add(c.id);
                    }
            foreach (var lane in lanes)
                if (lane.next == null) lane.next = nextLists.TryGetValue(lane.id, out var l) ? l.ToArray() : new int[0];

            data.lanes = lanes.ToArray();
            data.junctions = junctions;
            data.Prepare();
            return data;
        }
    }
}
