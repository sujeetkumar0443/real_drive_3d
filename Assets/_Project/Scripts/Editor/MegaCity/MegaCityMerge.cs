using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_58 step 1: buildings, ground and roads of World_MegaCity as a few large pieces. The textures of the maker's opaque materials become layers of three texture arrays (albedo 2048, albedo 1024, emission 512; the compressed
    /// texture data is copied as it is wherever the size fits) and the other material values travel with the vertices (shader RealDrive/CityArray), so one cell is one draw call per array instead of one per material.
    /// Building shadows come from small shadow-only pieces near the camera. Source: the cells of MegaCityBuilder in CityMeshes.asset, which stay in the project. Runs at the end of MegaCityBuilder.Build and alone with InstallBatch.
    /// </summary>
    public static class MegaCityMerge
    {
        public const string Dir = "Assets/_Project/Art/Generated/MegaCity", MergedPath = Dir + "/CityMerged.asset", BigPath = Dir + "/CityAlbedo2048.asset", SmallPath = Dir + "/CityAlbedo1024.asset", GlowPath = Dir + "/CityEmission512.asset",
            BigMaterial = MegaCityMaterials.Dir + "/CityMerged2048.mat", SmallMaterial = MegaCityMaterials.Dir + "/CityMerged1024.mat", ShadowMaterial = MegaCityMaterials.Dir + "/CityShadow.mat", TempDir = "Assets/_Project/Temp58";
        public const float ShadowCell = 125f, BuildingCell = 250f; const int MaxVertices = 65000;

        [StructLayout(LayoutKind.Sequential)] struct Vertex { public Vector3 pos; public sbyte nx, ny, nz, metallic; public Color32 colour; public Vector2 uv; public ushort layer, glow, night, day; }
        [StructLayout(LayoutKind.Sequential)] struct ShadowVertex { public Vector3 pos; public sbyte nx, ny, nz, w; }
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
        };
        static readonly VertexAttributeDescriptor[] ShadowLayout = { new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4) };

        sealed class Piece<T> { public string name; public CityLayer layer; public bool big; public readonly List<T> v = new List<T>(); public readonly List<ushort> t = new List<ushort>(); }
        struct Source { public Mesh mesh; public CityLayer layer; public string material; public Vector2Int cell; }

        /// <summary>"Building_Building01_Mat_-1_0" -> layer, material, cell.</summary>
        static bool Parse(Mesh m, out Source s)
        {
            s = default; var p = m.name.Split('_'); if (p.Length < 4 || !Enum.TryParse(p[0], out CityLayer layer) || !int.TryParse(p[p.Length - 2], out int x) || !int.TryParse(p[p.Length - 1], out int z)) return false;
            s = new Source { mesh = m, layer = layer, material = string.Join("_", p, 1, p.Length - 3), cell = new Vector2Int(x, z) }; return true;
        }

        public static void InstallBatch()
        {
            try
            {
                var log = new StringBuilder(); var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Install(log);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); File.WriteAllText("Logs/p58_merge.txt", log.ToString()); EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] City merge failed: " + e); File.WriteAllText("Logs/p58_merge.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        /// <summary>PROMPT_59: only the texture arrays again, after pictures of the pack were repainted (same files, same sizes). The order of the layers does not change, so meshes, collision and scene stay as they are.</summary>
        public static void TexturesBatch()
        {
            try { var log = new StringBuilder(); Install(log, true); AssetDatabase.SaveAssets(); File.WriteAllText("Logs/p59_textures.txt", log + "OK"); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] City textures failed: " + e); File.WriteAllText("Logs/p59_textures.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        public static void Install(StringBuilder log, bool texturesOnly = false)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) throw new InvalidOperationException("the texture arrays are made from the Android textures: switch the build target to Android first");
            var lit = Shader.Find("RealDrive/CityLit"); var sources = new List<Source>(); var mats = new Dictionary<string, Material>();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(MegaCityBuilder.MeshPath).OfType<Mesh>().OrderBy(m => m.name, StringComparer.Ordinal))
            {
                if (!Parse(m, out var s) || (s.layer != CityLayer.Building && s.layer != CityLayer.Ground && s.layer != CityLayer.Road)) continue;
                if (!mats.TryGetValue(s.material, out var mat)) mats[s.material] = mat = AssetDatabase.LoadAssetAtPath<Material>($"{MegaCityMaterials.Dir}/{s.material}.mat"); if (mat == null) throw new InvalidOperationException("no material for " + m.name);
                if (mat.shader == lit) sources.Add(s);
            }
            var used = sources.Select(s => mats[s.material]).Distinct().OrderBy(m => m.name, StringComparer.Ordinal).ToArray();

            // ---------------------------------------------- textures
            Texture2D Base(Material m) => m.GetTexture("_BaseMap") as Texture2D; Texture2D Glow(Material m) => m.GetTexture("_EmissionMap") as Texture2D;
            bool Big(Material m) => Base(m) != null && Mathf.Max(Base(m).width, Base(m).height) > 1024;
            var big = used.Where(Big).Select(Base).Distinct().ToList(); var small = used.Where(m => !Big(m)).Select(Base).Distinct().ToList(); var glow = used.Select(Glow).Where(t => t != null).Distinct().ToList();   // (null in the small list = plain white)
            var readable = ReadableCopies(big.Concat(small).Concat(glow).Where(t => t != null).Distinct().ToList());
            var bigArray = Store(MakeArray(big, 2048, readable, log), BigPath); var smallArray = Store(MakeArray(small, 1024, readable, log), SmallPath); var glowArray = Store(MakeArray(glow, 512, readable, log), GlowPath);
            AssetDatabase.DeleteAsset(TempDir);
            Material Mat(string path, Texture2DArray albedo) { var sh = Shader.Find("RealDrive/CityArray"); var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); } m.shader = sh; m.SetTexture("_BaseArray", albedo); m.SetTexture("_EmissionArray", glowArray); m.renderQueue = 2012; EditorUtility.SetDirty(m); return m; }
            var bigMat = Mat(BigMaterial, bigArray); var smallMat = Mat(SmallMaterial, smallArray); var shadowMat = AssetDatabase.LoadAssetAtPath<Material>(ShadowMaterial); if (shadowMat == null) { shadowMat = new Material(lit); AssetDatabase.CreateAsset(shadowMat, ShadowMaterial); } shadowMat.renderQueue = 2010;

            if (texturesOnly) return;

            // ---------------------------------------------- pieces
            var pieces = new Dictionary<string, List<Piece<Vertex>>>(); var shadows = new Dictionary<Vector2Int, List<Piece<ShadowVertex>>>(); long tris = 0;
            foreach (var s in sources)
            {
                var m = mats[s.material]; bool isBig = Big(m); var (v, n, uv, sub) = CityMeshBaker<int>.Read(s.mesh); Vector2 scale = m.GetTextureScale("_BaseMap"), offset = m.GetTextureOffset("_BaseMap"); var c = m.GetColor("_BaseColor"); float smooth = m.GetFloat("_Smoothness"), metal = m.GetFloat("_Metallic");
                float night = m.GetColor("_EmissionColor").maxColorComponent, day = m.GetColor("_DayEmission").maxColorComponent; ushort H(float f) => Mathf.FloatToHalf(f); sbyte S(float f) => (sbyte)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 127f);
                var proto = new Vertex { metallic = S(metal), colour = new Color(c.r, c.g, c.b, smooth), layer = H(isBig ? big.IndexOf(Base(m)) : small.IndexOf(Base(m))), glow = H(Glow(m) != null ? glow.IndexOf(Glow(m)) : -1f), night = H(night), day = H(day) };
                Piece<Vertex> PieceFor(Vector2Int cell)
                {
                    string key = $"{s.layer}_{(isBig ? "2048" : "1024")}_{cell.x}_{cell.y}"; if (!pieces.TryGetValue(key, out var list)) pieces[key] = list = new List<Piece<Vertex>>();
                    if (list.Count == 0 || list[list.Count - 1].v.Count > MaxVertices - 3) list.Add(new Piece<Vertex> { name = key + (list.Count > 0 ? "_part" + list.Count : ""), layer = s.layer, big = isBig });
                    return list[list.Count - 1];
                }
                var ids = new Dictionary<(Piece<Vertex>, int), ushort>();
                foreach (var t in sub) for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        // buildings are cut finer than the source cells: fewer triangles behind the camera
                        var cell = s.cell; if (s.layer == CityLayer.Building) { Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f; cell = new Vector2Int(Mathf.FloorToInt(mid.x / BuildingCell), Mathf.FloorToInt(mid.z / BuildingCell)); }
                        var p = PieceFor(cell); tris++;
                        for (int k = 0; k < 3; k++) { int j = t[i + k]; if (!ids.TryGetValue((p, j), out ushort id)) { ids[(p, j)] = id = (ushort)p.v.Count; var q = proto; q.pos = v[j]; q.nx = S(n[j].x); q.ny = S(n[j].y); q.nz = S(n[j].z); q.uv = Vector2.Scale(uv[j], scale) + offset; p.v.Add(q); } p.t.Add(id); }
                    }
                if (s.layer != CityLayer.Building) continue;
                var map = new Dictionary<(Piece<ShadowVertex>, int), ushort>();
                foreach (var t in sub) for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f; var cell = new Vector2Int(Mathf.FloorToInt(mid.x / ShadowCell), Mathf.FloorToInt(mid.z / ShadowCell)); if (!shadows.TryGetValue(cell, out var sl)) shadows[cell] = sl = new List<Piece<ShadowVertex>>();
                        if (sl.Count == 0 || sl[sl.Count - 1].v.Count > MaxVertices - 3) sl.Add(new Piece<ShadowVertex> { name = $"Shadow_{cell.x}_{cell.y}_{sl.Count}" }); var sp = sl[sl.Count - 1];
                        for (int k = 0; k < 3; k++) { int j = t[i + k]; if (!map.TryGetValue((sp, j), out ushort id)) { map[(sp, j)] = id = (ushort)sp.v.Count; sp.v.Add(new ShadowVertex { pos = v[j], nx = S(n[j].x), ny = S(n[j].y), nz = S(n[j].z) }); } sp.t.Add(id); }
                    }
            }

            // ---------------------------------------------- scene
            var lod = UnityEngine.Object.FindAnyObjectByType<CityLod>(); var keep = new List<CityLod.Cell>(); int removed = 0;
            foreach (var c in lod.Cells)
            {
                if (c.renderer == null) continue; string from = AssetDatabase.GetAssetPath(c.renderer.GetComponent<MeshFilter>().sharedMesh); bool own = from == MergedPath || string.IsNullOrEmpty(from), merged = from == MegaCityBuilder.MeshPath && c.renderer.sharedMaterial.shader == lit && (c.layer == CityLayer.Building || c.layer == CityLayer.Ground || c.layer == CityLayer.Road);
                if (own || merged) { UnityEngine.Object.DestroyImmediate(c.renderer.gameObject); removed++; } else keep.Add(c);
            }
            if (File.Exists(MergedPath)) AssetDatabase.DeleteAsset(MergedPath); bool firstMesh = true; int roadLayer = LayerMask.NameToLayer("MinimapRoad"), buildingLayer = LayerMask.NameToLayer("MinimapBuilding");
            void Save(Mesh m) { var so = new SerializedObject(m); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); if (firstMesh) { AssetDatabase.CreateAsset(m, MergedPath); firstMesh = false; } else AssetDatabase.AddObjectToAsset(m, MergedPath); }
            var parent = GameObject.Find(MegaCityBuilder.Root).transform.Find(MegaCityBuilder.RenderRoot); int drawn = 0, shadowPieces = 0;
            foreach (var p in pieces.OrderBy(k => k.Key, StringComparer.Ordinal).SelectMany(k => k.Value))
            {
                var mesh = ToMesh(p, Layout, p.v.Select(x => x.pos)); Save(mesh); var r = MegaCityBuilder.MakeRenderer(parent, p.name, mesh, p.big ? bigMat : smallMat, false); if (p.layer == CityLayer.Road) r.gameObject.layer = roadLayer; else if (p.layer == CityLayer.Building) r.gameObject.layer = buildingLayer;
                keep.Add(new CityLod.Cell { renderer = r, layer = p.layer, min = mesh.bounds.min, max = mesh.bounds.max }); drawn++;
            }
            foreach (var p in shadows.OrderBy(k => k.Key.x).ThenBy(k => k.Key.y).SelectMany(k => k.Value))
            {
                var mesh = ToMesh(p, ShadowLayout, p.v.Select(x => x.pos)); Save(mesh); var r = MegaCityBuilder.MakeRenderer(parent, p.name, mesh, shadowMat, true); r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; r.receiveShadows = false;
                keep.Add(new CityLod.Cell { renderer = r, layer = CityLayer.Building, min = mesh.bounds.min, max = mesh.bounds.max, casts = true, shadowOnly = true }); shadowPieces++;
            }
            lod.Configure(keep.ToArray(), lod.Distances, lod.ShadowDistance); EditorUtility.SetDirty(lod);
            log.AppendLine($"MERGE: {removed} cells with {used.Length} materials ({tris} triangles) -> {drawn} cells with 2 materials and {shadowPieces} shadow pieces; layers: {big.Count} at 2048, {small.Count} at 1024, {glow.Count} emission at 512");
        }

        static Mesh ToMesh<T>(Piece<T> p, VertexAttributeDescriptor[] layout, IEnumerable<Vector3> points) where T : struct
        {
            var m = new Mesh { name = p.name }; m.SetVertexBufferParams(p.v.Count, layout); m.SetVertexBufferData(p.v, 0, 0, p.v.Count); m.SetIndexBufferParams(p.t.Count, IndexFormat.UInt16); m.SetIndexBufferData(p.t, 0, 0, p.t.Count);
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity; foreach (var q in points) { min = Vector3.Min(min, q); max = Vector3.Max(max, q); } var b = new Bounds(); b.SetMinMax(min, max);
            m.subMeshCount = 1; m.SetSubMesh(0, new SubMeshDescriptor(0, p.t.Count) { bounds = b, vertexCount = p.v.Count }, MeshUpdateFlags.DontRecalculateBounds); m.bounds = b; m.Optimize(); m.bounds = b; return m;
        }

        static T Store<T>(T fresh, string path) where T : UnityEngine.Object
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path); fresh.name = Path.GetFileNameWithoutExtension(path); if (old == null) { AssetDatabase.CreateAsset(fresh, path); return fresh; }
            EditorUtility.CopySerialized(fresh, old); UnityEngine.Object.DestroyImmediate(fresh); EditorUtility.SetDirty(old); return old;
        }

        /// <summary>The pack's files and their settings are not touched: readable copies are imported into a temporary folder.</summary>
        static Dictionary<Texture2D, Texture2D> ReadableCopies(List<Texture2D> list)
        {
            if (AssetDatabase.IsValidFolder(TempDir)) AssetDatabase.DeleteAsset(TempDir); Directory.CreateDirectory(TempDir); AssetDatabase.Refresh(); var path = new Dictionary<Texture2D, string>();
            for (int i = 0; i < list.Count; i++)
            {
                string from = AssetDatabase.GetAssetPath(list[i]), to = $"{TempDir}/t{i}{Path.GetExtension(from)}"; File.Copy(from, to); string meta = File.ReadAllText(from + ".meta").Replace("isReadable: 0", "isReadable: 1"); meta = System.Text.RegularExpressions.Regex.Replace(meta, "guid: [0-9a-f]{32}", "guid: " + Guid.NewGuid().ToString("N")); File.WriteAllText(to + ".meta", meta); path[list[i]] = to;
            }
            AssetDatabase.Refresh(); return path.ToDictionary(k => k.Key, k => AssetDatabase.LoadAssetAtPath<Texture2D>(k.Value));
        }

        static Texture2DArray MakeArray(List<Texture2D> list, int size, Dictionary<Texture2D, Texture2D> readable, StringBuilder log)
        {
            var arr = new Texture2DArray(size, size, list.Count, TextureFormat.ASTC_6x6, true, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 1 }; int same = 0; var changed = new List<string>();
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i] != null ? readable[list[i]] : null; Texture2D made = null;
                if (t == null || t.width != size || t.height != size || t.format != TextureFormat.ASTC_6x6 || t.mipmapCount != arr.mipmapCount)
                {
                    if (list[i] != null) changed.Add($"{list[i].name} {t.width}x{t.height} {t.format}");
                    var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); if (t != null) { var was = t.filterMode; Graphics.Blit(t, rt); t.filterMode = was; } else Graphics.Blit(Texture2D.whiteTexture, rt);
                    var old = RenderTexture.active; RenderTexture.active = rt; made = new Texture2D(size, size, TextureFormat.RGBA32, true, false); made.ReadPixels(new Rect(0, 0, size, size), 0, 0); made.Apply(true, false); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
                    EditorUtility.CompressTexture(made, TextureFormat.ASTC_6x6, UnityEditor.TextureCompressionQuality.Best); t = made;
                }
                else same++;
                for (int m = 0; m < arr.mipmapCount; m++) arr.SetPixelData(t.GetPixelData<byte>(m), m, i);
                if (made != null) UnityEngine.Object.DestroyImmediate(made);
            }
            arr.Apply(false, true); log.AppendLine($"ARRAY {size}: {list.Count} layers, {same} copied unchanged, resized: {string.Join(", ", changed)}"); return arr;
        }
    }
}
