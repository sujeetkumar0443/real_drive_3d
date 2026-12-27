using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_55 step 4: Documentation/CityPack/mega_roads.json -> RoadNetwork_MegaCity.asset and LaneGraph_MegaCity.asset, and the check of the trace against the real road surface.</summary>
    public static class MegaCityRoads
    {
        public const string JsonPath = "Documentation/CityPack/mega_roads.json", NetworkPath = "Assets/_Project/Data/World/RoadNetwork_MegaCity.asset", GraphPath = "Assets/_Project/Data/World/LaneGraph_MegaCity.asset";
        /// <summary>The apron turnaround of the airport (paved ground, no road mesh).</summary>
        public const int ApronEdge = 70;

        // ------------------------------------------------ a small JSON reader (objects, arrays, numbers, strings)
        public static object ParseJson(string s) { int i = 0; return Value(s, ref i); }
        static void Skip(string s, ref int i) { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ',' || s[i] == ':')) i++; }
        static object Value(string s, ref int i)
        {
            Skip(s, ref i); char c = s[i];
            if (c == '{') { i++; var d = new Dictionary<string, object>(); for (; ; ) { Skip(s, ref i); if (s[i] == '}') { i++; return d; } string k = (string)Value(s, ref i); d[k] = Value(s, ref i); } }
            if (c == '[') { i++; var l = new List<object>(); for (; ; ) { Skip(s, ref i); if (s[i] == ']') { i++; return l; } l.Add(Value(s, ref i)); } }
            if (c == '"') { var sb = new StringBuilder(); for (i++; s[i] != '"'; i++) { if (s[i] == '\\') { i++; if (s[i] == 'u') { sb.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber)); i += 4; continue; } } sb.Append(s[i]); } i++; return sb.ToString(); }
            int a = i; while (i < s.Length && ",]} \r\n\t".IndexOf(s[i]) < 0) i++;
            string w = s.Substring(a, i - a); return w == "true" ? true : w == "false" ? false : w == "null" ? null : (object)double.Parse(w, CultureInfo.InvariantCulture);
        }
        public static float F(object o) => (float)(double)o;

        // ------------------------------------------------ network
        public static RoadNetworkData ReadNetwork(string json)
        {
            var d = (Dictionary<string, object>)ParseJson(json); var net = ScriptableObject.CreateInstance<RoadNetworkData>();
            net.seed = 55; net.mapHalfSize = 960f; net.sidewalkWidth = 3f;
            foreach (List<object> n in (List<object>)d["nodes"]) net.nodes.Add(new RoadNode { pos = new Vector2(F(n[0]), F(n[1])) });
            foreach (Dictionary<string, object> e in (List<object>)d["edges"])
            {
                var pts = ((List<object>)e["points"]).Cast<List<object>>().Select(p => new Vector3(F(p[0]), F(p[1]), F(p[2]))).ToArray();
                int a = (int)F(e["a"]), b = (int)F(e["b"]); float w = F(e["width"]);
                var seg = new RoadSegment { a = a, b = b, kind = RoadKind.Street, width = w, elevated = pts.Max(p => p.y) > 4f };
                if (a != b) { seg.line = pts; net.segments.Add(seg); continue; }
                // a ring road that starts and ends in the same junction is cut in the middle, so that both ways round are roads of their own
                int mid = pts.Length / 2; int node = net.nodes.Count; net.nodes.Add(new RoadNode { pos = new Vector2(pts[mid].x, pts[mid].z) });
                seg.b = node; seg.line = pts.Take(mid + 1).ToArray(); net.segments.Add(seg);
                net.segments.Add(new RoadSegment { a = node, b = b, kind = RoadKind.Street, width = w, line = pts.Skip(mid).ToArray() });
            }
            for (int i = 0; i < net.nodes.Count; i++) if (net.Degree(i) == 1) { var n = net.nodes[i]; n.culDeSac = true; net.nodes[i] = n; }
            return net;
        }

        /// <summary>The junctions where the pack has traffic lights: the nearest junction (3 roads or more) within 40 m of every light.</summary>
        public static HashSet<int> SignalNodes(RoadNetworkData net, IEnumerable<Vector3> lights)
        {
            var set = new HashSet<int>();
            foreach (var l in lights)
            {
                int best = -1; float bd = 40f;
                for (int i = 0; i < net.nodes.Count; i++) { if (net.Degree(i) < 3) continue; float d = Vector2.Distance(net.nodes[i].pos, new Vector2(l.x, l.z)); if (d < bd) { bd = d; best = i; } }
                if (best >= 0) set.Add(best);
            }
            return set;
        }

        /// <summary>The foot of every traffic light of the pack (Day_URP), read once by the builder.</summary>
        public static readonly Vector3[] SignalFeet =
        {
            new Vector3(-272.0f, 0, 112.3f), new Vector3(-277.9f, 0, 97.0f), new Vector3(-779.4f, 0, 391.1f), new Vector3(-367.9f, 0, 414.9f), new Vector3(-759.0f, 0, -232.6f), new Vector3(-757.4f, 0, -369.9f), new Vector3(-643.3f, 0, -429.9f),
            new Vector3(-224.8f, 0, -485.4f), new Vector3(173.0f, 0, -390.5f), new Vector3(289.5f, 0, -383.0f), new Vector3(288.0f, 0, -289.2f), new Vector3(287.7f, 0, -289.1f), new Vector3(305.1f, 0, 93.6f), new Vector3(-644.6f, 0, -372.2f),
        };

        static T Store<T>(T fresh, string path) where T : ScriptableObject
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path); fresh.name = Path.GetFileNameWithoutExtension(path);
            if (old == null) { AssetDatabase.CreateAsset(fresh, path); return fresh; }
            EditorUtility.CopySerialized(fresh, old); UnityEngine.Object.DestroyImmediate(fresh); EditorUtility.SetDirty(old); return old;
        }

        public static void BuildAssets(StringBuilder log)
        {
            var net = Store(ReadNetwork(File.ReadAllText(JsonPath)), NetworkPath);
            var problems = net.Validate(); foreach (var p in problems) log.AppendLine("NETWORK PROBLEM " + p);
            var signals = SignalNodes(net, SignalFeet);
            var g = Store(TracedLaneGraphBuilder.Build(net, signals), GraphPath); g.Prepare();
            float km = 0f; for (int i = 0; i < net.segments.Count; i++) km += net.Centerline(i).Length;
            log.AppendLine($"network: {net.nodes.Count} nodes, {net.segments.Count} roads, {km / 1000f:0.00} km; dead ends {net.nodes.Count(n => n.culDeSac)}; flyovers {net.segments.Count(s => s.elevated)}");
            log.AppendLine($"lanes: {g.RoadLaneCount()} road lanes, {g.lanes.Length - g.RoadLaneCount()} connectors; strongly connected {TracedLaneGraphBuilder.StronglyConnected(g)}; signals at junctions {string.Join(",", signals.OrderBy(x => x))}");
            var curvy = g.lanes.Where(l => !l.isConnector).SelectMany(l => Kinks(l)).ToList(); log.AppendLine($"lane points with a kink over 35 degrees: {curvy.Count} {string.Join(" ", curvy.Take(20))}");
            AssetDatabase.SaveAssets();
        }

        static IEnumerable<string> Kinks(Lane l)
        {
            for (int i = 1; i + 1 < l.points.Length; i++) if (Vector2.Angle(l.points[i] - l.points[i - 1], l.points[i + 1] - l.points[i]) > 35f) yield return $"road{l.segment}@({l.points[i].x:0},{l.points[i].y:0})";
        }

        // ------------------------------------------------ verification against the built scene (colliders must be loaded)
        public struct Fault { public int segment; public float s; public Vector3 p; public string what; }

        public static bool IsSolid(Collider c) => c != null && (c.name.StartsWith(MegaCityBuilder.SolidName) || c.name.StartsWith(MegaCityBuilder.PackBoxName));

        /// <summary>The surface below a point of a road: the first hit from 2.5 m above its height (so the flyover never hides the road below).</summary>
        public static bool Surface(Vector3 p, out RaycastHit hit, out SurfaceType type)
        {
            type = SurfaceType.Concrete;
            if (!Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return false;
            var m = hit.collider.GetComponent<SurfaceMarker>(); if (m != null) type = m.Surface;
            return true;
        }

        public static List<Fault> VerifyTrace(RoadNetworkData net, out int samples)
        {
            var list = new List<Fault>(); samples = 0;
            for (int i = 0; i < net.segments.Count; i++)
            {
                var line = net.Centerline(i); var seg = net.segments[i];
                for (float s = 0f; s <= line.Length; s += 5f)
                {
                    var q = line.PointAt(s); var p = new Vector3(q.x, TracedLaneGraphBuilder.HeightAt(seg.line, s), q.y); samples++;
                    Check(p, 3f, i, s, i == ApronIndex(net), list);
                }
            }
            return list;
        }

        /// <summary>Index of the apron road in the network (the ring before it was cut in two).</summary>
        public static int ApronIndex(RoadNetworkData net) { for (int i = 0; i < net.segments.Count; i++) { var s = net.segments[i]; if ((s.a == 43 && s.b == 44) || (s.a == 44 && s.b == 43)) return i; } return -1; }

        static void Check(Vector3 p, float clear, int segment, float s, bool apron, List<Fault> list)
        {
            if (!Surface(p, out var hit, out var type)) { list.Add(new Fault { segment = segment, s = s, p = p, what = "no ground" }); return; }
            if (Mathf.Abs(hit.point.y - p.y) > 0.3f) list.Add(new Fault { segment = segment, s = s, p = p, what = $"height {hit.point.y:0.00} instead of {p.y:0.00} on {hit.collider.name}" });
            else if (type != SurfaceType.Asphalt && !apron) list.Add(new Fault { segment = segment, s = s, p = p, what = $"surface {type} ({hit.collider.name})" });
            foreach (var c in Physics.OverlapSphere(p + Vector3.up * (clear + 0.2f), clear, ~0, QueryTriggerInteraction.Ignore)) if (IsSolid(c)) { list.Add(new Fault { segment = segment, s = s, p = p, what = $"{c.name} closer than {clear} m" }); break; }
        }

        /// <summary>The lanes themselves (offset from the traced line, connectors included): on asphalt, at the right height, room for a car.</summary>
        public static List<Fault> VerifyLanes(LaneGraphData g, RoadNetworkData net, out int samples)
        {
            var list = new List<Fault>(); samples = 0; int apron = ApronIndex(net);
            foreach (var l in g.lanes)
                for (float s = 0f; s <= l.Length; s += 4f)
                {
                    var q = l.PointAt(s); var p = new Vector3(q.x, l.HeightAt(s), q.y); samples++;
                    int before = list.Count; Check(p, 1.2f, l.segment, s, (!l.isConnector && l.segment == apron) || l.junction == 43 || l.junction == 44, list);
                    if (list.Count > before) { var f = list[list.Count - 1]; f.what = $"lane {l.id}{(l.isConnector ? $" (connector at node {l.junction})" : "")}: " + f.what; list[list.Count - 1] = f; }
                }
            return list;
        }

        /// <summary>Half a car (0.95 m) and a hand's breadth: nothing of the pack may stand closer to the line a car follows.</summary>
        public const float LaneClearance = 1.35f, TurnClearance = 2.4f;

        const int Rays = 60;   // every 6 degrees: with fewer a thin sign plate slips through

        /// <summary>PROMPT_56: walls that belong to the ground meshes of the pack (parapets, the thin wall in the wedge beside the ramp): upright, higher than a kerb.</summary>
        static bool IsWall(RaycastHit hit) => hit.collider.name.StartsWith("Ground") && Mathf.Abs(hit.normal.y) < 0.3f;

        /// <summary>Distance from a lane point to the nearest pole, wall or sign beside it (bumper to roof height), at most reach; away = direction to go.</summary>
        public static float SideClearance(Vector3 p, float reach, out Vector2 away)
        {
            float best = reach; away = Vector2.zero;
            foreach (float h in new[] { 0.45f, 1.1f })
                for (int k = 0; k < Rays; k++)
                {
                    float a = k * 2f * Mathf.PI / Rays; var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    foreach (var hit in Physics.RaycastAll(p + Vector3.up * h, d, best, ~0, QueryTriggerInteraction.Ignore)) if ((IsSolid(hit.collider) || hit.collider.name == "Trunks" || IsWall(hit)) && hit.distance < best) { best = hit.distance; away = new Vector2(-d.x, -d.z); }
                }
            return best;
        }

        /// <summary>Where the poles, signs and walls round a point stand (bumper height), for the report.</summary>
        public static string SolidsNear(Vector3 p, float reach)
        {
            var seen = new List<Vector3>();
            for (int k = 0; k < 180; k++) { float a = k * Mathf.PI / 90f; if (Physics.Raycast(p + Vector3.up * 0.8f, new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), out var h, reach, ~0, QueryTriggerInteraction.Ignore) && IsSolid(h.collider) && !seen.Any(q => (q - h.point).sqrMagnitude < 0.16f)) seen.Add(h.point); }
            return string.Join(" ", seen.Select(q => $"({q.x:0.0}, {q.z:0.0}) {Vector2.Distance(new Vector2(p.x, p.z), new Vector2(q.x, q.z)):0.0} m;"));
        }

        /// <summary>Every place where a car on its lane would touch something, one line per lane and object.</summary>
        public static List<string> TightSpots(LaneGraphData g)
        {
            var list = new List<string>();
            foreach (var l in g.lanes)
            {
                float worst = LaneClearance, at = -1f; for (float s = 0f; s <= l.Length; s += 1f) { var q = l.PointAt(s); float c = SideClearance(new Vector3(q.x, l.HeightAt(s), q.y), LaneClearance, out _); if (c < worst) { worst = c; at = s; } }
                if (at >= 0f) { var q = l.PointAt(at); list.Add($"lane {l.id}{(l.isConnector ? $" (connector at node {l.junction})" : $" of road {l.segment}")} at ({q.x:0.0}, {q.y:0.0}): {worst:0.00} m"); }
            }
            return list;
        }

        /// <summary>Bends the lanes round the poles and signs that stand on the kerb corners (the pack is not touched). Ends of a lane stay where they are unless every lane that meets there can move with them.</summary>
        /// <summary>PROMPT_56: the point where lanes meet stands too close to a pole: every lane that ends there moves sideways with it, fading out over 18 m, so the lanes stay joined.</summary>
        static int FreeEnds(LaneGraphData g)
        {
            const float Along = 18f, Most = 1.5f; int moved = 0; var done = new List<Vector3>();
            foreach (var first in g.lanes)
            {
                if (first.isConnector) continue;
                for (int end = 0; end < 2; end++)
                {
                    Vector2 at = end == 0 ? first.points[0] : first.points[first.points.Length - 1]; float s0 = end == 0 ? 0f : first.Length, y = first.HeightAt(s0); if (done.Any(d => (new Vector2(d.x, d.z) - at).sqrMagnitude < 0.01f && Mathf.Abs(d.y - y) < 1f)) continue; done.Add(new Vector3(at.x, y, at.y));
                    var members = g.lanes.Where(l => ((l.points[0] - at).sqrMagnitude < 0.01f && Mathf.Abs(l.HeightAt(0f) - y) < 1f) || ((l.points[l.points.Length - 1] - at).sqrMagnitude < 0.01f && Mathf.Abs(l.HeightAt(l.Length) - y) < 1f)).ToArray();
                    float want = members.Any(Turns) ? 2.6f : 1.6f; Vector2 dir = first.DirectionAt(s0), side = new Vector2(dir.y, -dir.x); float shift = 0f;
                    for (int k = 0; k < 20; k++) { Vector2 q = at + side * shift; float c = SideClearance(new Vector3(q.x, y, q.y), want, out var away); if (c >= want) break; float push = Vector2.Dot(away, side); if (Mathf.Abs(push) < 0.2f) break; shift = Mathf.Clamp(shift + Mathf.Sign(push) * Mathf.Min(0.2f, want - c + 0.02f), -Most, Most); }
                    if (Mathf.Abs(shift) < 0.02f) continue; moved++; Vector2 now = at + side * shift; done.Add(new Vector3(now.x, y, now.y));
                    foreach (var l in members)
                    {
                        bool atStart = (l.points[0] - at).sqrMagnitude < 0.01f; int n = Mathf.Max(5, Mathf.CeilToInt(l.Length) + 1); var p = new Vector2[n]; var h = new float[n]; float fade = Mathf.Min(Along, l.Length * 0.9f);
                        for (int i = 0; i < n; i++) { float s = l.Length * i / (n - 1), d = atStart ? s : l.Length - s; p[i] = l.PointAt(s) + side * shift * Mathf.SmoothStep(1f, 0f, d / fade); h[i] = l.HeightAt(s); }
                        l.points = p; l.heights = h; l.Prepare();
                    }
                }
            }
            return moved;
        }

        /// <summary>A turn that passes a pole gets a new smooth curve between the same ends: of all handle lengths the one with the most room to the pole and no sharp bend.</summary>
        static bool Refit(Lane l)
        {
            float Room(Vector2[] q) { float c = TurnClearance; for (int i = 0; i < q.Length; i++) c = Mathf.Min(c, SideClearance(new Vector3(q[i].x, l.HeightAt(l.Length * i / (q.Length - 1)), q[i].y), TurnClearance, out _)); return c; }
            float Radius(Vector2[] q) { float r = 50f; for (int i = 1; i + 1 < q.Length; i++) { float turn = Vector2.Angle(q[i] - q[i - 1], q[i + 1] - q[i]) * Mathf.Deg2Rad; if (turn > 1e-3f) r = Mathf.Min(r, 0.5f * ((q[i] - q[i - 1]).magnitude + (q[i + 1] - q[i]).magnitude) / turn); } return r; }
            int n = Mathf.Max(9, Mathf.CeilToInt(l.Length) + 1); var now = Enumerable.Range(0, n).Select(i => l.PointAt(l.Length * i / (n - 1))).ToArray(); float room = Room(now); if (room >= TurnClearance) return false;
            Vector2 a = l.points[0], b = l.points[l.points.Length - 1], da = l.DirectionAt(0f), db = l.DirectionAt(l.Length); float d = Vector2.Distance(a, b), best = room + 0.08f * Mathf.Min(Radius(now), 7f); Vector2[] take = null;
            for (float u = 0.25f; u <= 1.01f; u += 0.075f)
                for (float v = 0.25f; v <= 1.01f; v += 0.075f)
                {
                    Vector2 p1 = a + da * d * u, p2 = b - db * d * v; var q = new Vector2[n]; for (int i = 0; i < n; i++) { float t = i / (n - 1f), o = 1f - t; q[i] = a * (o * o * o) + p1 * (3f * o * o * t) + p2 * (3f * o * t * t) + b * (t * t * t); }
                    float r = Radius(q); if (r < 3.2f) continue; float score = Room(q) + 0.08f * Mathf.Min(r, 7f); if (score > best + 0.02f) { best = score; take = q; }
                }
            if (take == null) return false; var h = new float[n]; for (int i = 0; i < n; i++) h[i] = l.HeightAt(l.Length * i / (n - 1)); l.points = take; l.heights = h; l.Prepare(); return true;
        }

        static bool Turns(Lane l) => l.isConnector && Vector2.Angle(l.DirectionAt(0f), l.DirectionAt(l.Length)) > 40f;

        static bool OnRoad(Vector2 q, float y) => Surface(new Vector3(q.x, y, q.y), out var hit, out var type) && type == SurfaceType.Asphalt && Mathf.Abs(hit.point.y - y) < 0.2f;

        /// <summary>A kerb stone or a raised wedge: the ground stands higher than the lane.</summary>
        static bool Raised(Vector2 q, float y) => Surface(new Vector3(q.x, y, q.y), out var hit, out var type) && type != SurfaceType.Asphalt && hit.point.y - y > 0.12f;

        /// <summary>PROMPT_56: a connector that climbs over a raised kerb wedge between two roads gets the shortest smooth way round the wedge, a car width on asphalt where there is room. Both ends and their directions stay. Lines that do not climb anything are left alone.</summary>
        static bool OffKerb(Lane l)
        {
            if (!l.isConnector || l.junction == 43 || l.junction == 44 || l.Length < 8f) return false;
            bool climbs = false; for (float s = 1.5f; s < l.Length - 1.5f && !climbs; s += 0.5f) climbs = Raised(l.PointAt(s), l.HeightAt(s)); if (!climbs) return false;
            const float Cell = 0.5f, Lead = 2f; Vector2 a = l.points[0] + l.DirectionAt(0f) * Lead, b = l.points[l.points.Length - 1] - l.DirectionAt(l.Length) * Lead;
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity; foreach (var q in l.points) { min = Vector2.Min(min, q); max = Vector2.Max(max, q); } min -= Vector2.one * 9f; max += Vector2.one * 9f;
            int w = Mathf.CeilToInt((max.x - min.x) / Cell) + 1, d = Mathf.CeilToInt((max.y - min.y) / Cell) + 1; Vector2 At(int k) => min + new Vector2(k % w, k / w) * Cell; int Of(Vector2 q) => Mathf.RoundToInt((q.y - min.y) / Cell) * w + Mathf.RoundToInt((q.x - min.x) / Cell);
            float Y(Vector2 q) { float t = Vector2.Distance(q, a) / Mathf.Max(0.1f, Vector2.Distance(q, a) + Vector2.Distance(q, b)); return Mathf.Lerp(l.HeightAt(0f), l.HeightAt(l.Length), t); }
            // price of a cell: 1 on asphalt with a car width of room, more near a kerb, not allowed on one
            var road = new bool[w * d]; for (int k = 0; k < road.Length; k++) { var q = At(k); road[k] = OnRoad(q, Y(q)); }
            float Price(int k) { if (!road[k]) return 60f; int x = k % w, y = k / w; float near = 9f; for (int dy = -6; dy <= 6; dy++) for (int dx = -6; dx <= 6; dx++) { int u = x + dx, v = y + dy; if (u < 0 || v < 0 || u >= w || v >= d || road[v * w + u]) continue; near = Mathf.Min(near, Mathf.Sqrt(dx * dx + dy * dy) * Cell); } return near < 3f ? 1f + (3f - near) * 2f + Mathf.Max(0f, 1.6f - near) * 6f : 1f; }
            var cost = Enumerable.Repeat(float.MaxValue, w * d).ToArray(); var from = new int[w * d]; var open = new SortedSet<(float c, int k)>(); int first = Of(a), last = Of(b); cost[first] = 0f; from[first] = -1; open.Add((0f, first));
            while (open.Count > 0)
            {
                var cur = open.Min; open.Remove(cur); if (cur.k == last) break; int x = cur.k % w, y = cur.k / w;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int u = x + dx, v = y + dy; if ((dx == 0 && dy == 0) || u < 0 || v < 0 || u >= w || v >= d) continue; int k = v * w + u; float c = cur.c + Price(k) * (dx != 0 && dy != 0 ? 1.4142f : 1f); if (c < cost[k]) { if (cost[k] < float.MaxValue) open.Remove((cost[k], k)); cost[k] = c; from[k] = cur.k; open.Add((c, k)); } }
            }
            if (cost[last] == float.MaxValue) return false; var way = new List<Vector2>(); for (int k = last; k >= 0; k = from[k]) way.Add(At(k)); way.Reverse(); way[0] = a; way[way.Count - 1] = b; way.Insert(0, l.points[0]); way.Add(l.points[l.points.Length - 1]);
            // even steps, then the steps of the grid are smoothed out; a point never moves onto a kerb
            var even = new Lane { points = way.ToArray() }; even.Prepare(); int n = Mathf.CeilToInt(even.Length * 2f) + 1; var p = new Vector2[n]; for (int i = 0; i < n; i++) p[i] = even.PointAt(even.Length * i / (n - 1)); int hold = Mathf.CeilToInt(Lead);
            float Room(Vector2 q) { for (float r = 0f; r <= 1.21f; r += 0.4f) for (int k = 0; k < (r == 0f ? 1 : 12); k++) { float t = k * Mathf.PI / 6f; var o = q + new Vector2(Mathf.Sin(t), Mathf.Cos(t)) * r; if (!OnRoad(o, Y(o))) return r - 0.4f; } return 1.2f; }   // free width round a point, up to half a car and a bit
            for (int pass = 0; pass < 600; pass++) for (int i = hold; i < n - hold; i++) { Vector2 q = Vector2.Lerp(p[i], (p[Mathf.Max(0, i - 2)] + p[Mathf.Min(n - 1, i + 2)] + p[i - 1] + p[i + 1]) * 0.25f, 0.5f); if (pass < 60 || Room(q) >= Mathf.Min(1.2f, Room(p[i]) - 0.01f)) p[i] = q; }
            for (int i = 3; i < n - 3; i++) if (Raised(p[i], Y(p[i]))) return false;
            var h = new float[n]; for (int i = 0; i < n; i++) h[i] = l.HeightAt(l.Length * i / (n - 1)); l.points = p; l.heights = h; l.Prepare(); return true;
        }

        /// <summary>PROMPT_56: the U-turn at a dead end was a half circle of 3.6 m radius, tighter than a car can drive, so the car swung into the wall. It now swings out a little first and uses the whole width (about 4.7 m radius), only where the ground is flat and nothing stands there.</summary>
        static bool WideUTurn(Lane l)
        {
            if (!l.isConnector) return false; Vector2 a = l.points[0], b = l.points[l.points.Length - 1], da = (l.points[1] - a).normalized, db = (b - l.points[l.points.Length - 2]).normalized; float gap = Vector2.Distance(a, b); if (Vector2.Angle(da, db) < 150f || gap > 9f) return false;
            Vector2 dir = (da - db).normalized, side = b - a; side = (side - dir * Vector2.Dot(side, dir)).normalized; float y = l.HeightAt(0f);
            foreach (float outward in new[] { 1.1f, 0.8f, 0.5f })
            {
                float r = Vector2.Dot(b - a, side) * 0.5f + outward; const float Run = 9f; var p = new List<Vector2>(); Vector2 mid = (a + b) * 0.5f;
                for (int i = 0; i < 9; i++) { float t = i / 9f; p.Add(a + dir * (Run * t) - side * (outward * Mathf.SmoothStep(0f, 1f, t))); }
                Vector2 c = mid + dir * (Run + Vector2.Dot(a - mid, dir)); for (int i = 0; i <= 14; i++) { float t = i * Mathf.PI / 14f; p.Add(c - side * (Mathf.Cos(t) * r) + dir * (Mathf.Sin(t) * r)); }
                for (int i = 8; i >= 0; i--) { float t = i / 9f; p.Add(b + dir * (Run * t) + side * (outward * Mathf.SmoothStep(0f, 1f, t))); } p[p.Count - 1] = b;
                bool ok = true; foreach (var q in p) { for (int k = 0; k < 9 && ok; k++) { float t = k * Mathf.PI / 4f; var o = k == 8 ? q : q + new Vector2(Mathf.Sin(t), Mathf.Cos(t)) * 1.1f; ok = Surface(new Vector3(o.x, y, o.y), out var hit, out _) && Mathf.Abs(hit.point.y - y) < 0.1f; } if (ok) ok = SideClearance(new Vector3(q.x, y, q.y), 1.7f, out _) >= 1.7f; if (!ok) break; }
                if (!ok) continue; l.points = p.ToArray(); l.heights = Enumerable.Repeat(y, p.Count).ToArray(); l.Prepare(); return true;
            }
            return false;
        }

        /// <summary>PROMPT_56: a sharp turn that still passes a post closer than 2 m gets more length: the road lane behind it starts a few metres later, and every connector into that lane is prolonged by the same metres.</summary>
        static int LongerTurns(LaneGraphData g)
        {
            float Room(Lane l) { float c = 2.1f; for (float s = 0f; s <= l.Length; s += 0.5f) { var q = l.PointAt(s); c = Mathf.Min(c, SideClearance(new Vector3(q.x, l.HeightAt(s), q.y), 2.1f, out _)); } return c; }
            int changed = 0; var done = new HashSet<int>();
            foreach (var turn in g.lanes)
            {
                if (!Turns(turn) || turn.next == null || turn.next.Length != 1 || Room(turn) >= 2f) continue; var road = g.lanes[turn.next[0]]; if (road.isConnector || road.Length < 25f || !done.Add(road.id)) continue;
                const int Metres = 6; var head = new Vector2[Metres]; var headH = new float[Metres]; for (int i = 0; i < Metres; i++) { head[i] = road.PointAt(i + 1f); headH[i] = road.HeightAt(i + 1f); }
                foreach (var c in g.lanes) if (c.isConnector && c.next != null && Array.IndexOf(c.next, road.id) >= 0) { int m = c.points.Length; var hs = new float[m]; for (int i = 0; i < m; i++) hs[i] = c.HeightAt(c.cum[i]); c.points = c.points.Concat(head).ToArray(); c.heights = hs.Concat(headH).ToArray(); c.Prepare(); }
                int n = Mathf.CeilToInt(road.Length - Metres) + 1; var p = new Vector2[n]; var h = new float[n]; for (int i = 0; i < n; i++) { float s = Mathf.Lerp(Metres, road.Length, i / (n - 1f)); p[i] = road.PointAt(s); h[i] = road.HeightAt(s); } p[0] = head[Metres - 1]; road.points = p; road.heights = h; road.Prepare(); changed++;
            }
            return changed;
        }

        public static void ClearLanes(StringBuilder log)
        {
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(GraphPath); g.Prepare(); Physics.SyncTransforms(); var before = TightSpots(g); int moved = 0, ends = FreeEnds(g), kerbs = 0; var kerbed = new List<int>(); foreach (var l in g.lanes) if (OffKerb(l)) { kerbs++; kerbed.Add(l.id); } int wide = g.lanes.Count(WideUTurn); foreach (var l in g.lanes) if (Turns(l) && !kerbed.Contains(l.id) && Refit(l)) moved++; int longer = LongerTurns(g);
            foreach (var l in g.lanes)
            {
                // in a turn the back of the car runs about 0.7 m inside the line, and a driver cuts the corner a little
                if (Turns(l) && !kerbed.Contains(l.id)) { if (Refit(l)) moved++; } float Want = kerbed.Contains(l.id) ? 2f : 1.6f; bool tight = false; for (float s = 0f; s <= l.Length && !tight; s += 1f) { var q = l.PointAt(s); tight = SideClearance(new Vector3(q.x, l.HeightAt(s), q.y), Want, out _) < Want; }
                if (!tight || l.Length < 4f) continue;
                int n = Mathf.Max(5, Mathf.CeilToInt(l.Length * 2f) + 1); var p = new Vector2[n]; var h = new float[n]; var home = new Vector2[n]; for (int i = 0; i < n; i++) { float s = l.Length * i / (n - 1); p[i] = home[i] = l.PointAt(s); h[i] = l.HeightAt(s); }
                for (int pass = 0; pass < 60; pass++)
                {
                    bool any = false; var push = new Vector2[n];
                    for (int i = 1; i < n - 1; i++) { float c = SideClearance(new Vector3(p[i].x, h[i], p[i].y), Want, out var away); if (c < Want) { push[i] = away * (Want - c); any = true; } }
                    if (!any) break;
                    // spread the push over the neighbours, so that the line stays round
                    for (int i = 1; i < n - 1; i++) { Vector2 sum = Vector2.zero; float w = 0f; for (int k = -8; k <= 8; k++) { int j = i + k; float f = 9 - Mathf.Abs(k); w += f; if (j > 0 && j < n - 1) sum += push[j] * f; } Vector2 q = p[i] + sum / w * 3f; Vector2 off = q - home[i]; if (off.magnitude > 2.5f) q = home[i] + off.normalized * 2.5f; p[i] = q; }
                }
                l.points = p; l.heights = h; moved++;
            }
            g.Prepare(); EditorUtility.SetDirty(g); AssetDatabase.SaveAssets(); var after = TightSpots(g);
            log.AppendLine($"CLEARANCE: {before.Count} lanes passed closer than {LaneClearance} m to a pole, sign or wall; {ends} lane ends moved with all their lanes, {moved} lanes bent, {kerbs} connectors taken off a raised kerb ({string.Join(" ", kerbed)}), {longer} road lanes start later for a wider turn, {wide} U-turns at dead ends widened; {after.Count} left"); foreach (var x in after) log.AppendLine("  " + x);
        }

        public static void Verify(StringBuilder log)
        {
            ClearLanes(log);
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(NetworkPath); var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(GraphPath); g.Prepare();
            var f = VerifyTrace(net, out int n); log.AppendLine($"TRACE: {n} samples every 5 m, {f.Count} faults");
            foreach (var x in f) log.AppendLine($"  road {x.segment} ({net.segments[x.segment].a}-{net.segments[x.segment].b}) s {x.s:0} at ({x.p.x:0.0}, {x.p.y:0.0}, {x.p.z:0.0}): {x.what}");
            var lf = VerifyLanes(g, net, out n); log.AppendLine($"LANES: {n} samples every 4 m, {lf.Count} faults");
            foreach (var x in lf) log.AppendLine($"  road {x.segment} s {x.s:0} at ({x.p.x:0.0}, {x.p.y:0.0}, {x.p.z:0.0}): {x.what}");
        }

        /// <summary>Batch: road assets, scene, verification in one start of Unity. -executeMethod RealDrive.EditorTools.MegaCityRoads.AllBatch</summary>
        public static void AllBatch()
        {
            try
            {
                Directory.CreateDirectory("Logs"); var log = new StringBuilder();
                BuildAssets(log); MegaCityBuilder.Build(); Verify(log); File.WriteAllText("Logs/p55_roads.txt", log.ToString());
                MegaCitySystems.RunAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] Mega city failed: " + e); File.WriteAllText("Logs/p55_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        /// <summary>Batch: only the road assets, their verification and stills (the scene stays as it is).</summary>
        public static void RoadsBatch()
        {
            try
            {
                var log = new StringBuilder(); BuildAssets(log); EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); Verify(log); File.WriteAllText("Logs/p55_roads.txt", log.ToString());
                MegaCitySystems.RunAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] Mega city roads failed: " + e); File.WriteAllText("Logs/p55_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }
    }
}
