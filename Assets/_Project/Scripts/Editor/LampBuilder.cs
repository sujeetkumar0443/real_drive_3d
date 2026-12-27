using System.IO;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_42 street lamps: the lamp mesh and material, and the second instanced mesh with the night glow (a billboard at the lens and a warm pool on the road).
    /// <see cref="ApplyBatch"/> updates World_Test without regenerating the map (same positions, same colliders).
    /// </summary>
    public static class LampBuilder
    {
        const string MeshDir = "Assets/_Project/Art/Generated/Map", MaterialDir = "Assets/_Project/Materials/World";
        public const string LampsEntry = "Lamps", GlowEntry = "LampGlow";

        public static (Mesh lamp, Mesh glow, Material lampMat, Material glowMat) BuildAssets(float height)
        {
            var lamp = Save(MapMeshBuilder.BuildLampMesh(height), $"{MeshDir}/PLACEHOLDER_Lamp.asset");
            var warm = new Color32(255, 255, 255, 255);
            var q = new GlowQuads();
            Vector3 lens = MapMeshBuilder.LampLensPosition(height);
            q.Billboard(lens, 1.1f, warm);
            q.Flat(new Vector3(0f, 0.06f, 3.2f), 7.5f, 5.5f, new Color32(255, 255, 255, 180));   // light pool: along the road x, across it z
            var glow = Save(q.ToMesh("LampGlow", 1.2f), $"{MeshDir}/LampGlow.asset");

            var lampMat = Mat("Lamp", Shader.Find("RealDrive/PlaceholderLit"));
            lampMat.SetFloat("_Mode", 0f); lampMat.SetColor("_BaseColor", Color.white); lampMat.SetColor("_EmissionColor", new Color(1.7f, 1.33f, 0.93f)); lampMat.SetFloat("_EmissionDay", 0f); lampMat.SetFloat("_Smoothness", 0.35f); lampMat.enableInstancing = true;
            var glowMat = Mat("LampGlow", Shader.Find("RealDrive/Glow"));
            glowMat.SetColor("_BaseColor", new Color(1f, 0.78f, 0.55f)); glowMat.SetFloat("_DayStrength", 0f); glowMat.SetFloat("_NightStrength", 0.8f); glowMat.SetFloat("_Forward", 0.45f); glowMat.SetFloat("_OneSided", 0f); glowMat.enableInstancing = true;
            return (lamp, glow, lampMat, glowMat);
        }

        /// <summary>Batch: -executeMethod RealDrive.EditorTools.LampBuilder.ApplyBatch</summary>
        [MenuItem("Real Drive/World/Rebuild street lamps")]
        public static void ApplyBatch()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(MapGeneratorTool.SettingsPath);
            var assets = BuildAssets(cfg.lampHeight);
            AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            var instancer = Object.FindAnyObjectByType<PropInstancer>();
            var list = new System.Collections.Generic.List<PropInstancer.Entry>();
            PropInstancer.Entry lamps = null;
            foreach (var e in instancer.Entries)
            {
                if (e.name == GlowEntry) continue;
                if (e.name == LampsEntry) { e.mesh = assets.lamp; e.material = assets.lampMat; lamps = e; }
                list.Add(e);
            }
            if (lamps == null) throw new System.InvalidOperationException("no Lamps entry in the PropInstancer");
            list.Add(new PropInstancer.Entry { name = GlowEntry, mesh = assets.glow, material = assets.glowMat, maxDistance = lamps.maxDistance, batches = lamps.batches, nightOnly = true });
            instancer.Configure(list.ToArray());
            EditorUtility.SetDirty(instancer);

            var heads = new System.Collections.Generic.List<Vector3>();
            foreach (var b in lamps.batches) foreach (var m in b.matrices) heads.Add(m.MultiplyPoint3x4(MapMeshBuilder.LampLightPosition(cfg.lampHeight)));
            var map = new SerializedObject(Object.FindAnyObjectByType<MapRoot>());
            var p = map.FindProperty("lampHeads"); p.arraySize = heads.Count;
            for (int i = 0; i < heads.Count; i++) p.GetArrayElementAtIndex(i).vector3Value = heads[i];
            map.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/lamp42_setup.txt", $"lamps {heads.Count}; lamp mesh {assets.lamp.triangles.Length / 3} triangles; glow mesh {assets.glow.triangles.Length / 3} triangles\n");
        }

        static Material Mat(string name, Shader shader)
        {
            string path = $"{MaterialDir}/{name}.mat";
            Directory.CreateDirectory(MaterialDir);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh Save(Mesh m, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { m.name = existing.name; existing.Clear(); EditorUtility.CopySerialized(m, existing); Object.DestroyImmediate(m); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
