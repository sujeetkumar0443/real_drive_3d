using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    public enum RoadKind { Street = 0, Ring = 1, Highway = 2, Lane = 3 }

    /// <summary>A junction or road end. Positions are on the ground plane: x = world X, y = world Z.</summary>
    [Serializable]
    public struct RoadNode
    {
        public Vector2 pos;
        [Tooltip("Dead end with a turnaround bulb. The only allowed dead end in the map.")] public bool culDeSac;
    }

    /// <summary>A road between two nodes. Straight, or a quadratic curve through the absolute control point.</summary>
    [Serializable]
    public struct RoadSegment
    {
        public int a, b;
        public RoadKind kind;
        public bool curved;
        public Vector2 control;
        [Tooltip("PROMPT_55: traced centre line from a to b (x, height, z). Empty = straight or curved as above.")] public Vector3[] line;
        [Tooltip("PROMPT_55: full width of this road (m). 0 = the width of its kind.")] public float width;
        [Tooltip("PROMPT_55: the road is a flyover: it passes over other roads.")] public bool elevated;

        public bool HasLine => line != null && line.Length >= 2;
    }

    /// <summary>
    /// Data-driven road network (nodes + segments). Pure data plus read-only queries; the mesh generator, layout
    /// generator, spawn placement and tests all read the same asset.
    /// </summary>
    [CreateAssetMenu(fileName = "RoadNetwork", menuName = "Real Drive/Road Network")]
    public sealed class RoadNetworkData : ScriptableObject
    {
        public int seed = 7;
        [Tooltip("Half size of the playable square in metres (1000 m map = 500).")] public float mapHalfSize = 500f;
        public List<RoadNode> nodes = new List<RoadNode>();
        public List<RoadSegment> segments = new List<RoadSegment>();

        [Header("Widths (metres, full road width)")]
        public float streetWidth = 10f;
        public float ringWidth = 14f;
        public float highwayWidth = 14f;
        public float laneWidth = 8f;
        public float sidewalkWidth = 3f;

        public float Width(RoadKind k)
        {
            switch (k)
            {
                case RoadKind.Ring: return ringWidth;
                case RoadKind.Highway: return highwayWidth;
                case RoadKind.Lane: return laneWidth;
                default: return streetWidth;
            }
        }

        /// <summary>Full width of one road: its own width, or the width of its kind.</summary>
        public float WidthOf(int segment) => segments[segment].width > 0f ? segments[segment].width : Width(segments[segment].kind);

        /// <summary>From this width on, a traced road has two painted lanes per direction and cars use the right-hand one.</summary>
        public const float TwoLaneWidth = 9.5f, MaxPaintedWidth = 14f, VeryWide = 24f;

        /// <summary>Lane centre to centre line of one road. Traced roads: 0.36 x width with two painted lanes per direction, 0.25 x width with one.</summary>
        public float LaneOffsetOf(int segment)
        {
            float w = segments[segment].width;
            if (w <= 0f) return LaneOffset(segments[segment].kind);
            return w >= VeryWide ? w * 0.36f : w >= TwoLaneWidth ? Mathf.Min(w, MaxPaintedWidth) * 0.36f : w * 0.25f;
        }

        /// <summary>The network was traced from a finished city (polylines with heights).</summary>
        public bool IsTraced { get { foreach (var s in segments) if (s.HasLine) return true; return false; } }

        public float HalfWidth(RoadKind k) => Width(k) * 0.5f;
        /// <summary>Distance of the driving lane's centre from the road's centre line. Streets and lanes keep a parking strip at the kerb (PROMPT_39), so their lanes sit further in.</summary>
        public float LaneOffset(RoadKind k) => HasSidewalk(k) ? Width(k) * 0.14f : Width(k) * 0.25f;
        public static bool HasSidewalk(RoadKind k) => k == RoadKind.Street || k == RoadKind.Lane;
        /// <summary>Ring and highway share the multi-lane road texture.</summary>
        public static bool IsMultiLane(RoadKind k) => k == RoadKind.Ring || k == RoadKind.Highway;

        /// <summary>Centre line of a segment as a dense polyline (about stepMeters apart; straight segments get just their end points).</summary>
        public Polyline2D Centerline(int segmentIndex, float stepMeters = 3f)
        {
            var s = segments[segmentIndex];
            Vector2 p0 = nodes[s.a].pos, p1 = nodes[s.b].pos;
            var pts = new List<Vector2>();
            if (s.HasLine) { foreach (var q in s.line) pts.Add(new Vector2(q.x, q.z)); return new Polyline2D(pts); }
            if (!s.curved)
            {
                pts.Add(p0); pts.Add(p1);
            }
            else
            {
                float approx = (p0 - s.control).magnitude + (s.control - p1).magnitude;
                int n = Mathf.Max(8, Mathf.CeilToInt(approx / Mathf.Max(0.5f, stepMeters)));
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n, u = 1f - t;
                    pts.Add(u * u * p0 + 2f * u * t * s.control + t * t * p1);
                }
            }
            return new Polyline2D(pts);
        }

        public int Degree(int node)
        {
            int d = 0;
            foreach (var s in segments) { if (s.a == node) d++; if (s.b == node) d++; }
            return d;
        }

        /// <summary>Node ids that are not connected to node 0 through the segments (empty = every road is reachable).</summary>
        public List<int> UnreachableNodes()
        {
            var result = new List<int>();
            if (nodes.Count == 0) return result;
            var adj = new List<int>[nodes.Count];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>();
            foreach (var s in segments)
            {
                if (s.a < 0 || s.b < 0 || s.a >= nodes.Count || s.b >= nodes.Count) continue;
                adj[s.a].Add(s.b); adj[s.b].Add(s.a);
            }
            var seen = new bool[nodes.Count];
            var q = new Queue<int>();
            q.Enqueue(0); seen[0] = true;
            while (q.Count > 0)
            {
                int n = q.Dequeue();
                foreach (int m in adj[n]) if (!seen[m]) { seen[m] = true; q.Enqueue(m); }
            }
            for (int i = 0; i < seen.Length; i++) if (!seen[i]) result.Add(i);
            return result;
        }

        /// <summary>Degree-1 nodes that are not flagged as the deliberate cul-de-sac (and degree-0 nodes).</summary>
        public List<int> UnintendedDeadEnds()
        {
            var r = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                int d = Degree(i);
                if (d == 0 || (d == 1 && !nodes[i].culDeSac)) r.Add(i);
            }
            return r;
        }

        /// <summary>Human-readable validation problems (empty = valid).</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (nodes.Count < 2) problems.Add("fewer than 2 nodes");
            foreach (var s in segments)
                if (s.a < 0 || s.b < 0 || s.a >= nodes.Count || s.b >= nodes.Count || s.a == s.b) problems.Add($"segment {s.a}-{s.b} has an invalid node index");
            if (problems.Count > 0) return problems;
            foreach (int n in UnreachableNodes()) problems.Add($"node {n} is not connected to the network");
            foreach (int n in UnintendedDeadEnds()) problems.Add($"node {n} is an unintended dead end");
            int cul = 0;
            for (int i = 0; i < nodes.Count; i++) if (nodes[i].culDeSac) { cul++; if (Degree(i) != 1) problems.Add($"cul-de-sac node {i} must have exactly one road"); }
            if (cul != 1 && !IsTraced) problems.Add($"expected exactly 1 cul-de-sac, found {cul}");
            if (!IsTraced) foreach (var n in nodes)
                if (Mathf.Abs(n.pos.x) > mapHalfSize || Mathf.Abs(n.pos.y) > mapHalfSize) problems.Add($"node at {n.pos} is outside the map");
            return problems;
        }

        /// <summary>Stable hash of the whole network (used by determinism tests).</summary>
        public int ContentHash()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + seed;
                foreach (var n in nodes) { h = h * 31 + Mathf.RoundToInt(n.pos.x * 100f); h = h * 31 + Mathf.RoundToInt(n.pos.y * 100f); h = h * 31 + (n.culDeSac ? 1 : 0); }
                foreach (var s in segments)
                {
                    h = h * 31 + s.a; h = h * 31 + s.b; h = h * 31 + (int)s.kind; h = h * 31 + (s.curved ? 1 : 0);
                    if (s.HasLine) foreach (var q in s.line) { h = h * 31 + Mathf.RoundToInt(q.x * 100f); h = h * 31 + Mathf.RoundToInt(q.y * 100f); h = h * 31 + Mathf.RoundToInt(q.z * 100f); }
                    if (s.curved) { h = h * 31 + Mathf.RoundToInt(s.control.x * 100f); h = h * 31 + Mathf.RoundToInt(s.control.y * 100f); }
                }
                return h;
            }
        }
    }

    /// <summary>A 2D polyline (x, z ground coordinates) with arc-length queries.</summary>
    public sealed class Polyline2D
    {
        public readonly List<Vector2> Points;
        readonly float[] _cum;
        public float Length { get; }

        public Polyline2D(List<Vector2> points)
        {
            Points = points;
            _cum = new float[points.Count];
            float acc = 0f;
            for (int i = 1; i < points.Count; i++) { acc += (points[i] - points[i - 1]).magnitude; _cum[i] = acc; }
            Length = acc;
        }

        int IndexAt(float s)
        {
            int lo = 0, hi = _cum.Length - 2;
            if (hi < 0) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (_cum[mid] <= s) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        public Vector2 PointAt(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = IndexAt(s);
            float seg = _cum[i + 1] - _cum[i];
            float t = seg > 1e-6f ? (s - _cum[i]) / seg : 0f;
            return Vector2.Lerp(Points[i], Points[i + 1], t);
        }

        /// <summary>Unit direction of travel at arc length s.</summary>
        public Vector2 TangentAt(float s)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = IndexAt(s);
            Vector2 d = Points[i + 1] - Points[i];
            return d.sqrMagnitude > 1e-10f ? d.normalized : Vector2.right;
        }

        /// <summary>Smoothed tangent: direction between the points a little before and after s.</summary>
        public Vector2 SmoothTangentAt(float s, float window = 3f)
        {
            Vector2 a = PointAt(Mathf.Max(0f, s - window)), b = PointAt(Mathf.Min(Length, s + window));
            Vector2 d = b - a;
            return d.sqrMagnitude > 1e-10f ? d.normalized : TangentAt(s);
        }

        public float DistanceTo(Vector2 p) => DistanceTo(p, out _);

        public float DistanceTo(Vector2 p, out Vector2 segmentDirection)
        {
            float best = float.MaxValue; segmentDirection = Vector2.right;
            for (int i = 0; i < Points.Count - 1; i++)
            {
                Vector2 a = Points[i], b = Points[i + 1], ab = b - a;
                float l2 = ab.sqrMagnitude;
                float t = l2 > 1e-10f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                float d = (p - (a + ab * t)).sqrMagnitude;
                if (d < best) { best = d; segmentDirection = l2 > 1e-10f ? ab / Mathf.Sqrt(l2) : Vector2.right; }
            }
            return Mathf.Sqrt(best);
        }
    }
}
