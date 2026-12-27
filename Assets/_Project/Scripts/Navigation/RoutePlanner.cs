using RealDrive.Traffic;
using UnityEngine;

namespace RealDrive.Navigation
{
    /// <summary>Shortest road-following route over the lane graph (Dijkstra on lanes). Lanes are one-way in the driving direction, so one-way streets and the driving side are respected by construction. All buffers are preallocated.</summary>
    public sealed class RoutePlanner
    {
        readonly LaneGraphData _g;
        readonly float[] _dist;
        readonly int[] _prev;
        readonly bool[] _done;
        readonly int[] _chain;
        public const float SampleStep = 3f;

        public RoutePlanner(LaneGraphData graph)
        {
            _g = graph;
            if (graph.lanes.Length > 0 && graph.lanes[0].cum == null) graph.Prepare();
            int n = graph.lanes.Length;
            _dist = new float[n]; _prev = new int[n]; _done = new bool[n]; _chain = new int[n];
        }

        public LaneGraphData Graph => _g;

        /// <summary>Nearest point on a lane polyline: arc length s and distance.</summary>
        static void Project(Lane l, Vector2 p, out float s, out float dist)
        {
            float best = float.MaxValue; s = 0f;
            var pts = l.points; var cum = l.cum;
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                Vector2 a = pts[i], ab = pts[i + 1] - a; float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                Vector2 q = a + ab * t; float d = (p - q).sqrMagnitude;
                if (d < best) { best = d; s = cum[i] + t * Mathf.Sqrt(len2); }
            }
            dist = Mathf.Sqrt(best);
        }

        /// <summary>The lane the vehicle is on: nearest lane (junction connectors included), preferring lanes that run in the vehicle's driving direction.</summary>
        public bool FindStart(Vector2 pos, Vector2 forward, out int lane, out float s, float y = float.NaN)
        {
            lane = -1; s = 0f; float bestScore = float.MaxValue;
            for (int i = 0; i < _g.lanes.Length; i++)
            {
                var l = _g.lanes[i]; if (l.points == null || l.points.Length < 2) continue;
                Project(l, pos, out float ls, out float d);
                d += l.LevelPenalty(ls, y);
                if (d > 45f) continue;
                float score = d;
                if (forward.sqrMagnitude > 0.01f && Vector2.Dot(forward, l.DirectionAt(ls)) < -0.3f) score += 14f;
                if (score < bestScore) { bestScore = score; lane = i; s = ls; }
            }
            return lane >= 0;
        }

        /// <summary>The road lane (never a connector) closest to a target position.</summary>
        public bool FindTarget(Vector2 pos, out int lane, out float s, float y = float.NaN)
        {
            lane = -1; s = 0f; float best = float.MaxValue;
            for (int i = 0; i < _g.lanes.Length; i++)
            {
                var l = _g.lanes[i]; if (l.isConnector || l.points == null || l.points.Length < 2) continue;
                Project(l, pos, out float ls, out float d);
                d += l.LevelPenalty(ls, y);
                if (d < best) { best = d; lane = i; s = ls; }
            }
            return lane >= 0 && best <= 60f;
        }

        void Append(NavRoute r, int laneId, float s0, float s1)
        {
            var l = _g.lanes[laneId];
            if (s1 < s0) s1 = s0;
            r.lanes.Add(laneId);
            float startDist = r.points.Count > 0 ? r.Length : 0f;
            int steps = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / SampleStep));
            if (l.HasHeights) r.HasHeights = true;
            for (int i = 0; i <= steps; i++) { float s = Mathf.Lerp(s0, s1, i / (float)steps); r.AddPoint(l.PointAt(s), l.HeightAt(s)); }
            if (l.isConnector && s0 <= 0.01f && s1 >= l.Length - 0.01f && r.lanes.Count > 1)
            {
                Vector2 dIn = l.DirectionAt(0f), dOut = l.DirectionAt(l.Length);
                float ang = TurnRules.SignedAngle(dIn, dOut);
                var type = TurnRules.Classify(ang);
                if (type != TurnType.Straight)
                    r.turns.Add(new TurnInfo { distance = startDist, position = l.PointAt(l.Length * 0.5f), exitDirection = dOut, type = type, angle = ang, height = l.HeightAt(l.Length * 0.5f) });
            }
        }

        /// <summary>Plans pos (heading forward) -> target into `route` (cleared first). False when no route exists.</summary>
        public bool Plan(Vector2 pos, Vector2 forward, Vector2 target, NavRoute route, float posY = float.NaN, float targetY = float.NaN)
        {
            route.Clear();
            if (!FindStart(pos, forward, out int sL, out float sS, posY) || !FindTarget(target, out int tL, out float tS, targetY)) return false;
            if (sL == tL && tS >= sS - 0.5f) { Append(route, sL, sS, tS); route.Valid = true; return true; }

            int n = _g.lanes.Length;
            for (int i = 0; i < n; i++) { _dist[i] = float.MaxValue; _prev[i] = -2; _done[i] = false; }
            float baseCost = _g.lanes[sL].Length - sS;
            foreach (int nx in _g.lanes[sL].next)
            {
                float c = baseCost + _g.lanes[nx].Length;
                if (c < _dist[nx]) { _dist[nx] = c; _prev[nx] = -1; }
            }
            while (true)
            {
                int u = -1; float best = float.MaxValue;
                for (int i = 0; i < n; i++) if (!_done[i] && _dist[i] < best) { best = _dist[i]; u = i; }
                if (u < 0 || u == tL) break;
                _done[u] = true;
                var nexts = _g.lanes[u].next;
                for (int k = 0; k < nexts.Length; k++)
                {
                    int v = nexts[k]; float c = best + _g.lanes[v].Length;
                    if (c < _dist[v]) { _dist[v] = c; _prev[v] = u; }
                }
            }
            if (_dist[tL] >= float.MaxValue) return false;

            int count = 0; int cur = tL;
            while (cur >= 0 && count < n) { _chain[count++] = cur; cur = _prev[cur]; }
            Append(route, sL, sS, _g.lanes[sL].Length);
            for (int i = count - 1; i >= 0; i--)
            {
                int id = _chain[i];
                Append(route, id, 0f, i == 0 ? tS : _g.lanes[id].Length);
            }
            route.Valid = route.points.Count >= 2;
            return route.Valid;
        }
    }
}
