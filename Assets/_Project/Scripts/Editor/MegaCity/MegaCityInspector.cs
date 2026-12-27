using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_55 developer tool: writes what the pack's Day_URP scene contains (renderers, materials, bounds, colliders) and the Android texture memory of the pack to Logs/p55_inspect_*.txt. Changes nothing.</summary>
    public static class MegaCityInspector
    {
        public const string PackRoot = "Assets/Mega City Environment", DayScene = PackRoot + "/DemoScenes/Day_URP.unity";

        public static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

        static string MatPath(Material m) => m == null ? "MISSING" : AssetDatabase.GetAssetPath(m).Replace(PackRoot + "/", "") + "::" + m.name;
        static string Key(Renderer r) { var mf = r.GetComponent<MeshFilter>(); var b = r.bounds.center; return $"{(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "-")}|{Mathf.RoundToInt(b.x)}|{Mathf.RoundToInt(b.y)}|{Mathf.RoundToInt(b.z)}"; }

        /// <summary>Batch: -executeMethod RealDrive.EditorTools.MegaCityInspector.Run</summary>
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(DayScene, OpenSceneMode.Single);
            var sb = new StringBuilder("path\tmesh\ttris\tverts\tmaterials\tcentre\tsize\tactive\tenabled\tscale\n");
            var roots = scene.GetRootGameObjects();
            foreach (var r in roots.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
            {
                var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null; var b = r.bounds;
                long tris = 0; if (m != null) for (int i = 0; i < m.subMeshCount; i++) tris += m.GetIndexCount(i) / 3;
                sb.AppendLine($"{PathOf(r.transform)}\t{(m != null ? m.name + "@" + Path.GetFileName(AssetDatabase.GetAssetPath(m)) : r.GetType().Name)}\t{tris}\t{(m != null ? m.vertexCount : 0)}\t{string.Join(",", r.sharedMaterials.Select(x => x == null ? "MISSING" : x.name + "@" + AssetDatabase.GetAssetPath(x).Replace(PackRoot + "/", "") + "#" + x.shader.name))}\t{b.center.x:0.0},{b.center.y:0.0},{b.center.z:0.0}\t{b.size.x:0.0},{b.size.y:0.0},{b.size.z:0.0}\t{r.gameObject.activeInHierarchy}\t{r.enabled}\t{r.transform.lossyScale.x:0.##},{r.transform.lossyScale.y:0.##},{r.transform.lossyScale.z:0.##}");
            }
            File.WriteAllText("Logs/p55_inspect_renderers.txt", sb.ToString());
            sb.Clear();
            foreach (var c in roots.SelectMany(g => g.GetComponentsInChildren<Collider>(true)))
                sb.AppendLine($"{PathOf(c.transform)}\t{c.GetType().Name}\t{(c is MeshCollider mc && mc.sharedMesh != null ? mc.sharedMesh.name : "")}\t{c.bounds.center.x:0.0},{c.bounds.center.y:0.0},{c.bounds.center.z:0.0}\t{c.bounds.size.x:0.0},{c.bounds.size.y:0.0},{c.bounds.size.z:0.0}\t{c.isTrigger}\t{c.enabled}\t{c.gameObject.activeInHierarchy}");
            File.WriteAllText("Logs/p55_inspect_colliders.txt", sb.ToString());
            sb.Clear();
            foreach (var c in roots.SelectMany(g => g.GetComponentsInChildren<Component>(true)).Where(x => x == null || !(x is Transform || x is MeshFilter || x is MeshRenderer || x is Collider)))
                sb.AppendLine(c == null ? "MISSING SCRIPT" : PathOf(c.transform) + "\t" + c.GetType().Name + (c is Light l ? $"\t{l.type} {l.color} {l.intensity} {l.transform.eulerAngles}" : c is Camera cam ? $"\t{cam.transform.position} {cam.transform.eulerAngles} fov {cam.fieldOfView}" : ""));
            sb.AppendLine($"fog {RenderSettings.fog} {RenderSettings.fogColor} {RenderSettings.fogMode} {RenderSettings.fogDensity} {RenderSettings.fogStartDistance}-{RenderSettings.fogEndDistance}; ambient {RenderSettings.ambientMode} {RenderSettings.ambientLight}");
            File.WriteAllText("Logs/p55_inspect_other.txt", sb.ToString());
            // the night scene has the same objects with the night materials: object by object this gives the day -> night pairs
            var day = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).Select(r => (key: Key(r), mats: r.sharedMaterials.Select(MatPath).ToArray())).ToList();
            var night = EditorSceneManager.OpenScene(PackRoot + "/DemoScenes/Night_URP.unity", OpenSceneMode.Single);
            var lookup = night.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).GroupBy(Key).ToDictionary(g => g.Key, g => g.First().sharedMaterials.Select(MatPath).ToArray());
            sb.Clear(); int matched = 0;
            var pairs = new System.Collections.Generic.SortedDictionary<string, int>();
            foreach (var d in day)
                if (lookup.TryGetValue(d.key, out var n) && n.Length == d.mats.Length) { matched++; for (int i = 0; i < n.Length; i++) { string k = d.mats[i] + "\t->\t" + n[i]; pairs.TryGetValue(k, out int c); pairs[k] = c + 1; } }
            foreach (var kv in pairs) sb.AppendLine(kv.Value + "\t" + kv.Key);
            sb.AppendLine($"matched {matched} of {day.Count} day renderers; night has {lookup.Count}");
            File.WriteAllText("Logs/p55_inspect_night.txt", sb.ToString());
            sb.Clear();
            var dayKeys = new System.Collections.Generic.HashSet<string>(day.Select(d => d.key));
            foreach (var r in night.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
                if (!dayKeys.Contains(Key(r))) sb.AppendLine($"{PathOf(r.transform)}\t{r.bounds.center}\t{r.bounds.size}\t{r.transform.position}\t{r.transform.eulerAngles}\t{r.transform.lossyScale}\t{string.Join(",", r.sharedMaterials.Select(MatPath))}");
            File.WriteAllText("Logs/p55_inspect_nightonly.txt", sb.ToString());
            Textures(AssetDatabase.GetDependencies(DayScene, true).Concat(AssetDatabase.FindAssets("t:Material", new[] { PackRoot + "/Materials_Nights" }).Select(AssetDatabase.GUIDToAssetPath).SelectMany(p => AssetDatabase.GetDependencies(p, true))).Distinct().ToArray(), "Logs/p55_inspect_textures.txt");
            AssetDatabase.SaveAssets();
        }

        /// <summary>Android memory of the textures among `paths`, computed from the imported size, the ASTC block size and the mip chain (the editor's active platform may be another one).</summary>
        public static double Textures(string[] paths, string report)
        {
            var sb = new StringBuilder(); double total = 0;
            foreach (var p in paths.Where(p => p.StartsWith(PackRoot)).OrderBy(p => p))
            {
                if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture>(p); var s = ti.GetPlatformTextureSettings("Android");
                double bytes = Bytes(tex.width, tex.height, s.overridden ? s.format : TextureImporterFormat.ASTC_6x6, ti.mipmapEnabled, s.overridden ? s.maxTextureSize : ti.maxTextureSize); total += bytes;
                sb.AppendLine($"{bytes / 1048576.0:0.00} MB\t{tex.width}x{tex.height}\tmax {s.maxTextureSize}\t{s.format}\tmip {ti.mipmapEnabled}\tread {ti.isReadable}\t{p}");
            }
            sb.AppendLine($"TOTAL {total / 1048576.0:0.0} MB"); File.WriteAllText(report, sb.ToString());
            return total / 1048576.0;
        }

        public static double Bytes(int w, int h, TextureImporterFormat f, bool mips, int max)
        {
            while (Mathf.Max(w, h) > max) { w = Mathf.Max(1, w / 2); h = Mathf.Max(1, h / 2); }
            int b = f == TextureImporterFormat.ASTC_4x4 ? 4 : f == TextureImporterFormat.ASTC_5x5 ? 5 : f == TextureImporterFormat.ASTC_8x8 ? 8 : f == TextureImporterFormat.ASTC_10x10 ? 10 : 6;
            double sum = 0;
            for (; ; ) { sum += 16.0 * ((w + b - 1) / b) * ((h + b - 1) / b); if (!mips || (w == 1 && h == 1)) return sum; w = Mathf.Max(1, w / 2); h = Mathf.Max(1, h / 2); }
        }
    }
}
