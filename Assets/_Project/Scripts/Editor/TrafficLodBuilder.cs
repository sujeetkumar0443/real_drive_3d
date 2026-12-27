using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Traffic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_35: adds the two low-detail car levels to every traffic prefab (Assets/_Project/Prefabs/Traffic). LOD1 (about 3,000 triangles) and LOD2 (about 600 triangles, one mesh) are made
    /// from the LOD0 meshes (paint, body, glass, lights, wheels; no interior, no underside) by Tools/CarMeshes/simplify.py in headless Blender (PROMPT_39: DumpBatch, the script, then RunBatch). Every LOD mesh has vertex colours
    /// (rgb = fixed part colour, alpha = paint mask) and uv.x = light code (1 head, 2 brake); all cars share the 12 "CarLod_Paint_n" materials (RealDrive/PlaceholderLit mode 5, SRP-batcher compatible,
    /// no property block, GPU instancing on), so cars of one LOD batch together whatever their paint colour.
    /// Menu: Real Drive > Traffic > Build car LODs. Batch: -executeMethod RealDrive.EditorTools.TrafficLodBuilder.RunBatch
    /// </summary>
    public static class TrafficLodBuilder
    {
        public const string ReportPath = "Logs/car_lod39.txt";
        const string Lod1Name = "Lod1", Lod2Name = "Lod2";

        enum Cls { Paint = 0, Body = 1, Glass = 2, Wheel = 3, Head = 4, Brake = 5 }

        struct Tri { public Vector3 a, b, c; public Cls cls; public Color colour; }

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] TrafficLodBuilder failed: " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Traffic/Build car LODs (PROMPT_35)")]
        public static void Run()
        {
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(TrafficCarBuilder.MeshDir);
            var paints = PaintMaterials();
            var sb = new StringBuilder("car               LOD0 tris | LOD1 tris | LOD2 tris\n");
            int ok = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var tm = root.GetComponent<TrafficCarModel>();
                    if (tm == null) continue;
                    // clean old LOD children (idempotent)
                    foreach (var n in new[] { Lod1Name, Lod2Name }) { var old = root.transform.Find(n); if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject); }
                    var tris = Collect(root, tm);
                    if (tris.Count == 0) { sb.AppendLine($"{root.name,-17} SKIPPED: no source triangles"); continue; }
                    int lod0 = 0; foreach (var r in root.GetComponentsInChildren<MeshFilter>(true)) if (r.sharedMesh != null) lod0 += r.sharedMesh.triangles.Length / 3;
                    var m1 = Save(Load(root.name, 1), $"{TrafficCarBuilder.MeshDir}/{root.name}_Lod1.asset");
                    var m2 = Save(Load(root.name, 2), $"{TrafficCarBuilder.MeshDir}/{root.name}_Lod2.asset");
                    var r1 = AddLod(root, Lod1Name, m1, paints[0]);
                    var r2 = AddLod(root, Lod2Name, m2, paints[0]);
                    tm.lod1 = r1; tm.lod2 = r2; tm.lodPaint = paints;
                    tm.lod1Triangles = m1.triangles.Length / 3; tm.lod2Triangles = m2.triangles.Length / 3;
                    var lod0r = new List<Renderer>();
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (r != r1 && r != r2) lod0r.Add(r);
                    tm.lod0Renderers = lod0r.ToArray();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    sb.AppendLine($"{root.name,-17} {lod0,9} | {tm.lod1Triangles,9} | {tm.lod2Triangles,9}");
                    ok++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            sb.AppendLine($"{ok} prefabs updated");
            sb.AppendLine(AddPlayerShadowProxies());
            File.WriteAllText(ReportPath, sb.ToString());
            Debug.Log("[RealDrive] Car LODs built.\n" + sb);
        }

        public const string PlayerDir = "Assets/_Project/Prefabs/PlayerCars";
        public const string ProxyName = "ShadowProxy";

        /// <summary>The player car always draws the full model. Its shadow, however, comes from the 600-triangle mesh of the same car in ShadowsOnly mode (a child "ShadowProxy"),
        /// so the 2 shadow cascades do not draw the 9,000 triangle paint + body twice. Paint and Body stop casting.</summary>
        static string AddPlayerShadowProxies()
        {
            int ok = 0, skipped = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PlayerDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string id = Path.GetFileNameWithoutExtension(path);
                var traffic = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrafficCarBuilder.PrefabDir}/{id}.prefab");
                var tm = traffic != null ? traffic.GetComponent<TrafficCarModel>() : null;
                var mesh = tm != null && tm.lod2 != null ? tm.lod2.GetComponent<MeshFilter>().sharedMesh : null;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var model = root.transform.Find("Model");
                    if (mesh == null || model == null) { skipped++; continue; }
                    var old = model.Find(ProxyName); if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
                    var go = new GameObject(ProxyName); go.transform.SetParent(model, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = tm.lodPaint.Length > 0 ? tm.lodPaint[0] : null;
                    mr.shadowCastingMode = ShadowCastingMode.ShadowsOnly; mr.receiveShadows = false;
                    mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                        if (r != mr && r.shadowCastingMode == ShadowCastingMode.On) r.shadowCastingMode = ShadowCastingMode.Off;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    ok++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            return $"player prefabs with a shadows-only proxy: {ok} (skipped {skipped})";
        }

        // ------------------------------------------------------------------ materials

        public static Material[] PaintMaterials()
        {
            var shader = Shader.Find("RealDrive/PlaceholderLit");
            if (shader == null) throw new InvalidOperationException("RealDrive/PlaceholderLit not found");
            Directory.CreateDirectory(TrafficCarBuilder.MaterialDir);
            var list = new Material[TrafficPaint.Palette.Length];
            for (int i = 0; i < list.Length; i++)
            {
                string path = $"{TrafficCarBuilder.MaterialDir}/CarLod_Paint_{i:00}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                m.shader = shader;
                m.SetFloat("_Mode", 5f); m.SetFloat("_Smoothness", 0.42f);
                m.SetColor("_BaseColor", TrafficPaint.Palette[i]);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                list[i] = m;
            }
            return list;
        }

        static Renderer AddLod(GameObject root, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.enabled = false;
            return mr;
        }

        // ------------------------------------------------------------------ source triangles

        static List<Tri> Collect(GameObject root, TrafficCarModel tm)
        {
            var list = new List<Tri>();
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = mr.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                string n = mr.name;
                if (n == Lod1Name || n == Lod2Name || n == "Inside") continue;
                Cls cls; Color fixedColour = Color.gray;
                bool isWheel = mr.transform.parent != null && mr.transform.parent.name.StartsWith("Wheel_");
                if (isWheel) cls = Cls.Wheel;
                else if (n == "Paint") cls = Cls.Paint;
                else if (n == "Glass") cls = Cls.Glass;
                else if (n == "HeadLights") cls = Cls.Head;
                else if (n == "BrakeLights") cls = Cls.Brake;
                else cls = Cls.Body;
                var m = toRoot * mr.transform.localToWorldMatrix;
                var mesh = mf.sharedMesh; var mats = mr.sharedMaterials;
                var v = mesh.vertices;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var mat = s < mats.Length ? mats[s] : null;
                    switch (cls)
                    {
                        case Cls.Wheel: fixedColour = new Color(0.07f, 0.07f, 0.075f); break;
                        case Cls.Glass: fixedColour = new Color(0.10f, 0.14f, 0.19f); break;
                        case Cls.Head: fixedColour = new Color(0.85f, 0.86f, 0.8f); break;
                        case Cls.Brake: fixedColour = new Color(0.55f, 0.03f, 0.03f); break;
                        case Cls.Paint: fixedColour = Color.white; break;
                        default: fixedColour = BodyColour(mat); break;
                    }
                    var idx = mesh.GetTriangles(s);
                    Texture map = (cls == Cls.Body || cls == Cls.Wheel) && mat != null && mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                    var uvs = map != null ? mesh.uv : null;
                    Color tint = mat != null && mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        var t = new Tri { a = m.MultiplyPoint3x4(v[idx[i]]), b = m.MultiplyPoint3x4(v[idx[i + 1]]), c = m.MultiplyPoint3x4(v[idx[i + 2]]), cls = cls, colour = fixedColour };
                        if (uvs != null && uvs.Length > 0)
                        {
                            Vector2 a = uvs[idx[i]], b = uvs[idx[i + 1]], c = uvs[idx[i + 2]];
                            t.colour = (Sample(map, (a * 4f + b + c) / 6f) + Sample(map, (a + b * 4f + c) / 6f) + Sample(map, (a + b + c * 4f) / 6f)) / 3f * tint;
                        }
                        var nrm = Vector3.Cross(t.b - t.a, t.c - t.a);
                        if (nrm.sqrMagnitude < 1e-10f) continue;
                        nrm.Normalize();
                        // the underside is never seen: drop downward faces close to the ground (also removes the tyre bottoms)
                        if (nrm.y < -0.5f && Mathf.Max(t.a.y, Mathf.Max(t.b.y, t.c.y)) < 0.6f) continue;
                        list.Add(t);
                    }
                }
            }
            return list;
        }

        static Color BodyColour(Material mat)
        {
            if (mat == null) return new Color(0.2f, 0.2f, 0.22f);
            Color c = new Color(0.25f, 0.25f, 0.27f);
            if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != null) return new Color(0.26f, 0.26f, 0.28f);   // textured part: replaced by the texture colour per triangle
            if (mat.HasProperty("_BaseColor")) c = mat.GetColor("_BaseColor");
            return new Color(Mathf.Clamp(c.r, 0.05f, 0.75f), Mathf.Clamp(c.g, 0.05f, 0.75f), Mathf.Clamp(c.b, 0.05f, 0.75f));
        }

        // ------------------------------------------------------------------ Blender meshes (PROMPT_39)

        public const string WorkDir = "Tools/CarMeshes";

        public static void DumpBatch()
        {
            try { Dump(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] TrafficLodBuilder dump failed: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>Writes the visible parts of every traffic car (class, colour, triangles in car space) and its wheels for Tools/CarMeshes/simplify.py (headless Blender). Needs a graphics device (texture colours).</summary>
        public static void Dump()
        {
            Directory.CreateDirectory(WorkDir + "/src");
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir }))
            {
                var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GUIDToAssetPath(guid));
                try
                {
                    var tm = root.GetComponent<TrafficCarModel>(); if (tm == null) continue;
                    var tris = Collect(root, tm);
                    using var w = new BinaryWriter(File.Create($"{WorkDir}/src/{root.name}.bin"));
                    w.Write(tris.Count);
                    foreach (var t in tris)
                    {
                        w.Write((byte)t.cls); w.Write(t.colour.r); w.Write(t.colour.g); w.Write(t.colour.b);
                        foreach (var v in new[] { t.a, t.b, t.c }) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                    }
                    w.Write(tm.wheels.Length);
                    foreach (var wh in tm.wheels)
                    {
                        Vector3 c = root.transform.InverseTransformPoint(wh.pivot.position);
                        float lo = 0f, hi = 0f;
                        foreach (var mf in wh.pivot.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (mf.sharedMesh == null) continue;
                            var m = root.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                            foreach (var v in mf.sharedMesh.vertices) { float dx = m.MultiplyPoint3x4(v).x - c.x; lo = Mathf.Min(lo, dx); hi = Mathf.Max(hi, dx); }
                        }
                        w.Write(c.x + (lo + hi) * 0.5f); w.Write(c.y); w.Write(c.z); w.Write(wh.radius); w.Write(Mathf.Max(0.08f, (hi - lo) * 0.5f));
                    }
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        static Mesh Load(string car, int lod)
        {
            string file = $"{WorkDir}/out/{car}_Lod{lod}.bin";
            if (!File.Exists(file)) throw new FileNotFoundException("run Tools/CarMeshes/simplify.py first (see the header of that file)", file);
            using var r = new BinaryReader(File.OpenRead(file));
            int n = r.ReadInt32();
            var pos = new Vector3[n]; var nrm = new Vector3[n]; var uv = new Vector2[n]; var col = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                nrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var cls = (Cls)r.ReadByte();
                // vertex colours are sRGB (the shader converts them); material and texture colours are sRGB already
                col[i] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), cls == Cls.Paint ? 1f : 0f);
                uv[i] = new Vector2(cls == Cls.Head ? 1f : cls == Cls.Brake ? 2f : 0f, 0f);
            }
            var idx = new int[r.ReadInt32()];
            for (int i = 0; i < idx.Length; i++) idx[i] = r.ReadInt32();
            var mesh = new Mesh { name = $"{car}_Lod{lod}" };
            mesh.vertices = pos; mesh.normals = nrm; mesh.uv = uv; mesh.colors32 = col; mesh.triangles = idx;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Keeps the asset (and so every reference to it) and replaces its content.</summary>
        static Mesh Save(Mesh m, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(m, path); return m; }
            old.Clear(); EditorUtility.CopySerialized(m, old); UnityEngine.Object.DestroyImmediate(m); EditorUtility.SetDirty(old);
            return old;
        }

        static readonly Dictionary<Texture, Color32[]> TexPixels = new Dictionary<Texture, Color32[]>();
        const int TexSize = 256;

        static Color32[] Pixels(Texture t)
        {
            if (TexPixels.TryGetValue(t, out var px)) return px;
            var rt = RenderTexture.GetTemporary(TexSize, TexSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, TexSize, TexSize), 0, 0);
            px = tex.GetPixels32();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(tex);
            return TexPixels[t] = px;
        }

        static Color Sample(Texture t, Vector2 uv)
        {
            var px = Pixels(t);
            int x = Mathf.Clamp((int)(Mathf.Repeat(uv.x, 1f) * TexSize), 0, TexSize - 1), y = Mathf.Clamp((int)(Mathf.Repeat(uv.y, 1f) * TexSize), 0, TexSize - 1);
            return px[y * TexSize + x];
        }
    }
}
