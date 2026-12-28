using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_79 / 80: every PLAYER car lights the source model's own lenses (same shape, place and texture) and shows the model's own interior and steering wheel.
    /// A lamp the model does not have is cut out of its own head or tail lens. Traffic prefabs and far LOD are not touched. Edits the existing prefab in place
    /// (doors and shadow proxy stay); PlayerCarBuilder calls Apply on a rebuild. Batch: -executeMethod RealDrive.EditorTools.OriginalCarParts.RunAll
    /// </summary>
    public static class OriginalCarParts
    {
        const string MaterialDir = "Assets/_Project/Materials/Vehicle", MapDir = "Assets/_Project/Art/Generated/LampMaps";
        public const string ReportPath = "Logs/p80/parts.txt";
        /// <summary>The interior is lit to about this mean brightness (dark atlases are lifted, light ones toned down), a third of it self-lit so dials and seats read in shadow.</summary>
        const float InsideTarget = 0.4f, InsideGlow = 0.35f;

        enum Kind { Other, Head, Tail, Reverse, Left, Right, Cover, Inside, Wheel }
        const int Lamps = 5;   // Head..Right
        static readonly string[] Names = { "Lamp_Head", "Lamp_Tail", "Lamp_Reverse", "Lamp_Left", "Lamp_Right" };

        struct Tri { public Vector3 a, b, c, na, nb, nc; public Vector2 ua, ub, uc; public string tex; public Vector3 Mid => (a + b + c) / 3f; }

        public static void RunAll()
        {
            var sb = new StringBuilder();
            foreach (var spec in PlayerCarBuilder.CatalogSpecs()) Run(spec.id, sb);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, sb.ToString());
        }

        public static void Run(string id, StringBuilder log = null)
        {
            string path = $"{PlayerCarBuilder.OutDir}/{id}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try { Apply(root, id, log); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Kind Classify(TrafficCarBuilder.Piece p)
        {
            string n = p.node, m = p.material.ToLowerInvariant();
            bool Has(string k) => n.Contains(k);
            if (Has("steer")) return Kind.Wheel;
            if (Has("interior") || Has("seat") || Has("dash")) return Kind.Inside;
            if (Has("lightbar") || Has("foglight")) return Kind.Other;
            bool lampName = Has("headlight") || Has("taillight") || Has("rearlight") || Has("brakelight") || Has("stoplight") || Has("backlight") || Has("blinker") || Has("reverse");
            if (!lampName) return Kind.Other;
            if (m.Contains("transperent")) return Kind.Cover;
            if (Has("blinker")) return Kind.Left;   // sides are split by position below
            if (Has("reverse")) return Kind.Reverse;
            if (Has("brakelight") || Has("stoplight") || Has("backlight") || Has("taillight") || Has("rearlight")) return Kind.Tail;
            return Has("inner") || Has("panel") || Has("trim") || Has("cover") ? Kind.Other : Kind.Head;
        }

        public static void Apply(GameObject root, string id, StringBuilder log = null)
        {
            var model = root.transform.Find("Model");
            var lights = root.GetComponent<VehicleLights>();
            var pieces = TrafficCarBuilder.SourcePieces(id);
            var lamps = new List<Tri>[Lamps]; for (int i = 0; i < Lamps; i++) lamps[i] = new List<Tri>();
            var covers = new List<Tri>(); var inside = new List<Tri>(); var wheel = new List<Tri>();
            var moved = new List<Tri>(); var notes = new List<string>();

            foreach (var p in pieces)
            {
                var kind = Classify(p);
                if (kind == Kind.Other) continue;
                bool interior = kind == Kind.Inside || kind == Kind.Wheel;
                string material = interior && p.material.StartsWith("UCB_Interior_Trim") ? "UCB_Interiors_1" : p.material;   // that name has no file anywhere; its UVs fit this atlas
                if (kind == Kind.Cover) material = material.Replace("_Transperent", "");
                string tex = TrafficCarBuilder.DiffuseFile(id, material);
                if (interior && material != p.material && tex != null) tex += Borrowed;
                if (tex == null) { notes.Add($"no texture for {p.node} ({p.material}), left as it was"); continue; }
                var tris = Triangles(p.mesh, tex);
                moved.AddRange(tris);
                foreach (var t in tris)
                {
                    if (kind == Kind.Cover) covers.Add(t);
                    else if (kind == Kind.Inside) inside.Add(t);
                    else if (kind == Kind.Wheel) wheel.Add(t);
                    else if (kind == Kind.Left) lamps[(t.Mid.x < 0f ? (int)Kind.Left : (int)Kind.Right) - 1].Add(t);
                    else lamps[(int)kind - 1].Add(t);
                }
            }
            var head = lamps[0]; var tail = lamps[1]; var reverse = lamps[2];
            if (head.Count == 0) notes.Add("NO head lens");
            if (tail.Count == 0) notes.Add("NO tail lens");

            // lamps the model does not have: an area of its own lens (reverse first, from the inner end; indicators from the outer end)
            if (reverse.Count == 0 && tail.Count > 0) { notes.Add("reverse = inner part of the tail lens"); Carve(tail, reverse, reverse, 0.34f, true); }
            foreach (var (front, from) in new[] { (true, head), (false, tail) })
            {
                if (lamps[3].Concat(lamps[4]).Any(t => t.Mid.z > 0f == front) || from.Count == 0) continue;
                notes.Add($"{(front ? "front" : "rear")} indicators = outer end of the {(front ? "head" : "tail")} lens");
                Carve(from, lamps[3], lamps[4], 0.3f, false);
            }

            // each piece of clear cover lights with the lamp right under it
            var coverOf = new List<Tri>[Lamps]; for (int i = 0; i < Lamps; i++) coverOf[i] = new List<Tri>();
            var coverRest = new List<Tri>();
            foreach (var t in covers.SelectMany(c => Subdivide(c, 0.018f, 0)))
            {
                var mid = t.Mid; int best = -1; float near = 0.13f * 0.13f;
                for (int i = 0; i < Lamps; i++)
                    foreach (var l in lamps[i]) { if (l.Mid.z > 0f != mid.z > 0f) continue; float d = (mid - Closest(mid, l)).sqrMagnitude; if (d < near) { near = d; best = i; } }
                if (best < 0) coverRest.Add(t); else coverOf[best].Add(t);
            }

            // old lamp objects and placeholders go; the merged meshes lose the triangles that are now separate
            foreach (var t in model.Cast<Transform>().ToList())
                if (t.name == "HeadLights" || t.name == "BrakeLights" || t.name.StartsWith("PLACEHOLDER") || t.name.StartsWith("Lamp_") || t.name == "LensCovers" || t.name == "SteeringWheel" || t.name == "Cabin")
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
            var keys = new HashSet<(Vector3Int, Vector3Int, Vector3Int)>(moved.Select(t => Key(t.a, t.b, t.c)));
            foreach (var part in new[] { "Paint", "Body", "Glass", "Inside" })
            {
                var t = model.Find(part); if (t == null) continue;
                var source = AssetDatabase.LoadAssetAtPath<Mesh>($"{TrafficCarBuilder.MeshDir}/{id}_{part}.asset");
                if (source == null) continue;
                Strip(t.GetComponent<MeshFilter>(), source, keys, id, part);
            }

            // the lamps
            var groups = new Renderer[Lamps];
            for (int i = 0; i < Lamps; i++)
                groups[i] = Build(model, id, Names[i], lamps[i].Concat(coverOf[i]).ToList(), lamps[i].Count, tex => LampMaterial(tex, false), tex => LampMaterial(tex, true), false);
            if (coverRest.Count > 0) Build(model, id, "LensCovers", coverRest, 0, null, tex => LampMaterial(tex, true), false);
            // interior and wheel with their own texture
            if (inside.Count > 0) Build(model, id, "Cabin", inside, inside.Count, InsideMaterial, null, false);
            var spin = root.GetComponent<SteeringWheelSpin>();
            if (wheel.Count > 0)
            {
                var b = new Bounds(wheel[0].a, Vector3.zero); foreach (var t in wheel) { b.Encapsulate(t.a); b.Encapsulate(t.b); b.Encapsulate(t.c); }
                var centre = b.center;
                var shifted = wheel.Select(t => { var s = t; s.a -= centre; s.b -= centre; s.c -= centre; return s; }).ToList();
                var r = Build(model, id, "SteeringWheel", shifted, shifted.Count, InsideMaterial, null, false);
                r.transform.localPosition = centre;
                if (spin == null) spin = root.AddComponent<SteeringWheelSpin>();
                spin.Configure(r.transform, Column(shifted));
            }
            else
            {
                if (spin != null) UnityEngine.Object.DestroyImmediate(spin);
                notes.Add("the model has no steering wheel");
            }
            if (inside.Count == 0) notes.Add("the model has no interior");

            var spots = lights.Headlights.lights;
            LightGroup Group(Renderer r) => new LightGroup { renderers = r != null ? new[] { r } : new Renderer[0], emissive = true, emissionOff = Color.black };
            var headGroup = Group(groups[0]); headGroup.lights = spots;
            lights.Configure(headGroup, Group(groups[1]), Group(groups[2]), Group(groups[3]), Group(groups[4]));
            lights.UseOwnLenses(); lights.ApplyLook();
            EditorUtility.SetDirty(lights);

            var info = root.GetComponent<PlayerCarInfo>();
            int draws = 0, triangles = 0;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true).Concat(root.transform.Find("Wheels").GetComponentsInChildren<MeshFilter>(true)))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                draws += mf.sharedMesh.subMeshCount;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) triangles += (int)mf.sharedMesh.GetIndexCount(s) / 3;
            }
            info.drawCalls = draws; info.triangles = triangles;
            log?.AppendLine($"{id}: head {lamps[0].Count} tail {lamps[1].Count} reverse {lamps[2].Count} left {lamps[3].Count} right {lamps[4].Count} cover {covers.Count} interior {inside.Count} wheel {wheel.Count}; {draws} draws, {triangles} tris; {string.Join("; ", notes)}");
        }

        // ------------------------------------------------------------------ geometry

        static List<Tri> Triangles(MeshBucket m, string tex)
        {
            var list = new List<Tri>(); var v = m.Vertices; var n = m.Normals; var u = m.Uvs; var x = m.Indices;
            for (int i = 0; i + 2 < x.Count; i += 3)
            {
                int a = x[i], b = x[i + 1], c = x[i + 2];
                list.Add(new Tri { a = v[a], b = v[b], c = v[c], na = n[a], nb = n[b], nc = n[c], ua = u[a], ub = u[b], uc = u[c], tex = tex });
            }
            return list;
        }

        /// <summary>Moves the inner or outer `share` of each side of a lens into left / right, cutting triangles on the line, so both parts together are the old lens.</summary>
        static void Carve(List<Tri> lens, List<Tri> left, List<Tri> right, float share, bool inner)
        {
            var keep = new List<Tri>();
            foreach (float side in new[] { -1f, 1f })
            {
                var mine = new List<Tri>();
                foreach (var t in lens) Cut(t, p => p.x * side, 0f, mine, null);
                if (mine.Count == 0) continue;
                float min = mine.Min(t => Mathf.Max(0f, Mathf.Min(t.a.x * side, Mathf.Min(t.b.x * side, t.c.x * side)))), max = mine.Max(t => Mathf.Max(t.a.x * side, Mathf.Max(t.b.x * side, t.c.x * side)));
                float cut = inner ? min + share * (max - min) : max - share * (max - min);
                var high = new List<Tri>(); var low = new List<Tri>();
                foreach (var t in mine) Cut(t, p => p.x * side, cut, high, low);
                (side < 0f ? left : right).AddRange(inner ? low : high);
                keep.AddRange(inner ? high : low);
            }
            lens.Clear(); lens.AddRange(keep);
        }

        /// <summary>Splits a triangle by f(p) = at; pieces with f above go to `above`, the rest to `below` (either may be null).</summary>
        static void Cut(Tri t, Func<Vector3, float> f, float at, List<Tri> above, List<Tri> below)
        {
            var p = new[] { (t.a, t.na, t.ua), (t.b, t.nb, t.ub), (t.c, t.nc, t.uc) };
            foreach (var (keepAbove, list) in new[] { (true, above), (false, below) })
            {
                if (list == null) continue;
                var poly = new List<(Vector3 v, Vector3 n, Vector2 u)>();
                for (int i = 0; i < 3; i++)
                {
                    var a = p[i]; var b = p[(i + 1) % 3];
                    float da = f(a.Item1) - at, db = f(b.Item1) - at;
                    bool ina = keepAbove ? da >= 0f : da <= 0f, inb = keepAbove ? db >= 0f : db <= 0f;
                    if (ina) poly.Add(a);
                    if (ina != inb) { float k = da / (da - db); poly.Add((Vector3.Lerp(a.Item1, b.Item1, k), Vector3.Slerp(a.Item2, b.Item2, k), Vector2.Lerp(a.Item3, b.Item3, k))); }
                }
                for (int i = 1; i + 1 < poly.Count; i++)
                {
                    if (Vector3.Cross(poly[i].v - poly[0].v, poly[i + 1].v - poly[0].v).sqrMagnitude < 1e-12f) continue;
                    list.Add(new Tri { a = poly[0].v, na = poly[0].n, ua = poly[0].u, b = poly[i].v, nb = poly[i].n, ub = poly[i].u, c = poly[i + 1].v, nc = poly[i + 1].n, uc = poly[i + 1].u, tex = t.tex });
                }
            }
        }

        static IEnumerable<Tri> Subdivide(Tri t, float edge, int depth)
        {
            float ab = (t.a - t.b).magnitude, bc = (t.b - t.c).magnitude, ca = (t.c - t.a).magnitude;
            if (depth >= 10 || Mathf.Max(ab, Mathf.Max(bc, ca)) <= edge) { yield return t; yield break; }
            // halve the longest edge
            var x = t; var y = t;
            if (ab >= bc && ab >= ca) { var m = (t.a + t.b) * 0.5f; var n = (t.na + t.nb).normalized; var u = (t.ua + t.ub) * 0.5f; x.b = m; x.nb = n; x.ub = u; y.a = m; y.na = n; y.ua = u; }
            else if (bc >= ca) { var m = (t.b + t.c) * 0.5f; var n = (t.nb + t.nc).normalized; var u = (t.ub + t.uc) * 0.5f; x.c = m; x.nc = n; x.uc = u; y.b = m; y.nb = n; y.ub = u; }
            else { var m = (t.c + t.a) * 0.5f; var n = (t.nc + t.na).normalized; var u = (t.uc + t.ua) * 0.5f; x.a = m; x.na = n; x.ua = u; y.c = m; y.nc = n; y.uc = u; }
            foreach (var s in Subdivide(x, edge, depth + 1)) yield return s;
            foreach (var s in Subdivide(y, edge, depth + 1)) yield return s;
        }

        static Vector3 Closest(Vector3 p, Tri t)
        {
            var cross = Vector3.Cross(t.b - t.a, t.c - t.a);
            var normal = cross.sqrMagnitude > 1e-12f ? cross.normalized : Vector3.zero;
            var q = p - normal * Vector3.Dot(p - t.a, normal);
            bool Inside(Vector3 a, Vector3 b) => Vector3.Dot(Vector3.Cross(b - a, q - a), normal) >= 0f;
            if (normal != Vector3.zero && Inside(t.a, t.b) && Inside(t.b, t.c) && Inside(t.c, t.a)) return q;
            Vector3 Segment(Vector3 a, Vector3 b) => a + (b - a) * Mathf.Clamp01(Vector3.Dot(p - a, b - a) / Mathf.Max(1e-9f, (b - a).sqrMagnitude));
            Vector3 x = Segment(t.a, t.b), y = Segment(t.b, t.c), z = Segment(t.c, t.a);
            var best = (p - x).sqrMagnitude < (p - y).sqrMagnitude ? x : y;
            return (p - best).sqrMagnitude < (p - z).sqrMagnitude ? best : z;
        }

        /// <summary>The column: the direction in the y-z plane along which the wheel is thinnest, pointing forwards.</summary>
        static Vector3 Column(List<Tri> wheel)
        {
            var points = wheel.SelectMany(t => new[] { t.a, t.b, t.c }).ToList();
            var best = Vector3.forward; float thin = float.MaxValue;
            for (int deg = -60; deg <= 60; deg++)
            {
                var d = new Vector3(0f, Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));
                float mean = points.Average(p => Vector3.Dot(p, d)), spread = points.Sum(p => { float e = Vector3.Dot(p, d) - mean; return e * e; });
                if (spread < thin) { thin = spread; best = d; }
            }
            return best;
        }

        static (Vector3Int, Vector3Int, Vector3Int) Key(Vector3 a, Vector3 b, Vector3 c)
        {
            var k = new[] { Vector3Int.RoundToInt(a * 2000f), Vector3Int.RoundToInt(b * 2000f), Vector3Int.RoundToInt(c * 2000f) };
            Array.Sort(k, (p, q) => p.x != q.x ? p.x - q.x : p.y != q.y ? p.y - q.y : p.z - q.z);
            return (k[0], k[1], k[2]);
        }

        static void Strip(MeshFilter filter, Mesh source, HashSet<(Vector3Int, Vector3Int, Vector3Int)> keys, string id, string part)
        {
            var mesh = UnityEngine.Object.Instantiate(source); mesh.name = $"{id}_Player_{part}";
            var verts = mesh.vertices; int removed = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s); var kept = new List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    if (keys.Contains(Key(verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]]))) { removed++; continue; }
                    kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
                }
                mesh.SetTriangles(kept, s, false);
            }
            if (removed == 0) { filter.sharedMesh = source; UnityEngine.Object.DestroyImmediate(mesh); return; }
            // a sub-mesh with nothing left goes, with its material, so it costs no draw call
            var renderer = filter.GetComponent<MeshRenderer>(); var mats = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrafficCarBuilder.PrefabDir}/{id}.prefab").transform.Find(part).GetComponent<MeshRenderer>().sharedMaterials;
            var full = new List<int[]>(); var used = new List<Material>();
            for (int s = 0; s < mesh.subMeshCount; s++) if (mesh.GetIndexCount(s) > 0) { full.Add(mesh.GetTriangles(s)); used.Add(mats[s]); }
            if (full.Count == 0) { UnityEngine.Object.DestroyImmediate(filter.gameObject); UnityEngine.Object.DestroyImmediate(mesh); return; }
            mesh.subMeshCount = full.Count; for (int s = 0; s < full.Count; s++) mesh.SetTriangles(full[s], s, false);
            renderer.sharedMaterials = used.ToArray();
            filter.sharedMesh = Save(mesh, $"{id}_Player_{part}");
        }

        /// <summary>One object with one sub-mesh per texture: first the opaque pieces (the first `solid` triangles), then the see-through cover pieces.</summary>
        static Renderer Build(Transform parent, string id, string name, List<Tri> tris, int solid, Func<string, Material> opaque, Func<string, Material> clear, bool shadows)
        {
            if (tris.Count == 0) return null;
            var verts = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>();
            var subs = new List<List<int>>(); var mats = new List<Material>(); var index = new Dictionary<(string, bool), int>();
            for (int i = 0; i < tris.Count; i++)
            {
                var t = tris[i]; var key = (t.tex, i >= solid);
                if (!index.TryGetValue(key, out int s)) { s = index[key] = subs.Count; subs.Add(new List<int>()); mats.Add(key.Item2 ? clear(t.tex) : opaque(t.tex)); }
                int o = verts.Count;
                verts.Add(t.a); verts.Add(t.b); verts.Add(t.c); normals.Add(t.na); normals.Add(t.nb); normals.Add(t.nc); uvs.Add(t.ua); uvs.Add(t.ub); uvs.Add(t.uc);
                subs[s].Add(o); subs[s].Add(o + 1); subs[s].Add(o + 2);
            }
            var mesh = new Mesh { name = $"{id}_Player_{name}" };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Save(mesh, mesh.name);
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats.ToArray();
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }

        static Mesh Save(Mesh mesh, string name)
        {
            string path = $"{TrafficCarBuilder.MeshDir}/{name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, old); UnityEngine.Object.DestroyImmediate(mesh); return old;
        }

        // ------------------------------------------------------------------ materials

        static string Hash(string file)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create()) return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(file)), 0, 5).Replace("-", "");
        }

        static Material Lit(string name, string texture)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture)); m.SetFloat("_Metallic", 0f); m.enableInstancing = true;
            m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }

        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        static Material LampMaterial(string texture, bool cover)
        {
            string name = (cover ? "LampCover_" : "Lamp_") + Hash(texture);
            if (Cache.TryGetValue(name, out var done) && done != null) return done;
            var map = LampMap(texture);
            var m = Lit(name, texture);
            m.SetTexture("_EmissionMap", map); m.SetColor("_EmissionColor", Color.black);
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, cover ? 0.35f : 1f)); m.SetFloat("_Smoothness", cover ? 0.85f : 0.5f);
            if (cover)
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f); m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return Cache[name] = m;
        }

        const string Borrowed = "|borrowed";

        static Material InsideMaterial(string key)
        {
            // A borrowed atlas is only used in its light part, so it must not be lifted by the mean of the whole (mostly dark) file.
            bool borrowed = key.EndsWith(Borrowed);
            string texture = borrowed ? key.Substring(0, key.Length - Borrowed.Length) : key;
            string name = "PlayerInside_" + Hash(texture) + (borrowed ? "_light" : "");
            if (Cache.TryGetValue(name, out var done) && done != null) return done;
            var m = Lit(name, texture);
            var src = new Texture2D(2, 2); src.LoadImage(File.ReadAllBytes(texture));
            var px = src.GetPixels32(); double sum = 0; foreach (var p in px) sum += p.r * 0.3 + p.g * 0.59 + p.b * 0.11;
            UnityEngine.Object.DestroyImmediate(src);
            float lift = borrowed ? 0.9f : Mathf.Clamp(InsideTarget / Mathf.Max(0.01f, (float)(sum / px.Length / 255.0)), 0.6f, 3f), glow = lift * InsideGlow;
            m.SetColor("_BaseColor", new Color(lift, lift, lift)); m.SetFloat("_Smoothness", 0.2f);
            m.SetTexture("_EmissionMap", m.GetTexture("_BaseMap")); m.SetColor("_EmissionColor", new Color(glow, glow, glow));
            return Cache[name] = m;
        }

        /// <summary>A bright grey copy of the lens texture: keeps its ribs and cells, adds no hue, and never goes dark.</summary>
        static Texture2D LampMap(string texture)
        {
            string path = $"{MapDir}/{Hash(texture)}.png";
            var done = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (done != null) return done;
            Directory.CreateDirectory(MapDir);
            var src = new Texture2D(2, 2); src.LoadImage(File.ReadAllBytes(texture));
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++) { byte v = (byte)(140 + Mathf.Max(px[i].r, Mathf.Max(px[i].g, px[i].b)) * 115 / 255); px[i] = new Color32(v, v, v, 255); }
            var grey = new Texture2D(src.width, src.height, TextureFormat.RGB24, false); grey.SetPixels32(px);
            File.WriteAllBytes(path, grey.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(src); UnityEngine.Object.DestroyImmediate(grey);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.maxTextureSize = 512; imp.textureCompression = TextureImporterCompression.Compressed;
            var android = imp.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = 256; android.format = TextureImporterFormat.ASTC_6x6;
            imp.SetPlatformTextureSettings(android); imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
