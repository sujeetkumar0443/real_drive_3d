using System.IO;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_43: makes the posts already baked into the chunk prop meshes non-emissive (sign posts, fences, bus-stop frames) without regenerating the map.
    /// Only vertices with exactly a post colour and alpha 255 are changed; <see cref="MapMeshBuilder"/> now generates them with alpha 0.
    /// </summary>
    public static class PostGlowFix
    {
        public const string MeshDir = "Assets/_Project/Art/Generated/Map";

        public static bool IsGlowingPost(Color32 c) => c.a == 255 && (Same(c, MapMeshBuilder.PoleGrey) || Same(c, MapMeshBuilder.Wood) || Same(c, MapMeshBuilder.BusFrame));
        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

        /// <summary>
        /// PROMPT_45: nothing in a chunk prop mesh is meant to glow (lamps and signal lenses are separate meshes, sign panels ignore vertex alpha),
        /// so every vertex alpha is cleared (barriers and bus stops were still 255). Batch: -executeMethod RealDrive.EditorTools.PostGlowFix.ClearAllBatch
        /// </summary>
        [MenuItem("Real Drive/World/Clear glow on all static props")]
        public static void ClearAllBatch()
        {
            int meshes = 0, vertices = 0;
            foreach (var path in Directory.GetFiles(MeshDir, "Props_*.asset"))
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path.Replace('\\', '/'));
                if (mesh == null) continue;
                var colors = mesh.colors32;
                int n = 0;
                for (int i = 0; i < colors.Length; i++) if (colors[i].a != 0) { colors[i].a = 0; n++; }
                if (n == 0) continue;
                mesh.colors32 = colors; EditorUtility.SetDirty(mesh);
                meshes++; vertices += n;
            }
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/glow45_fix.txt", $"vertices made non-emissive: {vertices} in {meshes} prop meshes\n");
        }

        /// <summary>Batch: -executeMethod RealDrive.EditorTools.PostGlowFix.ApplyBatch</summary>
        [MenuItem("Real Drive/World/Fix glowing posts")]
        public static void ApplyBatch()
        {
            int meshes = 0, vertices = 0;
            foreach (var path in Directory.GetFiles(MeshDir, "Props_*.asset"))
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path.Replace('\\', '/'));
                if (mesh == null) continue;
                var colors = mesh.colors32;
                int n = 0;
                for (int i = 0; i < colors.Length; i++) if (IsGlowingPost(colors[i])) { colors[i].a = 0; n++; }
                if (n == 0) continue;
                mesh.colors32 = colors; EditorUtility.SetDirty(mesh);
                meshes++; vertices += n;
            }
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/signpost43_fix.txt", $"post vertices made non-emissive: {vertices} in {meshes} prop meshes\n");
        }
    }
}
