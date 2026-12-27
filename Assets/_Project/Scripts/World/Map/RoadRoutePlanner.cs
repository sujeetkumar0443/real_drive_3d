using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// Plans one continuous drive that traverses every road at least once (greedy nearest-unvisited-road with shortest-path hops) and
    /// returns it as a ground-plane polyline. Used by the QA auto-driver and by tests (proves the network is drivable end to end).
    /// At the cul-de-sac the route loops once around the turnaround bulb.
    /// </summary>
    public static class RoadRoutePlanner
    {
        public sealed class Route
        {
            public List<Vector2> points = new List<Vector2>();
            public List<int> segmentOrder = new List<int>();   // segments in traversal order (including repeats)
            public HashSet<int> covered = new HashSet<int>();
            public float length;
        }

        public static Route Plan(RoadNetworkData net, int startNode, float sampleStep = 8f)
        {
            var route = new Route();
            int segCount = net.segments.Count;
            var adj = new List<(int seg, int other)>[net.nodes.Count];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<(int, int)>();
            var lengths = new float[segCount];
            var lines = new Polyline2D[segCount];
            for (int i = 0; i < segCount; i++)
            {
                lines[i] = net.Centerline(i, 3f); lengths[i] = lines[i].Length;
                adj[net.segments[i].a].Add((i, net.segments[i].b)); adj[net.segments[i].b].Add((i, net.segments[i].a));
            }

            int current = startNode;
            var visited = new bool[segCount];
            int remaining = segCount;
            int guard = segCount * 8;
            while (remaining > 0 && guard-- > 0)
            {
                // Dijkstra from the current node
                var dist = new float[net.nodes.Count]; var prevSeg = new int[net.nodes.Count]; var prevNode = new int[net.nodes.Count];
                for (int i = 0; i < dist.Length; i++) { dist[i] = float.MaxValue; prevSeg[i] = -1; prevNode[i] = -1; }
                dist[current] = 0f;
                var done = new bool[net.nodes.Count];
                for (int it = 0; it < dist.Length; it++)
                {
                    int u = -1; float best = float.MaxValue;
                    for (int i = 0; i < dist.Length; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
                    if (u < 0) break;
                    done[u] = true;
                    foreach (var (seg, other) in adj[u])
                        if (dist[u] + lengths[seg] < dist[other]) { dist[other] = dist[u] + lengths[seg]; prevSeg[other] = seg; prevNode[other] = u; }
                }
                // nearest unvisited segment end point
                int target = -1; int targetSeg = -1; float bestD = float.MaxValue;
                for (int s = 0; s < segCount; s++)
                {
                    if (visited[s]) continue;
                    foreach (int n in new[] { net.segments[s].a, net.segments[s].b })
                        if (dist[n] < bestD) { bestD = dist[n]; target = n; targetSeg = s; }
                }
                if (target < 0) break;
                // hop to `target` then traverse targetSeg
                var hops = new List<(int seg, int from, int to)>();
                int cur = target;
                while (cur != current) { hops.Add((prevSeg[cur], prevNode[cur], cur)); cur = prevNode[cur]; }
                hops.Reverse();
                foreach (var h in hops) { Traverse(net, lines, route, h.seg, h.from, sampleStep); if (!visited[h.seg]) { visited[h.seg] = true; remaining--; } }
                if (!visited[targetSeg])
                {
                    int next = net.segments[targetSeg].a == target ? net.segments[targetSeg].b : net.segments[targetSeg].a;
                    Traverse(net, lines, route, targetSeg, target, sampleStep);
                    visited[targetSeg] = true; remaining--;
                    current = next;
                    if (net.nodes[next].culDeSac) LoopBulb(net, route, targetSeg, next, sampleStep);
                }
                else current = target;
            }
            for (int s = 0; s < segCount; s++) if (visited[s]) route.covered.Add(s);
            for (int i = 1; i < route.points.Count; i++) route.length += Vector2.Distance(route.points[i - 1], route.points[i]);
            return route;
        }

        static void Traverse(RoadNetworkData net, Polyline2D[] lines, Route route, int seg, int fromNode, float step)
        {
            bool forward = net.segments[seg].a == fromNode;
            var line = lines[seg];
            route.segmentOrder.Add(seg);
            float lane = net.LaneOffset(net.segments[seg].kind);     // keep to the right-hand lane
            int n = Mathf.Max(2, Mathf.CeilToInt(line.Length / step));
            for (int i = 0; i <= n; i++)
            {
                float s = forward ? line.Length * i / n : line.Length * (n - i) / n;
                Vector2 p = line.PointAt(s), t = line.SmoothTangentAt(s);
                if (!forward) t = -t;
                Vector2 right = new Vector2(t.y, -t.x);
                Vector2 q = p + right * lane;
                if (net.nodes[fromNode].culDeSac && (p - net.nodes[fromNode].pos).magnitude < 14f) continue;   // the bulb loop already turned the car around
                if (route.points.Count == 0 || (route.points[route.points.Count - 1] - q).sqrMagnitude > 1f) route.points.Add(q);
            }
        }

        static void LoopBulb(RoadNetworkData net, Route route, int seg, int endNode, float step)
        {
            Vector2 c = net.nodes[endNode].pos;
            var line = net.Centerline(seg, 3f);
            bool endIsB = net.segments[seg].b == endNode;
            Vector2 dir = endIsB ? line.TangentAt(line.Length) : -line.TangentAt(0f);
            Vector2 a = c - dir * 7.5f;
            float phi = Mathf.Atan2(a.y - c.y, a.x - c.x);
            route.points.Add(a);
            for (int k = 1; k <= 20; k++)
            {
                float ang = phi + k / 20f * Mathf.PI * 2f;
                route.points.Add(c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 7.5f);
            }
        }
    }
}
