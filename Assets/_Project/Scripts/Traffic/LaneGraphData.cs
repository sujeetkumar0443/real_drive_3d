using System;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>One directed lane (a piece of road in one direction) or a junction connector. Plain data, baked into a LaneGraphData asset.</summary>
    [Serializable]
    public sealed class Lane
    {
        public int id;
        public bool isConnector;
        public int segment = -1;              // road segment (road lanes)
        public int junction = -1;             // road lane: junction at its END; connector: the junction it crosses
        public Vector2[] points;              // ground-plane polyline (x, z) in driving direction
        [Tooltip("PROMPT_55: road height (y) at every point; empty = flat map.")] public float[] heights;
        public int[] next;                    // lane ids that can follow this one
        public float speedLimit = 11f;        // m/s
        public int phase;                     // signal phase group of a road lane that ends at a signalised junction (0 / 1)

        // runtime (not serialised)
        [NonSerialized] public float[] cum;
        [NonSerialized] public float[] maxSpeed;
        [NonSerialized] public int from = -1;          // connector: the road lane it starts from
        [NonSerialized] public int[] crosses;          // connector: connectors of the same junction whose paths come closer than a car width (crossing or merging)
        public float Length => cum != null && cum.Length > 0 ? cum[cum.Length - 1] : 0f;

        public void Prepare()
        {
            int n = points.Length;
            cum = new float[n]; maxSpeed = new float[n];
            for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + Vector2.Distance(points[i - 1], points[i]);
            for (int i = 0; i < n; i++)
            {
                // curvature from three points ~ 6 m apart -> lateral-acceleration limited speed
                int a = Mathf.Max(0, i - 1), c = Mathf.Min(n - 1, i + 1);
                float curv = Curvature(points[a], points[i], points[c]);
                maxSpeed[i] = curv < 1e-4f ? speedLimit : Mathf.Clamp(Mathf.Sqrt(3.0f / curv), 3.5f, speedLimit);
            }
        }

        static float Curvature(Vector2 a, Vector2 b, Vector2 c)
        {
            float ab = Vector2.Distance(a, b), bc = Vector2.Distance(b, c), ca = Vector2.Distance(c, a);
            if (ab < 1e-3f || bc < 1e-3f || ca < 1e-3f) return 0f;
            float area2 = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            return 2f * area2 / (ab * bc * ca);
        }

        int Index(float s)
        {
            int lo = 0, hi = cum.Length - 2;
            if (hi < 0) return 0;
            while (lo < hi) { int mid = (lo + hi + 1) >> 1; if (cum[mid] <= s) lo = mid; else hi = mid - 1; }
            return lo;
        }

        public Vector2 PointAt(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = Index(s); float seg = cum[i + 1] - cum[i];
            return Vector2.Lerp(points[i], points[i + 1], seg > 1e-5f ? (s - cum[i]) / seg : 0f);
        }

        public Vector2 DirectionAt(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = Index(s);
            Vector2 a = points[Mathf.Max(0, i - 1)], b = points[Mathf.Min(points.Length - 1, i + 2)];
            Vector2 d = b - a;
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.up;
        }

        public bool HasHeights => heights != null && heights.Length == points.Length && points.Length > 0;

        /// <summary>Place, direction, height and slope of one point with a single search (PROMPT_58: a car needs all four every step).</summary>
        public void Sample(float s, out Vector2 p, out Vector2 dir, out float y, out float slope)
        {
            s = Mathf.Clamp(s, 0f, Length); int i = Index(s), n = points.Length; float seg = cum[i + 1] - cum[i], t = seg > 1e-5f ? (s - cum[i]) / seg : 0f;
            Vector2 a = points[i], b = points[i + 1]; p = new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
            Vector2 d = points[i + 2 < n ? i + 2 : n - 1] - points[i > 0 ? i - 1 : 0]; float m = d.x * d.x + d.y * d.y; dir = m > 1e-8f ? d / Mathf.Sqrt(m) : Vector2.up;
            if (!HasHeights) { y = 0f; slope = 0f; return; }
            y = heights[i] + (heights[i + 1] - heights[i]) * t;
            float near = Mathf.Abs(heights[i + 1] - heights[i]); if (i > 0) near += Mathf.Abs(heights[i] - heights[i - 1]); if (i + 2 < n) near += Mathf.Abs(heights[i + 2] - heights[i + 1]);
            slope = near < 0.005f ? 0f : SlopeAt(s);
        }

        /// <summary>Road height at arc length s (0 on a flat map).</summary>
        public float HeightAt(float s)
        {
            if (!HasHeights) return 0f;
            s = Mathf.Clamp(s, 0f, Length);
            int i = Index(s); float seg = cum[i + 1] - cum[i];
            return Mathf.Lerp(heights[i], heights[i + 1], seg > 1e-5f ? (s - cum[i]) / seg : 0f);
        }

        /// <summary>Slope (rise per metre) at arc length s, positive = uphill.</summary>
        public float SlopeAt(float s)
        {
            if (!HasHeights) return 0f;
            float a = Mathf.Max(0f, s - 2f), b = Mathf.Min(Length, s + 2f);
            return b - a > 0.1f ? (HeightAt(b) - HeightAt(a)) / (b - a) : 0f;
        }

        /// <summary>Extra distance that keeps a search on its own level: a road on another storey (flyover) counts as very far away. 0 on a flat map or when y is unknown (NaN).</summary>
        public float LevelPenalty(float s, float y) => !HasHeights || float.IsNaN(y) ? 0f : Mathf.Max(0f, Mathf.Abs(y - HeightAt(s)) - LevelTolerance) * 20f;
        public const float LevelTolerance = 2.5f;

        /// <summary>Lowest curvature-limited speed on the lane between s and s + ahead.</summary>
        public float MaxSpeedAhead(float s, float ahead)
        {
            int i0 = Index(Mathf.Clamp(s, 0f, Length)), i1 = Index(Mathf.Clamp(s + ahead, 0f, Length)) + 1;
            float m = speedLimit;
            for (int i = i0; i <= Mathf.Min(i1, maxSpeed.Length - 1); i++) m = Mathf.Min(m, maxSpeed[i]);
            return m;
        }
    }

    [Serializable]
    public struct JunctionInfo
    {
        public Vector2 position;
        public int degree;
        public bool signalised;
    }

    /// <summary>The lane graph of a map: lanes, connectors through junctions and junction info. Built by LaneGraphBuilder (Editor tool), stored as an asset.</summary>
    [CreateAssetMenu(fileName = "LaneGraph", menuName = "Real Drive/Lane Graph")]
    public sealed class LaneGraphData : ScriptableObject
    {
        public Lane[] lanes = Array.Empty<Lane>();
        public JunctionInfo[] junctions = Array.Empty<JunctionInfo>();
        public bool rightHandTraffic = true;
        public bool HasHeights => lanes.Length > 0 && lanes[0].HasHeights;

        /// <summary>Paths closer than this (m) cannot be driven at the same time.</summary>
        public const float ConflictDistance = 2.3f;

        public void Prepare()
        {
            foreach (var l in lanes) l.Prepare();
            var byJunction = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<Lane>>();
            foreach (var l in lanes)
            {
                if (l.isConnector)
                {
                    if (!byJunction.TryGetValue(l.junction, out var list)) byJunction[l.junction] = list = new System.Collections.Generic.List<Lane>();
                    list.Add(l);
                }
                else foreach (int n in l.next) lanes[n].from = l.id;
            }
            var found = new System.Collections.Generic.List<int>();
            foreach (var list in byJunction.Values)
                foreach (var a in list)
                {
                    found.Clear();
                    foreach (var b in list) if (a != b && a.from != b.from && PathsMeet(a, b)) found.Add(b.id);
                    a.crosses = found.ToArray();
                }
        }

        static bool PathsMeet(Lane a, Lane b)
        {
            for (float s = 0f; ; s += 1f)
            {
                Vector2 p = a.PointAt(Mathf.Min(s, a.Length));
                for (float t = 0f; ; t += 1f)
                {
                    if ((p - b.PointAt(Mathf.Min(t, b.Length))).sqrMagnitude < ConflictDistance * ConflictDistance) return true;
                    if (t >= b.Length) break;
                }
                if (s >= a.Length) return false;
            }
        }

        public bool Conflicts(int a, int b)
        {
            if (a == b) return false;
            var c = lanes[a].crosses;
            if (c == null) return false;
            for (int i = 0; i < c.Length; i++) if (c[i] == b) return true;
            return false;
        }

        public int RoadLaneCount() { int n = 0; foreach (var l in lanes) if (!l.isConnector) n++; return n; }

        /// <summary>Lanes reachable from `start` by following next links (includes start).</summary>
        public System.Collections.Generic.HashSet<int> Reachable(int start)
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            var stack = new System.Collections.Generic.Stack<int>(); stack.Push(start);
            while (stack.Count > 0)
            {
                int id = stack.Pop();
                if (!seen.Add(id)) continue;
                foreach (int n in lanes[id].next) stack.Push(n);
            }
            return seen;
        }

        public int ContentHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var l in lanes)
                {
                    h = h * 31 + l.id; h = h * 31 + (l.isConnector ? 1 : 0); h = h * 31 + l.points.Length; h = h * 31 + l.next.Length;
                    h = h * 31 + Mathf.RoundToInt(l.points[0].x * 10f) + Mathf.RoundToInt(l.points[l.points.Length - 1].y * 10f);
                }
                return h;
            }
        }
    }
}
