using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_64: builds the light map model of the HUD map box (Resources/MapBoxModel_MegaCity.asset). Ground: the pack's own ground triangles, flat and coloured by their surface. Roads: the road network. Buildings: a height raster (1 m) of the
    /// pack's roofs, cut into connected blocks, each turned into the smallest box around it; angled blocks are split. Never writes to the city scene. Batch: -executeMethod RealDrive.EditorTools.MapBoxModelBuilder.BuildBatch
    /// </summary>
    public static class MapBoxModelBuilder
    {
        const string Resources_ = "Assets/_Project/Resources/", ShaderName = "RealDrive/MapBox"; public const float Piece = 420f, Around = 240f, MinHeight = 2.6f, MinArea = 24f;
        static readonly string[] NoBuilding = { "AirPlane", "Crane_Model", "Windmill", "WashStation_Model.fbx/Rotater", "Tree", "Palm", "DoorofRoad" };

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); } catch (Exception e) { Debug.LogError("[RealDrive] map box model failed: " + e); File.WriteAllText("Logs/p64_mapmodel.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Map/Build map box model")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return; var log = new StringBuilder(); var watch = System.Diagnostics.Stopwatch.StartNew();
            var old = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath); if (old != null) Write(MapBoxModel.ResourceName, old, new List<MegaCityBuilder.Item>(), new Vector2(-old.mapHalfSize - 150f, -old.mapHalfSize - 150f), new Vector2(old.mapHalfSize + 150f, old.mapHalfSize + 150f), log);
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); var day = MegaCityBuilder.OpenDay(OpenSceneMode.Single);
            Write(MapBoxModel.ResourceName + "_" + "MegaCity", net, MegaCityBuilder.Collect(day), MegaCityBuilder.RectMin, MegaCityBuilder.RectMax, log);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); log.AppendLine($"time {watch.Elapsed.TotalSeconds:0} s"); Directory.CreateDirectory("Logs"); File.WriteAllText("Logs/p64_mapmodel.txt", log.ToString()); Debug.Log("[RealDrive] map box model\n" + log);
        }

        // ================================================================ one city
        static void Write(string name, RoadNetworkData net, List<MegaCityBuilder.Item> items, Vector2 min, Vector2 max, StringBuilder log)
        {
            var pieces = new Dictionary<Vector2Int, MapMeshData>(); MapMeshData At(Vector2Int c) { if (!pieces.TryGetValue(c, out var d)) pieces[c] = d = new MapMeshData(); return d; } Vector2Int Cell(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / Piece), Mathf.FloorToInt(z / Piece));
            Vector2Int c0 = Cell(min.x - Around, min.y - Around), c1 = Cell(max.x + Around, max.y + Around);
            for (int z = c0.y; z <= c1.y; z++) for (int x = c0.x; x <= c1.x; x++)
                {
                    float x0 = x * Piece, z0 = z * Piece, y = MapBoxGeometry.YGrass; var m = At(new Vector2Int(x, z)); m.Flat(new Vector3(x0, y, z0), new Vector3(x0, y, z0 + Piece), new Vector3(x0 + Piece, y, z0 + Piece), Grass, 1f); m.Flat(new Vector3(x0, y, z0), new Vector3(x0 + Piece, y, z0 + Piece), new Vector3(x0 + Piece, y, z0), Grass, 1f);
                }
            var road = new RoadMask(net, min - Vector2.one * Around, max + Vector2.one * Around); int ground = items.Count > 0 ? Ground(items, road, (tri, y, col, pattern) => Clip(tri, y, col, pattern, At, c0, c1), log) : 0;

            // ---- roads: long ones are cut at the piece borders by their points, so nothing is drawn twice
            TracedLaneGraphBuilder.Trims(net, out var from, out var to); int before = Count(pieces);
            for (int i = 0; i < net.segments.Count; i++) { var line = MapBoxGeometry.RoadLine(net, i); var mid = MapBoxGeometry.At(line, Length(line) * 0.5f); MapBoxGeometry.AddRoad(At(Cell(mid.x, mid.z)), net, i, from != null && i < from.Length ? from[i] : 6f, to != null && i < to.Length ? to[i] : 6f); }
            for (int i = 0; i < net.nodes.Count; i++) MapBoxGeometry.AddNode(At(Cell(net.nodes[i].pos.x, net.nodes[i].pos.y)), net, i); int roads = Count(pieces) - before;

            // ---- buildings
            var boxes = items.Count > 0 ? new Blocks(items, road, min, max).Run(log) : new List<Block>(); before = Count(pieces); foreach (var b in boxes) AddBox(At(Cell(b.box.centre.x, b.box.centre.y)), b); int built = Count(pieces) - before;

            string path = Resources_ + name + ".asset"; var model = AssetDatabase.LoadAssetAtPath<MapBoxModel>(path); if (model == null) { model = ScriptableObject.CreateInstance<MapBoxModel>(); AssetDatabase.CreateAsset(model, path); }
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o != null && !(o is MapBoxModel)) UnityEngine.Object.DestroyImmediate(o, true);
            var shader = Shader.Find(ShaderName); if (shader == null) throw new InvalidOperationException("shader missing: " + ShaderName); var mat = new Material(shader) { name = "MapBox" }; AssetDatabase.AddObjectToAsset(mat, path); var list = new List<Mesh>(); int all = 0;
            foreach (var p in pieces.OrderBy(k => k.Key.x).ThenBy(k => k.Key.y))
            {
                var d = p.Value; if (d.t.Count == 0) continue; var mesh = new Mesh { name = $"Map_{p.Key.x}_{p.Key.y}", indexFormat = d.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; mesh.SetVertices(d.v); mesh.SetColors(d.c); mesh.SetUVs(0, d.uv); mesh.SetTriangles(d.t, 0, true); mesh.Optimize(); mesh.UploadMeshData(false);
                all += d.t.Count / 3; AssetDatabase.AddObjectToAsset(mesh, path); list.Add(mesh);
            }
            foreach (var mesh in list) { var so = new SerializedObject(mesh); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            model.pieces = list.ToArray(); model.material = mat; model.boxes = boxes.Select(b => b.box).ToArray(); model.triangles = all; model.networkHash = Hash(net); EditorUtility.SetDirty(model); AssetDatabase.SaveAssets();
            log.AppendLine($"{path}: {list.Count} pieces, {all} triangles (ground {ground}, roads {roads}, {boxes.Count} building boxes {built}), {new FileInfo(path).Length / 1024} KB");
        }
        static int Count(Dictionary<Vector2Int, MapMeshData> p) => p.Values.Sum(d => d.t.Count) / 3;
        static float Length(List<Vector3> l) { float s = 0f; for (int i = 1; i < l.Count; i++) s += new Vector2(l[i].x - l[i - 1].x, l[i].z - l[i - 1].z).magnitude; return s; }
        public static int Hash(RoadNetworkData net) { unchecked { int h = 17; foreach (var s in net.segments) { h = h * 31 + s.a; h = h * 31 + s.b; h = h * 31 + Mathf.RoundToInt(s.width * 10f); if (s.line != null) foreach (var p in s.line) { h = h * 31 + Mathf.RoundToInt(p.x * 10f); h = h * 31 + Mathf.RoundToInt(p.z * 10f); } } return h; } }

        // ================================================================ ground
        static readonly Color32 Grass = new Color32(86, 128, 68, 255), Water = new Color32(84, 158, 204, 255), Sand = new Color32(226, 208, 152, 255), Yard = new Color32(176, 179, 182, 255), Paved = new Color32(168, 172, 177, 255), Path = new Color32(182, 186, 194, 255), Lot = new Color32(138, 143, 153, 255), Sport = new Color32(186, 108, 92, 255);

        static int Ground(List<MegaCityBuilder.Item> items, RoadMask road, Action<Vector3[], float, Color32, float> add, StringBuilder log)
        {
            var ocean = items.Where(i => i.model.StartsWith("Ocean")).Select(i => i.r.bounds).ToArray(); int n = 0; var stats = new Dictionary<string, (int count, float area)>();
            foreach (var b in ocean) { Vector3 p = new Vector3(b.min.x, 0, b.min.z), q = new Vector3(b.min.x, 0, b.max.z), r = new Vector3(b.max.x, 0, b.max.z), s = new Vector3(b.max.x, 0, b.min.z); add(new[] { p, q, r }, MapBoxGeometry.YWater, Water, 0f); add(new[] { p, r, s }, MapBoxGeometry.YWater, Water, 0f); n += 2; }
            foreach (var it in items)
            {
                if (it.model.StartsWith("Ocean") || it.model.StartsWith("BGAlpha")) continue; var (v, _, _, tris) = CityMeshBaker<int>.Read(it.mesh); var src = it.r.sharedMaterials;
                for (int s = 0; s < tris.Length && s < src.Length; s++)
                {
                    string mat = src[s].name; var layer = MegaCityBuilder.LayerOf(it.model, mat); if (layer == CityLayer.Prop || layer == CityLayer.Tree || layer == CityLayer.Backdrop || mat.StartsWith("Walls") && !it.model.StartsWith("Beach")) continue;
                    if (!Surface(it.model, mat, layer, out float y, out var col)) continue; bool grass = col.Equals(Grass);
                    for (int i = 0; i + 2 < tris[s].Length; i += 3)
                    {
                        Vector3 a = it.m.MultiplyPoint3x4(v[tris[s][i]]), b = it.m.MultiplyPoint3x4(v[tris[s][i + 1]]), c = it.m.MultiplyPoint3x4(v[tris[s][i + 2]]); var up = Vector3.Cross(b - a, c - a); float area = up.magnitude * 0.5f; if (area < 1.5f || Mathf.Abs(up.y) < up.magnitude * 0.7f) continue;
                        float top = Mathf.Max(a.y, Mathf.Max(b.y, c.y)); if (layer == CityLayer.Building && (top > 1.2f || area < 12f)) continue; if (layer != CityLayer.Building && (top > 5f || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < -1.2f)) continue;
                        if (grass && !ocean.Any(o => Mathf.Max(a.x, Mathf.Max(b.x, c.x)) > o.min.x && Mathf.Min(a.x, Mathf.Min(b.x, c.x)) < o.max.x && Mathf.Min(a.z, Mathf.Min(b.z, c.z)) < o.max.z)) continue;   // the grass plate already lies there
                        if (!grass && road.Covers(a, 1f) && road.Covers(b, 1f) && road.Covers(c, 1f) && road.Covers((a + b + c) / 3f, 1f)) continue;
                        add(new[] { a, b, c }, y, col, grass ? 1f : 0.12f); n++; stats.TryGetValue(it.model + "/" + mat, out var st); stats[it.model + "/" + mat] = (st.count + 1, st.area + area);
                    }
                }
            }
            foreach (var k in stats.OrderByDescending(x => x.Value.area)) log.AppendLine($"  ground {k.Key}: {k.Value.count} triangles, {k.Value.area:0} m2"); return n;
        }

        static bool Surface(string model, string mat, CityLayer layer, out float y, out Color32 col)
        {
            y = MapBoxGeometry.YPaved; col = Paved;
            if (model.StartsWith("BasketBall_Ground_Model")) { y = MapBoxGeometry.YSport; col = Sport; return true; }
            if (mat.StartsWith("Beach")) { y = MapBoxGeometry.YSand; col = Sand; return true; }
            if (mat.StartsWith("Grass") || mat.StartsWith("Station_Terrain")) { y = MapBoxGeometry.YLand; col = Grass; return true; }
            if (mat.StartsWith("Ground0")) { y = MapBoxGeometry.YSand; col = Yard; return true; }   // grey paving in the city, not earth
            if (mat.StartsWith("FootPath")) { col = Path; return true; }
            if (layer == CityLayer.Road) { y = MapBoxGeometry.YAsphalt; col = Lot; return true; }
            return true;
        }

        /// <summary>Cuts a ground triangle at the borders of the map pieces.</summary>
        static void Clip(Vector3[] tri, float y, Color32 col, float pattern, Func<Vector2Int, MapMeshData> at, Vector2Int c0, Vector2Int c1)
        {
            int x0 = Mathf.Max(c0.x, Mathf.FloorToInt(tri.Min(p => p.x) / Piece)), x1 = Mathf.Min(c1.x, Mathf.FloorToInt(tri.Max(p => p.x) / Piece)), z0 = Mathf.Max(c0.y, Mathf.FloorToInt(tri.Min(p => p.z) / Piece)), z1 = Mathf.Min(c1.y, Mathf.FloorToInt(tri.Max(p => p.z) / Piece));
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    var p = new List<Vector3>(tri); if (x0 != x1 || tri.Min(q => q.x) < x0 * Piece || tri.Max(q => q.x) > (x1 + 1) * Piece) { p = Half(p, q => q.x - x * Piece); p = Half(p, q => (x + 1) * Piece - q.x); } if (z0 != z1 || tri.Min(q => q.z) < z0 * Piece || tri.Max(q => q.z) > (z1 + 1) * Piece) { p = Half(p, q => q.z - z * Piece); p = Half(p, q => (z + 1) * Piece - q.z); }
                    for (int i = 1; i + 1 < p.Count; i++) at(new Vector2Int(x, z)).Flat(new Vector3(p[0].x, y, p[0].z), new Vector3(p[i].x, y, p[i].z), new Vector3(p[i + 1].x, y, p[i + 1].z), col, pattern);
                }
        }
        static List<Vector3> Half(List<Vector3> p, Func<Vector3, float> side)
        {
            var r = new List<Vector3>(); for (int i = 0; i < p.Count; i++) { Vector3 a = p[i], b = p[(i + 1) % p.Count]; float da = side(a), db = side(b); if (da >= 0f) r.Add(a); if (da >= 0f != db >= 0f) r.Add(Vector3.Lerp(a, b, da / (da - db))); } return r;
        }

        /// <summary>Distance from every square metre to the edge of the nearest road (m, negative on the road), up to 6 m.</summary>
        public sealed class RoadMask
        {
            readonly float[] _d; readonly int _w, _h; readonly Vector2 _min; const float Far = 6f;
            public RoadMask(RoadNetworkData net, Vector2 min, Vector2 max)
            {
                _min = min; _w = Mathf.CeilToInt(max.x - min.x) + 1; _h = Mathf.CeilToInt(max.y - min.y) + 1; _d = new float[_w * _h]; for (int i = 0; i < _d.Length; i++) _d[i] = Far;
                for (int s = 0; s < net.segments.Count; s++)
                {
                    float half = net.WidthOf(s) * 0.5f; var line = MapBoxGeometry.RoadLine(net, s, 0.05f);
                    for (int k = 0; k + 1 < line.Count; k++)
                    {
                        Vector2 a = new Vector2(line[k].x, line[k].z), b = new Vector2(line[k + 1].x, line[k + 1].z), ab = b - a; float l2 = Mathf.Max(1e-6f, ab.sqrMagnitude), r = half + Far; int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r - min.x)), x1 = Mathf.Min(_w - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r - min.x)), y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r - min.y)), y1 = Mathf.Min(_h - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r - min.y));
                        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { var p = new Vector2(min.x + x, min.y + y); float d = (p - (a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2))).magnitude - half; int i = y * _w + x; if (d < _d[i]) _d[i] = d; }
                    }
                }
            }
            public float Distance(float x, float z) { int i = Mathf.RoundToInt(x - _min.x), k = Mathf.RoundToInt(z - _min.y); return i < 0 || k < 0 || i >= _w || k >= _h ? Far : _d[k * _w + i]; }
            public bool Covers(Vector3 p, float beyond) => Distance(p.x, p.z) < beyond;
        }

        // ================================================================ buildings
        sealed class Block { public MapBoxModel.Box box; public Color32 roof, wall; }

        sealed class Blocks
        {
            readonly List<MegaCityBuilder.Item> _items; readonly RoadMask _road; readonly Vector2 _min; readonly int _w, _h; readonly float[] _top; readonly short[] _id; readonly List<Block> _out = new List<Block>(); int _dropped;
            public Blocks(List<MegaCityBuilder.Item> items, RoadMask road, Vector2 min, Vector2 max) { _items = items; _road = road; _min = min - Vector2.one * 100f; _w = Mathf.CeilToInt(max.x - min.x) + 200; _h = Mathf.CeilToInt(max.y - min.y) + 200; _top = new float[_w * _h]; _id = new short[_w * _h]; }

            public List<Block> Run(StringBuilder log)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    var it = _items[i]; if (NoBuilding.Any(n => it.model.StartsWith(n) || (it.model + "/" + it.mesh.name).StartsWith(n))) continue; var (v, _, _, tris) = CityMeshBaker<int>.Read(it.mesh); var src = it.r.sharedMaterials;
                    for (int s = 0; s < tris.Length && s < src.Length; s++) { if (src[s].name.StartsWith("Walls") || MegaCityBuilder.LayerOf(it.model, src[s].name) != CityLayer.Building) continue; for (int t = 0; t + 2 < tris[s].Length; t += 3) Raster(it.m.MultiplyPoint3x4(v[tris[s][t]]), it.m.MultiplyPoint3x4(v[tris[s][t + 1]]), it.m.MultiplyPoint3x4(v[tris[s][t + 2]]), (short)(i + 1)); }
                }
                var stack = new Stack<int>(); var seen = new bool[_id.Length]; var region = new List<int>();
                for (int i = 0; i < _id.Length; i++)
                {
                    if (_id[i] == 0 || seen[i]) continue; region.Clear(); stack.Push(i); seen[i] = true;
                    while (stack.Count > 0)
                    {
                        int c = stack.Pop(); region.Add(c); int x = c % _w, y = c / _w;
                        void Go(int nx, int ny) { if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) return; int n = ny * _w + nx; if (seen[n] || _id[n] != _id[i] || Mathf.Abs(_top[n] - _top[c]) > 5f) return; seen[n] = true; stack.Push(n); } Go(x + 1, y); Go(x - 1, y); Go(x, y + 1); Go(x, y - 1);
                    }
                    if (region.Count >= MinArea) Fit(new List<int>(region), _items[_id[i] - 1], 0);
                }
                // a box that lies completely in a higher one is not seen
                for (int i = _out.Count - 1; i >= 0; i--) for (int k = 0; k < _out.Count; k++) if (k != i && _out[k].box.height >= _out[i].box.height && Corners(_out[i].box, 0f).All(p => Inside(_out[k].box, p))) { _out.RemoveAt(i); break; }
                log.AppendLine($"  buildings: {_out.Count} boxes, {_dropped} pieces left out (too small, or on a road)"); return _out;
            }

            void Raster(Vector3 a, Vector3 b, Vector3 c, short id)
            {
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < MinHeight) return; float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(den) < 0.02f) return;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - _min.x)), x1 = Mathf.Min(_w - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - _min.x)), y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - _min.y)), y1 = Mathf.Min(_h - 1, Mathf.CeilToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - _min.y));
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        float px = _min.x + x + 0.5f, pz = _min.y + y + 0.5f, u = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / den, w = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / den, r = 1f - u - w; if (u < 0f || w < 0f || r < 0f) continue;
                        float h = u * a.y + w * b.y + r * c.y; int i = y * _w + x; if (h < MinHeight || h <= _top[i] || _road.Distance(px, pz) < 1f) continue; _top[i] = h; _id[i] = id;
                    }
            }

            void Fit(List<int> cells, MegaCityBuilder.Item it, int depth)
            {
                if (cells.Count < MinArea) { _dropped++; return; } var pts = new Vector2[cells.Count]; for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(_min.x + cells[i] % _w + 0.5f, _min.y + cells[i] / _w + 0.5f);
                float best = float.MaxValue, yaw = 0f; Vector2 centre = default, half = default;
                for (float d = 0f; d < 90f; d += 2f)
                {
                    float r = d * Mathf.Deg2Rad; Vector2 ax = new Vector2(Mathf.Cos(r), -Mathf.Sin(r)), az = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), lo = Vector2.one * 1e9f, hi = -lo; foreach (var p in pts) { var q = new Vector2(Vector2.Dot(p, ax), Vector2.Dot(p, az)); lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                    float grow = 0.5f / Mathf.Max(Mathf.Abs(Mathf.Cos(r)), Mathf.Abs(Mathf.Sin(r))); lo -= Vector2.one * grow; hi += Vector2.one * grow; float area = (hi.x - lo.x) * (hi.y - lo.y); if (area >= best * 0.995f) continue; best = area; yaw = d; half = (hi - lo) * 0.5f; var m = (lo + hi) * 0.5f; centre = ax * m.x + az * m.y;
                }
                var h = cells.Select(c => _top[c]).OrderBy(x => x).ToArray(); var box = new MapBoxModel.Box { centre = centre, half = half, yaw = yaw, height = Rough(h[Mathf.Min(h.Length - 1, (int)(h.Length * 0.85f))]) };
                bool full = cells.Count / best > 0.76f, onRoad = OnRoad(box);
                if (!onRoad && (full || depth >= 5 || cells.Count < 90)) { if (cells.Count / best > 0.4f) Emit(box, it); else _dropped++; return; }
                if (depth >= 7) { _dropped++; return; }
                float rad = yaw * Mathf.Deg2Rad; Vector2 along = half.x > half.y ? new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad)) : new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)); float cut = Vector2.Dot(centre, along); var one = new List<int>(); var two = new List<int>(); for (int i = 0; i < cells.Count; i++) (Vector2.Dot(pts[i], along) < cut ? one : two).Add(cells[i]);
                if (one.Count == 0 || two.Count == 0) { _dropped++; return; } Fit(one, it, depth + 1); Fit(two, it, depth + 1);
            }
            /// <summary>Real height up to 9 m, higher parts strongly shortened: a tower must not hide the street behind it on the small map.</summary>
            static float Rough(float h) => h <= 9f ? h : 9f + (h - 9f) * 0.09f;
            bool OnRoad(MapBoxModel.Box b) { for (float u = -1f; u <= 1f; u += 0.1f) for (float w = -1f; w <= 1f; w += 0.1f) { var p = Point(b, u * b.half.x, w * b.half.y); if (_road.Distance(p.x, p.y) < 0.8f) return true; } return false; }

            static readonly Color32[] Roofs = { new Color32(233, 238, 250, 255), new Color32(214, 222, 236, 255), new Color32(240, 228, 206, 255), new Color32(222, 196, 184, 255), new Color32(196, 212, 226, 255), new Color32(236, 236, 236, 255), new Color32(214, 206, 226, 255), new Color32(208, 224, 208, 255) };
            void Emit(MapBoxModel.Box b, MegaCityBuilder.Item it) { int k = 0; foreach (char c in it.model) k = (k * 31 + c) & 0xffff; var roof = Roofs[k % Roofs.Length]; Color w = roof; _out.Add(new Block { box = b, roof = roof, wall = new Color(w.r * 0.78f, w.g * 0.78f, w.b * 0.82f, 1f) }); }
        }

        static Vector2 Point(MapBoxModel.Box b, float x, float z) { float r = b.yaw * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); return b.centre + new Vector2(c, -s) * x + new Vector2(s, c) * z; }
        /// <summary>The four corners of a box, `grow` metres outside.</summary>
        public static Vector2[] Corners(MapBoxModel.Box b, float grow) => new[] { Point(b, -b.half.x - grow, -b.half.y - grow), Point(b, -b.half.x - grow, b.half.y + grow), Point(b, b.half.x + grow, b.half.y + grow), Point(b, b.half.x + grow, -b.half.y - grow) };
        static bool Inside(MapBoxModel.Box b, Vector2 p) { float r = b.yaw * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); var d = p - b.centre; return Mathf.Abs(d.x * c - d.y * s) <= b.half.x + 0.05f && Mathf.Abs(d.x * s + d.y * c) <= b.half.y + 0.05f; }

        static void AddBox(MapMeshData m, Block b)
        {
            var c = Corners(b.box, 0f); Vector3 Low(int i) => new Vector3(c[i].x, 0f, c[i].y); Vector3 High(int i) => new Vector3(c[i].x, b.box.height, c[i].y); m.Quad(High(0), High(1), High(2), High(3), b.roof);
            for (int i = 0; i < 4; i++) { int k = (i + 1) % 4; var side = c[k] - c[i]; var n = new Vector2(-side.y, side.x).normalized; float light = 0.86f + 0.14f * Vector2.Dot(n, new Vector2(0.6f, 0.8f)); Color w = b.wall; m.Quad(Low(k), High(k), High(i), Low(i), new Color(w.r * light, w.g * light, w.b * light, 1f)); }
        }
    }
}