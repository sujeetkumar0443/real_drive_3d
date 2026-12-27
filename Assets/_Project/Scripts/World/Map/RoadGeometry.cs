using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>One road leaving a junction (oriented outward from the node).</summary>
    public sealed class RoadArm
    {
        public int segment;
        public bool atStart;               // true when the node is the segment's a end
        public RoadKind kind;
        public float half;
        public Polyline2D line;            // outward from the node
        public Vector2 dir;                // unit direction leaving the node (start tangent)
        public float angle;                // radians, CCW from +x
        public float trim;                 // distance from the node where the ribbon starts
        public Vector2 left, right;        // cross-section edge points at `trim` (left = CCW side of the outward direction)
        public Vector2 centre;             // centre line point at `trim`
        public Vector2 tangent;            // unit tangent (outward) at `trim`
        public bool Sidewalk => RoadNetworkData.HasSidewalk(kind);
    }

    public sealed class Junction
    {
        public int node;
        public Vector2 pos;
        public bool culDeSac;
        public float bulbRadius;
        public List<RoadArm> arms = new List<RoadArm>();   // sorted CCW
        /// <summary>Sidewalk corner spots (position on the sidewalk, unit direction facing away from the junction) for street-name signs.</summary>
        public List<KeyValuePair<Vector2, Vector2>> cornerSpots = new List<KeyValuePair<Vector2, Vector2>>();
    }

    /// <summary>Everything the road mesh builder learned; also feeds the layout generator (clearance) and tests.</summary>
    public sealed class RoadGeometryResult
    {
        public readonly List<Junction> junctions = new List<Junction>();
        public readonly List<Polyline2D> centerlines = new List<Polyline2D>();
        public readonly List<float> trimStart = new List<float>(), trimEnd = new List<float>();
    }

    /// <summary>
    /// Turns a road network into road, intersection, marking and sidewalk geometry (flat, pure C#; the Editor tool bakes
    /// the buckets into meshes). Each road is a ribbon with the lane markings in its texture; each junction is a
    /// polygon with filleted corners; sidewalks follow ribbons and fillets with a slanted curb face.
    /// </summary>
    public static class RoadGeometryBuilder
    {
        static readonly Color32 White = new Color32(255, 255, 255, 255);

        public static RoadGeometryResult Build(RoadNetworkData net, MapSettings cfg, MapGeometry geo)
        {
            var res = new RoadGeometryResult();
            int segCount = net.segments.Count;
            for (int i = 0; i < segCount; i++) res.centerlines.Add(net.Centerline(i, 3f));
            var armsByNode = new List<RoadArm>[net.nodes.Count];
            for (int i = 0; i < armsByNode.Length; i++) armsByNode[i] = new List<RoadArm>();

            for (int i = 0; i < segCount; i++)
            {
                var s = net.segments[i];
                var line = res.centerlines[i];
                var revPts = new List<Vector2>(line.Points); revPts.Reverse();
                var rev = new Polyline2D(revPts);
                armsByNode[s.a].Add(MakeArm(i, true, s.kind, net.HalfWidth(s.kind), line));
                armsByNode[s.b].Add(MakeArm(i, false, s.kind, net.HalfWidth(s.kind), rev));
            }

            // --- trims (need the other arms of the node) ---
            for (int n = 0; n < net.nodes.Count; n++)
            {
                var j = new Junction { node = n, pos = net.nodes[n].pos, culDeSac = net.nodes[n].culDeSac, arms = armsByNode[n] };
                j.arms.Sort((x, y) => x.angle.CompareTo(y.angle));
                ComputeTrims(j, cfg);
                foreach (var a in j.arms) FinishArm(a);
                res.junctions.Add(j);
            }
            for (int i = 0; i < segCount; i++) { res.trimStart.Add(0); res.trimEnd.Add(0); }
            foreach (var j in res.junctions)
                foreach (var a in j.arms)
                    if (a.atStart) res.trimStart[a.segment] = a.trim; else res.trimEnd[a.segment] = a.trim;

            // --- geometry ---
            for (int i = 0; i < segCount; i++) BuildRibbon(net, cfg, geo, res, i);
            foreach (var j in res.junctions) BuildJunction(net, cfg, geo, j);
            return res;
        }

        static Vector2 Rot90(Vector2 v) => new Vector2(-v.y, v.x);
        static Vector3 V3(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        static RoadArm MakeArm(int seg, bool atStart, RoadKind kind, float half, Polyline2D line)
        {
            Vector2 p0 = line.PointAt(0f), p1 = line.PointAt(Mathf.Min(6f, line.Length * 0.4f));
            Vector2 d = (p1 - p0).normalized;
            return new RoadArm { segment = seg, atStart = atStart, kind = kind, half = half, line = line, dir = d, angle = Mathf.Atan2(d.y, d.x) };
        }

        static void FinishArm(RoadArm a)
        {
            a.centre = a.line.PointAt(a.trim);
            a.tangent = a.line.SmoothTangentAt(a.trim);
            Vector2 n = Rot90(a.tangent);
            a.left = a.centre + n * a.half;
            a.right = a.centre - n * a.half;
        }

        static bool LineIntersect(Vector2 p, Vector2 dp, Vector2 q, Vector2 dq, out float s, out float t)
        {
            float cr = dp.x * dq.y - dp.y * dq.x;
            s = t = 0f;
            if (Mathf.Abs(cr) < 1e-4f) return false;
            Vector2 w = q - p;
            s = (w.x * dq.y - w.y * dq.x) / cr;
            t = (w.x * dp.y - w.y * dp.x) / cr;
            return true;
        }

        static void ComputeTrims(Junction j, MapSettings cfg)
        {
            int n = j.arms.Count;
            if (n == 0) return;
            if (n == 1)
            {
                var a = j.arms[0];
                j.bulbRadius = Mathf.Max(a.half + 3.5f, 12f);
                a.trim = Mathf.Sqrt(j.bulbRadius * j.bulbRadius - a.half * a.half);
                return;
            }
            foreach (var a in j.arms) a.trim = 0.3f;
            for (int i = 0; i < n; i++)
            {
                var ai = j.arms[i]; var aj = j.arms[(i + 1) % n];
                // corner between arm i (its CCW side) and the next arm CCW (its CW side)
                Vector2 p = Rot90(ai.dir) * ai.half, q = -Rot90(aj.dir) * aj.half;
                if (!LineIntersect(p, ai.dir, q, aj.dir, out float s, out float t)) continue;
                if (s < 0f || t < 0f) continue;                                   // reflex side: no fillet, mitre
                float theta = Mathf.Acos(Mathf.Clamp(Vector2.Dot(ai.dir, aj.dir), -1f, 1f));
                float T = Mathf.Min(cfg.filletRadius / Mathf.Max(0.2f, Mathf.Tan(theta * 0.5f)), 22f);
                ai.trim = Mathf.Max(ai.trim, Mathf.Min(s + T, 60f));
                aj.trim = Mathf.Max(aj.trim, Mathf.Min(t + T, 60f));
            }
        }

        static void Cross(Polyline2D line, float s, float half, out Vector2 centre, out Vector2 left, out Vector2 right)
        {
            centre = line.PointAt(s);
            Vector2 n = Rot90(line.SmoothTangentAt(s));
            left = centre + n * half; right = centre - n * half;
        }

        // ---------------- ribbons ----------------

        static void BuildRibbon(RoadNetworkData net, MapSettings cfg, MapGeometry geo, RoadGeometryResult res, int segIndex)
        {
            var seg = net.segments[segIndex];
            var line = res.centerlines[segIndex];
            float half = net.HalfWidth(seg.kind);
            float s0 = res.trimStart[segIndex], s1 = line.Length - res.trimEnd[segIndex];
            if (s1 - s0 < 0.5f) return;
            var layer = RoadNetworkData.IsMultiLane(seg.kind) ? MapLayer.RoadRing : MapLayer.RoadStreet;
            int steps = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / cfg.ribbonStep));
            var lefts = new List<Vector2>(steps + 1); var rights = new List<Vector2>(steps + 1);
            var ss = new List<float>(steps + 1);

            RoadArm armA = null, armB = null;
            foreach (var j in res.junctions)
                foreach (var a in j.arms)
                    if (a.segment == segIndex) { if (a.atStart) armA = a; else armB = a; }

            for (int k = 0; k <= steps; k++)
            {
                float s = Mathf.Lerp(s0, s1, k / (float)steps);
                Vector2 l, r;
                if (k == 0 && armA != null) { l = armA.left; r = armA.right; }
                else if (k == steps && armB != null) { l = armB.right; r = armB.left; }   // end arm is oriented backwards
                else Cross(line, s, half, out _, out l, out r);
                lefts.Add(l); rights.Add(r); ss.Add(s);
            }

            float y = cfg.roadHeight;
            for (int k = 0; k < steps; k++)
            {
                Vector3 a = V3(lefts[k], y), b = V3(rights[k], y), c = V3(rights[k + 1], y), d = V3(lefts[k + 1], y);
                var bucket = geo.At(layer, (a + c) * 0.5f);
                float v0 = ss[k] / 8f, v1 = ss[k + 1] / 8f;
                bucket.AddQuad(a, b, c, d, Vector3.up, new Vector2(0, v0), new Vector2(1, v0), new Vector2(1, v1), new Vector2(0, v1), White);
            }

            if (RoadNetworkData.HasSidewalk(seg.kind))
            {
                AddCurbStrip(cfg, geo, lefts, +1, true, true, net.sidewalkWidth);
                AddCurbStrip(cfg, geo, rights, -1, true, true, net.sidewalkWidth);
            }
        }

        // ---------------- sidewalks ----------------

        /// <summary>Slanted curb face + flat top + outer wall along a path. `outside` = +1 when the outside (away from the road) is on the left of the path direction.</summary>
        static void AddCurbStrip(MapSettings cfg, MapGeometry geo, List<Vector2> path, int outside, bool capStart, bool capEnd, float sw)
        {
            int n = path.Count;
            if (n < 2) return;
            float y0 = cfg.roadHeight, y1 = cfg.roadHeight + cfg.curbHeight;
            var normals = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 t0 = i > 0 ? (path[i] - path[i - 1]).normalized : Vector2.zero;
                Vector2 t1 = i < n - 1 ? (path[i + 1] - path[i]).normalized : Vector2.zero;
                Vector2 n0 = i > 0 ? Rot90(t0) * outside : Vector2.zero;
                Vector2 n1 = i < n - 1 ? Rot90(t1) * outside : Vector2.zero;
                Vector2 avg = (n0 + n1);
                if (avg.sqrMagnitude < 1e-6f) avg = n0.sqrMagnitude > 0 ? n0 : n1;
                avg.Normalize();
                Vector2 ref0 = n0.sqrMagnitude > 0 ? n0 : n1;
                float cos = Mathf.Max(0.35f, Vector2.Dot(avg, ref0));           // mitre scale, capped
                normals[i] = avg / cos;
            }
            var color = White;
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 pa = path[i], pb = path[i + 1];
                Vector2 na = normals[i], nb = normals[i + 1];
                Vector2 slopeA = na * cfg.curbSlope, slopeB = nb * cfg.curbSlope;
                Vector3 a0 = V3(pa, y0), b0 = V3(pb, y0);
                Vector3 a1 = V3(pa + slopeA, y1), b1 = V3(pb + slopeB, y1);
                Vector3 a2 = V3(pa + na * sw, y1), b2 = V3(pb + nb * sw, y1);
                Vector3 a3 = V3(pa + na * sw, 0f), b3 = V3(pb + nb * sw, 0f);
                Vector3 mid = (a1 + b2) * 0.5f;
                var bucket = geo.At(MapLayer.Sidewalk, mid);
                Vector3 outN = V3(na.normalized, 0f);
                Vector3 slopeN = (Vector3.up * cfg.curbSlope + (-outN) * cfg.curbHeight).normalized;
                // slanted curb face: faces the road (-outside) and up
                bucket.AddQuad(a0, b0, b1, a1, slopeN, UvXZ(a0), UvXZ(b0), UvXZ(b1), UvXZ(a1), color);
                // top
                bucket.AddQuad(a1, b1, b2, a2, Vector3.up, UvXZ(a1), UvXZ(b1), UvXZ(b2), UvXZ(a2), color);
                // outer wall down to the grass
                bucket.AddQuad(a2, b2, b3, a3, outN, UvXZ(a2), UvXZ(b2), UvXZ(b3), UvXZ(a3), color);
            }
            if (capStart) AddCap(cfg, geo, path[0], normals[0], (path[0] - path[1]).normalized, y0, y1, sw);
            if (capEnd) AddCap(cfg, geo, path[n - 1], normals[n - 1], (path[n - 1] - path[n - 2]).normalized, y0, y1, sw);
        }

        static void AddCap(MapSettings cfg, MapGeometry geo, Vector2 p, Vector2 n, Vector2 facing, float y0, float y1, float sw)
        {
            Vector3 a = V3(p, y0), b = V3(p + n * cfg.curbSlope, y1), c = V3(p + n * sw, y1), d = V3(p + n * sw, 0f);
            Vector3 f = V3(facing, 0f);
            var bucket = geo.At(MapLayer.Sidewalk, b);
            // cross-section is a quad (a, b, c, d) with the bottom going down to the grass
            Vector3 a0 = V3(p, 0f);
            bucket.AddFlat(a0, a, b, f, UvXZ(a0), UvXZ(a), UvXZ(b), White);
            bucket.AddFlat(a0, b, c, f, UvXZ(a0), UvXZ(b), UvXZ(c), White);
            bucket.AddFlat(a0, c, d, f, UvXZ(a0), UvXZ(c), UvXZ(d), White);
        }

        static Vector2 UvXZ(Vector3 p) => new Vector2(p.x / 3f, p.z / 3f);

        // ---------------- junctions ----------------

        static void BuildJunction(RoadNetworkData net, MapSettings cfg, MapGeometry geo, Junction j)
        {
            int n = j.arms.Count;
            if (n == 0) return;
            float y = cfg.roadHeight;
            var poly = new List<Vector2>();
            // sidewalk paths (each drawn with outside on the right = -1, travelling CCW around the node)
            var sidewalkPaths = new List<List<Vector2>>();

            if (n == 1)
            {
                var a = j.arms[0];
                poly.Add(a.right); poly.Add(a.left);
                float angL = Mathf.Atan2(a.left.y - j.pos.y, a.left.x - j.pos.x);
                float angR = Mathf.Atan2(a.right.y - j.pos.y, a.right.x - j.pos.x);
                if (angR <= angL) angR += Mathf.PI * 2f;
                int seg = 28;
                var arc = new List<Vector2> { a.left };
                for (int k = 1; k < seg; k++)
                {
                    float ang = Mathf.Lerp(angL, angR, k / (float)seg);
                    arc.Add(j.pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * j.bulbRadius);
                }
                arc.Add(a.right);
                for (int k = 1; k < arc.Count - 1; k++) poly.Add(arc[k]);
                if (a.Sidewalk) sidewalkPaths.Add(arc);
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    var ai = j.arms[i]; var aj = j.arms[(i + 1) % n];
                    poly.Add(ai.right); poly.Add(ai.left);
                    List<Vector2> corner = CornerPath(ai, aj, cfg);
                    // corner includes its end points (ai.left .. aj.right); add the interior points
                    for (int k = 1; k < corner.Count - 1; k++) poly.Add(corner[k]);
                    if (ai.Sidewalk && aj.Sidewalk && corner.Count >= 2 && (corner[0] - corner[corner.Count - 1]).sqrMagnitude > 0.01f)
                    {
                        sidewalkPaths.Add(corner);
                        Vector2 mid = corner[corner.Count / 2];
                        Vector2 away = (mid - j.pos).normalized;
                        j.cornerSpots.Add(new KeyValuePair<Vector2, Vector2>(mid + away * (net.sidewalkWidth * 0.55f), away));
                    }
                }
            }

            // asphalt fan
            for (int k = 0; k < poly.Count; k++)
            {
                Vector2 p = poly[k], q = poly[(k + 1) % poly.Count];
                Vector3 a = V3(j.pos, y), b = V3(p, y), c = V3(q, y);
                var bucket = geo.At(MapLayer.Asphalt, (a + b + c) / 3f);
                bucket.AddFlat(a, b, c, Vector3.up, new Vector2(a.x, a.z) / 8f, new Vector2(b.x, b.z) / 8f, new Vector2(c.x, c.z) / 8f, White);
            }
            foreach (var path in sidewalkPaths) AddCurbStrip(cfg, geo, path, -1, true, true, net.sidewalkWidth);

            // crosswalks on junctions with 3+ arms
            if (n >= 3)
                foreach (var a in j.arms)
                    if (a.Sidewalk) AddCrosswalk(cfg, geo, a);
        }

        /// <summary>Boundary from arm i's CCW edge point to the next arm's CW edge point.</summary>
        static List<Vector2> CornerPath(RoadArm ai, RoadArm aj, MapSettings cfg)
        {
            var path = new List<Vector2> { ai.left };
            Vector2 A = ai.left, B = aj.right;
            float crossDirs = ai.dir.x * aj.dir.y - ai.dir.y * aj.dir.x;
            if (LineIntersect(A, ai.tangent, B, aj.tangent, out float s, out float t))
            {
                Vector2 K = A + ai.tangent * s;
                if (crossDirs > 1e-3f && s < 0f && t < 0f)
                {
                    const int steps = 8;                       // fillet: quadratic curve tangent to both edges
                    for (int k = 1; k < steps; k++)
                    {
                        float u = k / (float)steps, w = 1f - u;
                        path.Add(w * w * A + 2f * w * u * K + u * u * B);
                    }
                }
                else if (crossDirs < -1e-3f && (K - A).magnitude < 3f * ai.half + 20f)
                {
                    path.Add(K);                               // reflex side (outside of a bend): mitre corner
                }
            }
            path.Add(B);
            return path;
        }

        static void AddCrosswalk(MapSettings cfg, MapGeometry geo, RoadArm a)
        {
            float s0 = a.trim + 0.8f, s1 = s0 + 3.2f;
            if (s1 + a.trim > a.line.Length) return;
            float h = a.half - 0.3f;
            Vector2 c0 = a.line.PointAt(s0), c1 = a.line.PointAt(s1);
            Vector2 n0 = Rot90(a.line.SmoothTangentAt(s0)), n1 = Rot90(a.line.SmoothTangentAt(s1));
            float y = cfg.roadHeight + cfg.markingLift;
            Vector3 p0 = V3(c0 - n0 * h, y), p1 = V3(c0 + n0 * h, y), p2 = V3(c1 + n1 * h, y), p3 = V3(c1 - n1 * h, y);
            float across = h * 2f;
            var bucket = geo.At(MapLayer.Markings, (p0 + p2) * 0.5f);
            bucket.AddQuad(p0, p1, p2, p3, Vector3.up, new Vector2(0, 0), new Vector2(across, 0), new Vector2(across, 1), new Vector2(0, 1), White);
        }
    }
}
