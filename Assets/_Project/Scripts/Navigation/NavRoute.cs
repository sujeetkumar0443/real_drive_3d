using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Navigation
{
    public enum TurnType { Straight, SlightLeft, SlightRight, Left, Right, UTurn, RoundaboutExit }

    /// <summary>One turn instruction on a route (a junction the route crosses with a direction change).</summary>
    public struct TurnInfo
    {
        /// <summary>Route distance (m) where the junction crossing starts.</summary>
        public float distance;
        /// <summary>Road height at the junction (0 on a flat map).</summary>
        public float height;
        /// <summary>Middle of the junction crossing (x, z).</summary>
        public Vector2 position;
        /// <summary>Direction the car leaves the junction in (x, z, normalised).</summary>
        public Vector2 exitDirection;
        public TurnType type;
        /// <summary>Signed turn angle in degrees, positive = left.</summary>
        public float angle;
    }

    /// <summary>A computed route: a dense polyline (about every 3 m) over the lane graph plus its turn list. Buffers are reused between computations (no allocation after warm-up).</summary>
    public sealed class NavRoute
    {
        public readonly List<Vector2> points = new List<Vector2>(1024);
        public readonly List<float> cum = new List<float>(1024);
        /// <summary>Road height at every point (0 on a flat map).</summary>
        public readonly List<float> heights = new List<float>(1024);
        public bool HasHeights;
        public readonly List<TurnInfo> turns = new List<TurnInfo>(64);
        public readonly List<int> lanes = new List<int>(128);
        public bool Valid;
        public float Length;
        public Vector2 end;

        public void Clear() { points.Clear(); cum.Clear(); heights.Clear(); HasHeights = false; turns.Clear(); lanes.Clear(); Valid = false; Length = 0f; }

        public void AddPoint(Vector2 p, float height = 0f)
        {
            int n = points.Count;
            if (n > 0)
            {
                float d = Vector2.Distance(points[n - 1], p);
                if (d < 0.05f) return;
                cum.Add(cum[n - 1] + d);
            }
            else cum.Add(0f);
            points.Add(p); heights.Add(height);
            Length = cum[cum.Count - 1]; end = p;
        }

        /// <summary>Road height at route distance d; `hint` as in <see cref="Sample"/> (call it after Sample with the same d).</summary>
        public float HeightAt(float d, int hint)
        {
            int n = points.Count; if (!HasHeights || n < 2) return 0f;
            int i = Mathf.Clamp(hint, 0, n - 2); float seg = cum[i + 1] - cum[i];
            return Mathf.Lerp(heights[i], heights[i + 1], seg > 1e-4f ? Mathf.Clamp01((d - cum[i]) / seg) : 0f);
        }

        /// <summary>Position and direction at route distance d (clamped). `hint` is a point index to start the search from (kept between calls, so repeated calls are cheap).</summary>
        public bool Sample(float d, ref int hint, out Vector2 p, out Vector2 dir)
        {
            p = default; dir = Vector2.up;
            int n = points.Count; if (n < 2) return false;
            d = Mathf.Clamp(d, 0f, Length);
            int i = Mathf.Clamp(hint, 0, n - 2);
            while (i > 0 && cum[i] > d) i--;
            while (i < n - 2 && cum[i + 1] < d) i++;
            hint = i;
            float seg = cum[i + 1] - cum[i];
            float t = seg > 1e-4f ? (d - cum[i]) / seg : 0f;
            p = Vector2.Lerp(points[i], points[i + 1], t);
            Vector2 v = points[i + 1] - points[i];
            dir = v.sqrMagnitude > 1e-8f ? v.normalized : Vector2.up;
            return true;
        }
    }

    public static class TurnRules
    {
        /// <summary>Classifies a signed turn angle (degrees, positive = left): under 30 straight, 30-60 slight, 60-150 left/right, over 150 U-turn.</summary>
        public static TurnType Classify(float signedAngle)
        {
            float a = Mathf.Abs(signedAngle);
            if (a < 30f) return TurnType.Straight;
            if (a < 60f) return signedAngle > 0f ? TurnType.SlightLeft : TurnType.SlightRight;
            if (a < 150f) return signedAngle > 0f ? TurnType.Left : TurnType.Right;
            return TurnType.UTurn;
        }

        /// <summary>Signed angle from direction a to b on the ground plane (x, z): positive = a left turn.</summary>
        public static float SignedAngle(Vector2 a, Vector2 b) => Mathf.Atan2(a.x * b.y - a.y * b.x, Vector2.Dot(a, b)) * Mathf.Rad2Deg;
    }
}
