using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>Road-graph queries for level design and tests: is a world position on a road lane, and can lane B be reached from lane A?</summary>
    public static class LevelRoadCheck
    {
        /// <summary>Nearest ROAD lane (junction connectors only when asked) to a world position; false if none within maxDist (ground plane).</summary>
        public static bool Locate(LaneGraphData g, Vector3 p, float maxDist, out int laneId, out float distance, bool includeConnectors = false)
        {
            laneId = -1; distance = float.MaxValue;
            var q = new Vector2(p.x, p.z);
            foreach (var l in g.lanes)
            {
                if ((l.isConnector && !includeConnectors) || l.points == null || l.points.Length < 2) continue;
                for (int i = 0; i + 1 < l.points.Length; i++)
                {
                    float d = DistToSegment(q, l.points[i], l.points[i + 1]);
                    if (d < distance && l.HasHeights) d += LevelPenalty(l, i, p.y);
                    if (d < distance) { distance = d; laneId = l.id; }
                }
            }
            return laneId >= 0 && distance <= maxDist;
        }

        static float LevelPenalty(Lane l, int i, float y)
        {
            float lo = Mathf.Min(l.heights[i], l.heights[i + 1]), hi = Mathf.Max(l.heights[i], l.heights[i + 1]);
            float off = y < lo ? lo - y : y > hi ? y - hi : 0f;
            return Mathf.Max(0f, off - Lane.LevelTolerance) * 20f;
        }

        public static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a; float len2 = ab.sqrMagnitude;
            float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>True when lane `to` can be reached from lane `from` by following next links (a lane reaches itself).</summary>
        public static bool Connected(LaneGraphData g, int from, int to) => g.Reachable(from).Contains(to);
    }
}
