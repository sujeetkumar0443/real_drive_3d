using System.IO;
using System.Text;
using RealDrive.Crowd;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_38: bakes the sidewalk path asset from the road network + layout and rebuilds the "Crowd" object in World_Test. Batch: -executeMethod RealDrive.EditorTools.CrowdSetup.RunBatch</summary>
    public static class CrowdSetup
    {
        public const string PathAsset = "Assets/_Project/Data/World/CrowdPaths_Default.asset";

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CrowdSetup failed: " + e); File.WriteAllText("Logs/crowd_setup_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Crowd/Setup crowd in World_Test")]
        public static void Run()
        {
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath);
            var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(MapGeneratorTool.SettingsPath);
            if (net == null || cfg == null) throw new System.InvalidOperationException("Generate the map first.");
            var geo = RoadGeometryBuilder.Build(net, cfg, new MapGeometry(net.mapHalfSize, cfg.chunkSize));
            var layout = MapLayoutGenerator.Generate(net, cfg, geo, net.seed);
            var built = CrowdPathBuilder.Build(net, cfg, geo, layout);
            var data = AssetDatabase.LoadAssetAtPath<CrowdPathData>(PathAsset);
            if (data == null) { data = ScriptableObject.CreateInstance<CrowdPathData>(); AssetDatabase.CreateAsset(data, PathAsset); }
            data.Set(built); Object.DestroyImmediate(built);
            EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();

            var prefabs = new GameObject[CrowdRules.ModelCount];
            for (int i = 0; i < prefabs.Length; i++) prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(i));
            var scene = EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            var old = GameObject.Find("Crowd"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Crowd");
            var mgr = root.AddComponent<CrowdManager>();
            mgr.Configure(data, prefabs);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);

            int pts = data.points.Length; float total = data.TotalLength;
            var sb = new StringBuilder();
            sb.AppendLine($"chains {data.ChainCount} (closed {System.Array.FindAll(data.chainClosed, c => c).Length}), points {pts}, total length {total:0} m, POIs {data.PoiCount} (bus {Count(data, 0)}, shop {Count(data, 1)}, bench {Count(data, 2)}, landmark {Count(data, 3)}), hash {data.bakedHash}");
            File.WriteAllText("Logs/crowd_setup.txt", sb.ToString());
            Debug.Log("[RealDrive] " + sb);
        }

        static int Count(CrowdPathData d, byte k) { int n = 0; foreach (var b in d.poiKind) if (b == k) n++; return n; }
    }
}
