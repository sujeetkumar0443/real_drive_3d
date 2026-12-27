using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>Test helper for the ad-slot spacing rule (AdMob accidental-click policy): distance between an ad slot and the nearest button / panel, in reference pixels.</summary>
    internal static class AdGap
    {
        /// <summary>Shortest distance between two rectangles (0 when they touch or overlap).</summary>
        public static float Between(Rect a, Rect b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax));
            float dy = Mathf.Max(0f, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        /// <summary>Smallest gap between `ad` (a world rect) and any of the targets, divided by the screen's design scale so the result is in 1920x1080 reference pixels. Inactive targets are skipped.</summary>
        public static float Nearest(Rect ad, IEnumerable<RectTransform> targets, float designScale)
        {
            float best = float.MaxValue;
            foreach (var t in targets)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                best = Mathf.Min(best, Between(ad, WorldRect(t)));
            }
            return best / Mathf.Max(designScale, 0.0001f);
        }
    }
}
