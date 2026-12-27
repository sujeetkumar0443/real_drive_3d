using System.Collections.Generic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>
    /// PROMPT_38: builds the sidewalk chains and points of interest from the road network, the road geometry (trims and arms of the junctions) and the layout. Pure and deterministic (no random numbers).
    /// Strips run along both sides of every street / lane segment at the kerb offset + half a sidewalk; the strips of neighbouring arms of a junction are joined by a corner curve; every point is checked
    /// (<see cref="Validator.PointOk"/>) and a chain is cut where a point is not on a sidewalk (road, ring, highway, building, water, bridge).
    /// </summary>
    public static class CrowdPathBuilder
    {
        public const float Spacing = 2f, MinPiece = 6f, StripStep = 3f, KerbMargin = 1.0f, WallMargin = 1.0f, BridgeMargin = 4f, WaterMargin = 3f, MaxPoiReach = 9f;

        /// <summary>Everything a point has to satisfy to be a walking point. Built once from the network, the buildings and the bridges.</summary>
        public sealed class Validator
        {
            readonly RoadNetworkData _net; readonly RoadGeometryResult _geo; readonly List<BridgeSpan> _bridges;
            readonly Vector2[] _bbMin, _bbMax; readonly float[] _half;
            readonly BuildingPlacement[] _buildings; readonly Dictionary<long, List<int>> _bgrid = new Dictionary<long, List<int>>();
            const float Cell = 32f;

            public Validator(RoadNetworkData net, RoadGeometryResult geo, MapLayout layout)
            {
                _net = net; _geo = geo; _bridges = MapBridges.Find(net);
                int n = net.segments.Count;
                _bbMin = new Vector2[n]; _bbMax = new Vector2[n]; _half = new float[n];
                for (int i = 0; i < n; i++)
                {
                    _half[i] = net.HalfWidth(net.segments[i].kind);
                    Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = new Vector2(float.MinValue, float.MinValue);
                    foreach (var p in geo.centerlines[i].Points) { mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
                    float pad = _half[i] + KerbMargin + 1f;
                    _bbMin[i] = mn - new Vector2(pad, pad); _bbMax[i] = mx + new Vector2(pad, pad);
                }
                _buildings = layout.buildings.ToArray();
                for (int i = 0; i < _buildings.Length; i++)
                {
                    var b = _buildings[i]; float r = b.size.magnitude * 0.5f + WallMargin + 1f;
                    int x0 = Mathf.FloorToInt((b.center.x - r) / Cell), x1 = Mathf.FloorToInt((b.center.x + r) / Cell), z0 = Mathf.FloorToInt((b.center.y - r) / Cell), z1 = Mathf.FloorToInt((b.center.y + r) / Cell);
                    for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                    {
                        long key = ((long)x << 32) ^ (uint)z;
                        if (!_bgrid.TryGetValue(key, out var l)) _bgrid[key] = l = new List<int>(4);
                        l.Add(i);
                    }
                }
            }

            public static bool InsideBuilding(in BuildingPlacement b, Vector2 p, float margin)
            {
                float r = b.yaw * Mathf.Deg2Rad; float sn = Mathf.Sin(r), cs = Mathf.Cos(r);
                Vector2 rel = p - b.center;
                float x = rel.x * cs - rel.y * sn, z = rel.x * sn + rel.y * cs;      // x along the building's right, z along its forward
                return Mathf.Abs(x) <= b.size.x * 0.5f + margin && Mathf.Abs(z) <= b.size.y * 0.5f + margin;
            }

            /// <summary>Road clearance only: at least half width + KerbMargin from every road centre line of every kind.</summary>
            public bool OnRoad(Vector2 p, float extra = 0f)
            {
                for (int i = 0; i < _half.Length; i++)
                {
                    if (p.x < _bbMin[i].x || p.y < _bbMin[i].y || p.x > _bbMax[i].x || p.y > _bbMax[i].y) continue;
                    if (_geo.centerlines[i].DistanceTo(p) < _half[i] + KerbMargin + extra - 0.0001f) return true;
                }
                return false;
            }

            public bool InBuilding(Vector2 p, float margin)
            {
                if (!_bgrid.TryGetValue(((long)Mathf.FloorToInt(p.x / Cell) << 32) ^ (uint)Mathf.FloorToInt(p.y / Cell), out var l)) return false;
                foreach (int i in l) if (InsideBuilding(_buildings[i], p, margin)) return true;
                return false;
            }

            public bool OnBridge(Vector2 p) { foreach (var b in _bridges) if (b.Contains(p, BridgeMargin)) return true; return false; }

            public bool PointOk(Vector2 p)
            {
                float h = _net.mapHalfSize - 5f;
                if (Mathf.Abs(p.x) > h || Mathf.Abs(p.y) > h) return false;
                if (MapTerrain.IsNearWater(p, WaterMargin)) return false;
                if (OnRoad(p)) return false;
                if (InBuilding(p, WallMargin)) return false;
                if (OnBridge(p)) return false;
                return true;
            }
        }

        // ------------------------------------------------------------------ obstacles (PROMPT_39)

        /// <summary>Clearance between a walking person's line and the edge of a pole, trunk or post.</summary>
        public const float ObstacleClearance = 0.4f;

        /// <summary>The static things standing on sidewalks: lamp posts, trees, sign posts, traffic-light posts, bus-stop posts and benches, small street furniture.</summary>
        public static List<(Vector2 p, float r)> Obstacles(RoadNetworkData net, RoadGeometryResult geo, MapLayout layout)
        {
            var list = new List<(Vector2, float)>();
            foreach (var m in layout.lamps) list.Add((new Vector2(m.pos.x, m.pos.z), 0.12f));
            foreach (var t in layout.trees) list.Add((new Vector2(t.pos.x, t.pos.z), 0.2f * t.scale));
            foreach (var m in layout.signs) list.Add((new Vector2(m.pos.x, m.pos.z), 0.05f));
            foreach (var b in layout.busStops)
            {
                var rot = Quaternion.Euler(0f, b.yaw, 0f);
                Vector2 At(float x, float z) { var q = b.pos + rot * new Vector3(x, 0f, z); return new Vector2(q.x, q.z); }
                list.Add((At(-1.5f, -0.55f), 0.08f)); list.Add((At(1.5f, -0.55f), 0.08f));
                for (float x = -1f; x <= 1f; x += 0.5f) list.Add((At(x, -0.3f), 0.23f));
            }
            foreach (var j in geo.junctions)
            {
                if (net.Degree(j.node) < 4) continue;
                foreach (var arm in j.arms)
                {
                    if (!arm.Sidewalk) continue;
                    Vector2 heading = -arm.dir, right = new Vector2(heading.y, -heading.x);
                    list.Add((arm.line.PointAt(arm.trim + 1.2f) + right * (arm.half + 0.9f), 0.14f));   // traffic-light mast (collar; the base plate is flat)
                }
            }
            foreach (var d in layout.decor)
            {
                if (d.size.y < 0.08f || d.pos.y > 1.2f || Mathf.Max(d.size.x, d.size.z) > 2.5f) continue;
                list.Add((new Vector2(d.pos.x, d.pos.z), Mathf.Max(d.size.x, d.size.z) * 0.5f));
            }
            return list;
        }

        /// <summary>Shifts each sample across the sidewalk so both walking lines pass the obstacles beside it; a sample with no free position is dropped (the chain is cut there).</summary>
        static void Avoid(Vector2[] sp, Vector2[] so, bool[] ok, bool closed, List<(Vector2 p, float r)> obstacles, Validator val)
        {
            var near = new List<(float q, float r)>(); var close = new List<(Vector2 p, float r)>(); var options = new List<float>();
            float lo = Mathf.Min(CrowdRules.WalkLateralRoad, CrowdRules.WalkLateralWall), hi = Mathf.Max(CrowdRules.WalkLateralRoad, CrowdRules.WalkLateralWall);
            float previous = 0f;
            for (int i = 0; i < sp.Length; i++)
            {
                if (!ok[i]) { previous = 0f; continue; }
                near.Clear(); close.Clear();
                Vector2 o = so[i], t = new Vector2(-o.y, o.x), origin = sp[i];
                foreach (var ob in obstacles)
                {
                    Vector2 d = ob.p - origin;
                    if (d.sqrMagnitude > 36f) continue;
                    close.Add(ob);
                    if (Mathf.Abs(Vector2.Dot(d, t)) > ob.r + ObstacleClearance + 0.3f) continue;
                    float q = Vector2.Dot(d, o);
                    if (q > -2.5f && q < 2.5f) near.Add((q, ob.r + ObstacleClearance));
                }
                if (close.Count == 0) { previous = 0f; continue; }
                options.Clear(); options.Add(0f); options.Add(previous);
                foreach (var (q, r) in near) { options.Add(q - hi - r - 0.02f); options.Add(q - lo + r + 0.02f); }
                for (float x = -1.6f; x <= 1.61f; x += 0.2f) options.Add(x);
                float prev = previous;
                options.Sort((a, b) => (Mathf.Abs(a - prev) + 0.3f * Mathf.Abs(a)).CompareTo(Mathf.Abs(b - prev) + 0.3f * Mathf.Abs(b)));
                bool found = false;
                foreach (float shift in options)
                {
                    if (Mathf.Abs(shift) > 1.6f) continue;
                    bool free = true;
                    foreach (var (q, r) in near) if (q - shift > lo - r && q - shift < hi + r) { free = false; break; }
                    Vector2 p = origin + o * shift;
                    if (!free || !val.PointOk(p)) continue;
                    // the stretch from the previous sample must pass clear as well
                    if (i > 0 && ok[i - 1] && !SegmentClear(sp[i - 1], so[i - 1], p, o, close)) continue;
                    sp[i] = p; previous = shift; found = true; break;
                }
                if (!found) { ok[i] = false; previous = 0f; }
            }
            if (closed && sp.Length > 2 && ok[0] && ok[sp.Length - 1] && !SegmentClear(sp[sp.Length - 1], so[sp.Length - 1], sp[0], so[0], obstacles)) ok[0] = false;
        }

        static bool SegmentClear(Vector2 a, Vector2 oa, Vector2 b, Vector2 ob, List<(Vector2 p, float r)> obstacles)
        {
            for (int k = 0; k <= 8; k++)
            {
                float u = k / 8f;
                Vector2 p = Vector2.Lerp(a, b, u), o = Vector2.Lerp(oa, ob, u).normalized;
                Vector2 road = p + o * CrowdRules.WalkLateralRoad, wall = p + o * CrowdRules.WalkLateralWall;
                foreach (var x in obstacles)
                {
                    float min = x.r + ObstacleClearance - 0.05f;
                    if ((road - x.p).sqrMagnitude < min * min || (wall - x.p).sqrMagnitude < min * min) return false;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ strips

        sealed class Strip { public List<Vector2> pts = new List<Vector2>(); public List<Vector2> outv = new List<Vector2>(); public Vector2 startDir, endDir; /* unit tangent of travel from start to end at the ends */ }

        static Vector2 Rot90(Vector2 v) => new Vector2(-v.y, v.x);

        static bool LineIntersect(Vector2 p, Vector2 dp, Vector2 q, Vector2 dq, out float s, out float t)
        {
            float cr = dp.x * dq.y - dp.y * dq.x; s = t = 0f;
            if (Mathf.Abs(cr) < 1e-4f) return false;
            Vector2 w = q - p;
            s = (w.x * dq.y - w.y * dq.x) / cr; t = (w.x * dp.y - w.y * dp.x) / cr;
            return true;
        }

        public static CrowdPathData Build(RoadNetworkData net, MapSettings cfg, RoadGeometryResult geo, MapLayout layout)
        {
            var val = new Validator(net, geo, layout);
            int segCount = net.segments.Count;
            float off = 0f;
            var strips = new Strip[segCount * 2];
            for (int i = 0; i < segCount; i++)
            {
                var seg = net.segments[i];
                if (!RoadNetworkData.HasSidewalk(seg.kind)) continue;
                var line = geo.centerlines[i];
                float s0 = geo.trimStart[i], s1 = line.Length - geo.trimEnd[i];
                if (s1 - s0 < 2f) continue;
                off = net.HalfWidth(seg.kind) + net.sidewalkWidth * 0.5f;
                for (int side = 0; side < 2; side++)
                {
                    float sign = side == 0 ? 1f : -1f;
                    var st = new Strip();
                    int steps = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / StripStep));
                    for (int k = 0; k <= steps; k++)
                    {
                        float s = Mathf.Lerp(s0, s1, k / (float)steps);
                        Vector2 c = line.PointAt(s), n = Rot90(line.SmoothTangentAt(s));
                        st.pts.Add(c + n * (sign * off)); st.outv.Add(n * sign);
                    }
                    st.startDir = line.SmoothTangentAt(s0); st.endDir = line.SmoothTangentAt(s1);
                    strips[i * 2 + side] = st;
                }
            }

            // end code = strip * 2 + end (0 = at node a, 1 = at node b)
            var link = new Dictionary<int, int>();
            var cornerCentre = new Dictionary<int, Vector2>();
            var corner = new Dictionary<int, List<Vector2>>();     // code -> intermediate points from this end towards the linked end
            int EndCode(RoadArm arm, bool leftSide)
            {
                // "left" = CCW side of the arm's outward direction. At the a end the outward direction is the segment direction (CCW side = left strip, side 0); at the b end it is reversed.
                int side = arm.atStart ? (leftSide ? 0 : 1) : (leftSide ? 1 : 0);
                return (arm.segment * 2 + side) * 2 + (arm.atStart ? 0 : 1);
            }
            Vector2 EndPoint(int code) { var st = strips[code >> 1]; return (code & 1) == 0 ? st.pts[0] : st.pts[st.pts.Count - 1]; }
            Vector2 ApproachDir(int code) { var st = strips[code >> 1]; return (code & 1) == 0 ? -st.startDir : st.endDir; }   // direction of travel towards the junction

            foreach (var j in geo.junctions)
            {
                int n = j.arms.Count;
                if (n < 2) continue;
                for (int i = 0; i < n; i++)
                {
                    var ai = j.arms[i]; var aj = j.arms[(i + 1) % n];
                    if (!ai.Sidewalk || !aj.Sidewalk) continue;
                    int ca = EndCode(ai, true), cb = EndCode(aj, false);
                    if (ca == cb || strips[ca >> 1] == null || strips[cb >> 1] == null) continue;
                    if (link.ContainsKey(ca) || link.ContainsKey(cb)) continue;
                    Vector2 pa = EndPoint(ca), pb = EndPoint(cb);
                    var mid = new List<Vector2>();
                    if (LineIntersect(pa, ApproachDir(ca), pb, ApproachDir(cb), out float sA, out float sB) && sA > 0.05f && sB > 0.05f && sA < 30f && sB < 30f)
                    {
                        Vector2 ctl = pa + ApproachDir(ca) * sA;
                        for (int k = 1; k < 8; k++) { float t = k / 8f, u = 1f - t; mid.Add(u * u * pa + 2f * u * t * ctl + t * t * pb); }
                    }
                    else
                    {
                        float d = (pb - pa).magnitude; int cnt = Mathf.FloorToInt(d / StripStep);
                        for (int k = 1; k <= cnt; k++) mid.Add(Vector2.Lerp(pa, pb, k / (float)(cnt + 1)));
                    }
                    link[ca] = cb; link[cb] = ca;
                    corner[ca] = mid; var rev = new List<Vector2>(mid); rev.Reverse(); corner[cb] = rev;
                    // every corner point is away from the road = away from the junction centre
                    cornerCentre[ca] = cornerCentre[cb] = j.pos;
                }
            }
            return Assemble(net, cfg, layout, val, strips, link, corner, cornerCentre, Obstacles(net, geo, layout));
        }

        sealed class RawChain { public List<Vector2> pts = new List<Vector2>(); public List<Vector2> outv = new List<Vector2>(); public bool closed; }

        static CrowdPathData Assemble(RoadNetworkData net, MapSettings cfg, MapLayout layout, Validator val, Strip[] strips, Dictionary<int, int> link, Dictionary<int, List<Vector2>> corner, Dictionary<int, Vector2> cornerCentre, List<(Vector2 p, float r)> obstacles)
        {
            var raws = new List<RawChain>();
            var visited = new bool[strips.Length];
            for (int k = 0; k < strips.Length; k++)
            {
                if (strips[k] == null || visited[k]) continue;
                // walk backwards to the start of the chain (or detect a loop)
                int curStrip = k, entry = 0; bool loop = false; int guard = 0;
                while (guard++ < strips.Length + 2)
                {
                    int code = curStrip * 2 + entry;
                    if (!link.TryGetValue(code, out int other)) break;
                    int ps = other >> 1, pe = other & 1;
                    curStrip = ps; entry = 1 - pe;       // we arrive at the linked end; the entry to continue backwards is the strip's other end
                    if (curStrip == k) { loop = true; curStrip = k; entry = 0; break; }
                }
                var raw = new RawChain();
                int s = curStrip, en = entry; int g2 = 0;
                while (g2++ < strips.Length + 2)
                {
                    if (visited[s]) { raw.closed = true; break; }
                    visited[s] = true;
                    var st = strips[s];
                    if (en == 0) { raw.pts.AddRange(st.pts); raw.outv.AddRange(st.outv); }
                    else for (int i = st.pts.Count - 1; i >= 0; i--) { raw.pts.Add(st.pts[i]); raw.outv.Add(st.outv[i]); }
                    int exitCode = s * 2 + (1 - en);
                    if (!link.TryGetValue(exitCode, out int nxt)) break;
                    var mid = corner[exitCode]; var centre = cornerCentre[exitCode];
                    foreach (var p in mid) { raw.pts.Add(p); Vector2 o = p - centre; raw.outv.Add(o.sqrMagnitude > 1e-6f ? o.normalized : Vector2.up); }
                    s = nxt >> 1; en = nxt & 1;
                }
                if (raw.pts.Count >= 2) raws.Add(raw);
            }

            // ---- resample, validate, cut ----
            var outPts = new List<Vector2>(); var outOut = new List<Vector2>(); var starts = new List<int>(); var counts = new List<int>(); var closed = new List<bool>();
            foreach (var raw in raws)
            {
                var pts = raw.pts; var ov = raw.outv;
                int n = pts.Count; int segs = raw.closed ? n : n - 1;
                var cum = new float[n + 1];
                for (int i = 0; i < segs; i++) cum[i + 1] = cum[i] + (pts[(i + 1) % n] - pts[i]).magnitude;
                float total = cum[segs];
                if (total < MinPiece) continue;
                int count = Mathf.Max(2, Mathf.CeilToInt(total / Spacing));
                int samples = raw.closed ? count : count + 1;
                var sp = new Vector2[samples]; var so = new Vector2[samples]; var ok = new bool[samples];
                int seg = 0;
                for (int i = 0; i < samples; i++)
                {
                    float d = i * total / count;
                    while (seg < segs - 1 && cum[seg + 1] < d) seg++;
                    float l = cum[seg + 1] - cum[seg]; float t = l > 1e-5f ? Mathf.Clamp01((d - cum[seg]) / l) : 0f;
                    int a = seg, b = (seg + 1) % n;
                    sp[i] = Vector2.Lerp(pts[a], pts[b], t);
                    Vector2 o = Vector2.Lerp(ov[a], ov[b], t); so[i] = o.sqrMagnitude > 1e-6f ? o.normalized : Vector2.up;
                    ok[i] = val.PointOk(sp[i]);
                }
                Avoid(sp, so, ok, raw.closed, obstacles, val);
                bool allOk = true; int firstBad = -1;
                for (int i = 0; i < samples; i++) if (!ok[i]) { allOk = false; if (firstBad < 0) firstBad = i; }
                if (allOk)
                {
                    if (raw.closed && samples >= 8) Emit(sp, so, 0, samples, true, outPts, outOut, starts, counts, closed);
                    else Emit(sp, so, 0, samples, false, outPts, outOut, starts, counts, closed);
                    continue;
                }
                // rotate a closed chain so that it starts at an invalid sample (the pieces then never wrap)
                int begin = raw.closed ? firstBad : 0, len = raw.closed ? samples : samples;
                int runStart = -1;
                for (int k = 0; k <= len; k++)
                {
                    int idx = (begin + k) % samples; bool good = k < len && ok[idx];
                    if (good && runStart < 0) runStart = k;
                    if (!good && runStart >= 0)
                    {
                        int runLen = k - runStart;
                        if ((runLen - 1) * (total / count) >= MinPiece)
                        {
                            var rp = new Vector2[runLen]; var ro = new Vector2[runLen];
                            for (int q = 0; q < runLen; q++) { rp[q] = sp[(begin + runStart + q) % samples]; ro[q] = so[(begin + runStart + q) % samples]; }
                            Emit(rp, ro, 0, runLen, false, outPts, outOut, starts, counts, closed);
                        }
                        runStart = -1;
                    }
                }
            }

            var data = ScriptableObject.CreateInstance<CrowdPathData>();
            data.walkY = cfg.roadHeight + cfg.curbHeight;
            data.points = outPts.ToArray(); data.outward = outOut.ToArray(); data.chainStart = starts.ToArray(); data.chainCount = counts.ToArray(); data.chainClosed = closed.ToArray();
            BuildPois(data, layout);
            data.bakedHash = data.ComputeHash();
            return data;
        }

        static void Emit(Vector2[] p, Vector2[] o, int from, int count, bool isClosed, List<Vector2> pts, List<Vector2> outs, List<int> starts, List<int> counts, List<bool> closed)
        {
            starts.Add(pts.Count); counts.Add(count); closed.Add(isClosed);
            for (int i = 0; i < count; i++) { pts.Add(p[from + i]); outs.Add(o[from + i]); }
        }

        // ------------------------------------------------------------------ points of interest

        static void BuildPois(CrowdPathData data, MapLayout layout)
        {
            var cand = new List<(Vector2 face, CrowdPoiKind kind, float reach)>();
            foreach (var b in layout.busStops) cand.Add((new Vector2(b.pos.x, b.pos.z), CrowdPoiKind.BusStop, 5f));
            foreach (var b in layout.buildings)
            {
                if (b.style != BuildingStyle.Shop && b.landmark == LandmarkId.None) continue;
                float r = b.yaw * Mathf.Deg2Rad; Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
                Vector2 dir = b.front == 0 ? fwd : b.front == 1 ? right : b.front == 2 ? -fwd : -right;
                float half = (b.front & 1) == 0 ? b.size.y * 0.5f : b.size.x * 0.5f;
                cand.Add((b.center + dir * half, b.landmark != LandmarkId.None ? CrowdPoiKind.Landmark : CrowdPoiKind.Shop, MaxPoiReach));
            }
            foreach (var d in layout.decor)
                if (d.color.r == 126 && d.color.g == 88 && d.color.b == 54 && Mathf.Abs(d.size.x - 1.8f) < 0.01f && Mathf.Abs(d.size.y - 0.1f) < 0.01f)
                    cand.Add((new Vector2(d.pos.x, d.pos.z), CrowdPoiKind.Bench, 7f));

            var pc = new List<int>(); var ps = new List<float>(); var pf = new List<Vector2>(); var pk = new List<byte>();
            foreach (var c in cand)
            {
                // nearest chain sample within reach
                float best = c.reach; int bc = -1; float bs = 0f;
                for (int ch = 0; ch < data.chainStart.Length; ch++)
                {
                    int s0 = data.chainStart[ch], n = data.chainCount[ch]; float acc = 0f;
                    for (int i = 0; i + 1 < n + (data.chainClosed[ch] ? 1 : 0); i++)
                    {
                        Vector2 a = data.points[s0 + i], b = data.points[s0 + (i + 1) % n], ab = b - a; float l2 = ab.sqrMagnitude, len = Mathf.Sqrt(l2);
                        float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c.face - a, ab) / l2) : 0f;
                        float d = (a + ab * t - c.face).magnitude;
                        if (d < best) { best = d; bc = ch; bs = acc + t * len; }
                        acc += len;
                    }
                }
                if (bc < 0) continue;
                bool dup = false;
                for (int i = 0; i < pc.Count; i++) if (pc[i] == bc && Mathf.Abs(ps[i] - bs) < 4f) { dup = true; break; }
                if (dup) continue;
                pc.Add(bc); ps.Add(bs); pf.Add(c.face); pk.Add((byte)c.kind);
            }
            data.poiChain = pc.ToArray(); data.poiS = ps.ToArray(); data.poiFace = pf.ToArray(); data.poiKind = pk.ToArray();
            data.Invalidate();
        }
    }
}
