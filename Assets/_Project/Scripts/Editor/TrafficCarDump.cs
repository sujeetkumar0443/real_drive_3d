using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Dev diagnostic: dumps parts, materials, textures and bounds of a few traffic FBX models to Logs/traffic_dump.txt (flag Logs/rd_traffic_dump.flag).</summary>
    [InitializeOnLoad]
    public static class TrafficCarDump
    {
        static double _next;
        static TrafficCarDump() { EditorApplication.update += Poll; }
        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_traffic_dump.flag";
            if (!File.Exists(flag)) return;
            var ids = File.ReadAllText(flag).Trim().Split(' ');
            File.Delete(flag);
            var sb = new StringBuilder();
            foreach (var id in ids)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Art/TrafficCars/{id}/{id}.fbx");
                if (go == null) { sb.AppendLine(id + ": missing"); continue; }
                sb.AppendLine("=== " + id + "  root scale " + go.transform.localScale);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    sb.AppendLine($"  {r.name}  localPos {r.transform.localPosition:0.00} localScale {r.transform.localScale:0.00} bounds {r.bounds.center:0.00} size {r.bounds.size:0.00} subs {(mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : -1)}");
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) { sb.AppendLine("      (null material)"); continue; }
                        string tex = "";
                        foreach (var p in new[] { "_BaseMap", "_MainTex", "_BaseColorMap" }) if (m.HasProperty(p) && m.GetTexture(p) != null) tex += p + "=" + m.GetTexture(p).name + " ";
                        string col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : (m.HasProperty("_Color") ? m.GetColor("_Color").ToString() : "");
                        sb.AppendLine($"      mat '{m.name}' shader '{m.shader.name}' {tex} col {col}");
                    }
                }
            }
            File.WriteAllText("Logs/traffic_dump.txt", sb.ToString());
        }
    }
}
