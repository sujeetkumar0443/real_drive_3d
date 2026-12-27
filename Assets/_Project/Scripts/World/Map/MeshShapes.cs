using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Smooth street-furniture shapes on top of <see cref="MeshBucket"/> (traffic lights, street lamps): tapered tubes along a path, discs, rings and rounded boxes.</summary>
    public static class MeshShapes
    {
        static readonly Vector2 U = Vector2.zero;

        /// <summary>Smooth tube through the points (parallel-transported frame); radius goes linearly from r0 to r1. Ends are closed with flat caps when asked.</summary>
        public static void AddTube(this MeshBucket b, Vector3[] path, float r0, float r1, int sides, Color32 color, bool capStart = false, bool capEnd = true)
        {
            int n = path.Length;
            var ring = new Vector3[n, sides]; var nor = new Vector3[n, sides]; var tan = new Vector3[n];
            for (int i = 0; i < n; i++) tan[i] = (path[Mathf.Min(n - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
            Vector3 u = Vector3.Cross(tan[0], Mathf.Abs(tan[0].z) < 0.9f ? Vector3.forward : Vector3.right).normalized;
            for (int i = 0; i < n; i++)
            {
                u = Vector3.ProjectOnPlane(u, tan[i]).normalized;
                Vector3 v = Vector3.Cross(tan[i], u);
                float r = Mathf.Lerp(r0, r1, n > 1 ? i / (float)(n - 1) : 0f);
                for (int s = 0; s < sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    nor[i, s] = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                    ring[i, s] = path[i] + nor[i, s] * r;
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int t = (s + 1) % sides;
                    b.AddTriangle(ring[i, s], ring[i, t], ring[i + 1, t], nor[i, s], nor[i, t], nor[i + 1, t], U, U, U, color);
                    b.AddTriangle(ring[i, s], ring[i + 1, t], ring[i + 1, s], nor[i, s], nor[i + 1, t], nor[i + 1, s], U, U, U, color);
                }
            for (int s = 0; s < sides; s++)
            {
                int t = (s + 1) % sides;
                if (capStart) b.AddFlat(path[0], ring[0, s], ring[0, t], -tan[0], U, U, U, color);
                if (capEnd) b.AddFlat(path[n - 1], ring[n - 1, s], ring[n - 1, t], tan[n - 1], U, U, U, color);
            }
        }

        public static Vector3[] Bezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, int segments)
        {
            var pts = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments, m = 1f - t;
                pts[i] = p0 * (m * m * m) + p1 * (3f * m * m * t) + p2 * (3f * m * t * t) + p3 * (t * t * t);
            }
            return pts;
        }

        /// <summary>Flat disc facing `facing`.</summary>
        public static void AddDisc(this MeshBucket b, Vector3 centre, Vector3 facing, float radius, int sides, Color32 color) => b.AddRing(centre, facing, 0f, radius, sides, color);

        /// <summary>Flat ring (or disc when inner is 0) facing `facing`.</summary>
        public static void AddRing(this MeshBucket b, Vector3 centre, Vector3 facing, float inner, float outer, int sides, Color32 color)
        {
            Vector3 x = Vector3.Cross(facing, Mathf.Abs(facing.y) < 0.9f ? Vector3.up : Vector3.forward).normalized, y = Vector3.Cross(facing, x);
            for (int s = 0; s < sides; s++)
            {
                float a0 = s / (float)sides * Mathf.PI * 2f, a1 = (s + 1) / (float)sides * Mathf.PI * 2f;
                Vector3 d0 = x * Mathf.Cos(a0) + y * Mathf.Sin(a0), d1 = x * Mathf.Cos(a1) + y * Mathf.Sin(a1);
                if (inner <= 0f) b.AddFlat(centre, centre + d0 * outer, centre + d1 * outer, facing, U, U, U, color);
                else b.AddQuad(centre + d0 * inner, centre + d0 * outer, centre + d1 * outer, centre + d1 * inner, facing, U, U, U, U, color);
            }
        }

        /// <summary>Box with rounded corners in the XY outline, extruded along Z (flat front and back).</summary>
        public static void AddRoundedBox(this MeshBucket b, Vector3 centre, float width, float height, float depth, float radius, int cornerSegments, Color32 color)
        {
            int per = cornerSegments + 1;
            var p = new Vector3[per * 4]; var n = new Vector3[per * 4];
            for (int c = 0; c < 4; c++)
            {
                float cx = (c == 0 || c == 3 ? 1f : -1f) * (width * 0.5f - radius), cy = (c < 2 ? 1f : -1f) * (height * 0.5f - radius);
                for (int k = 0; k < per; k++)
                {
                    float a = (c * 90f + 90f * k / cornerSegments) * Mathf.Deg2Rad;
                    n[c * per + k] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    p[c * per + k] = centre + new Vector3(cx, cy, 0f) + n[c * per + k] * radius;
                }
            }
            var z = new Vector3(0f, 0f, depth * 0.5f);
            for (int i = 0; i < p.Length; i++)
            {
                int j = (i + 1) % p.Length;
                b.AddTriangle(p[i] - z, p[j] - z, p[j] + z, n[i], n[j], n[j], U, U, U, color);
                b.AddTriangle(p[i] - z, p[j] + z, p[i] + z, n[i], n[j], n[i], U, U, U, color);
                b.AddFlat(centre + z, p[i] + z, p[j] + z, Vector3.forward, U, U, U, color);
                b.AddFlat(centre - z, p[i] - z, p[j] - z, Vector3.back, U, U, U, color);
            }
        }
    }
}
