using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Repeatable traffic set-up for World_Test: bakes the lane graph asset from the road network, builds the traffic lights (SignalBuilder),
    /// and rebuilds the "Traffic" object (manager + one inactive pooled instance of every usable car prefab + signal heads).
    /// Menu: Real Drive > Traffic > Setup traffic in World_Test. Poll flag: Logs/rd_traffic_setup.flag.
    /// </summary>
    [InitializeOnLoad]
    public static class TrafficSetup
    {
        /// <summary>The seed the map generator used (the layout depends on it).</summary>
        static int MapSeed(RoadNetworkData net) => net.seed;
        const string GraphPath = "Assets/_Project/Data/World/LaneGraph_Default.asset";
        static double _next;
        static TrafficSetup() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_traffic_setup.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Run(); File.WriteAllText("Logs/rd_traffic_setup_done.txt", "ok"); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] Traffic setup failed: " + e); File.WriteAllText("Logs/rd_traffic_setup_done.txt", "FAILED " + e.Message); }
        }

        [MenuItem("Real Drive/Traffic/Setup traffic in World_Test")]
        public static void Run()
        {
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath);
            var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(MapGeneratorTool.SettingsPath);
            if (net == null || cfg == null) throw new System.InvalidOperationException("Generate the map first (Real Drive > Generate Map).");

            // ---- lane graph asset ----
            var built = LaneGraphBuilder.Build(net, cfg);
            var graph = AssetDatabase.LoadAssetAtPath<LaneGraphData>(GraphPath);
            if (graph == null) { graph = ScriptableObject.CreateInstance<LaneGraphData>(); AssetDatabase.CreateAsset(graph, GraphPath); }
            graph.lanes = built.lanes; graph.junctions = built.junctions; graph.rightHandTraffic = true;
            EditorUtility.SetDirty(graph);
            Object.DestroyImmediate(built);
            graph.Prepare();

            // ---- materials ----
            Directory.CreateDirectory(TrafficCarBuilder.MaterialDir);
            var signalSet = SignalBuilder.BuildAssets();
            var headOff = TrafficCarBuilder.SharedLightMaterial("Head_Off"); var headOn = TrafficCarBuilder.SharedLightMaterial("Head_On");
            var brakeOff = TrafficCarBuilder.SharedLightMaterial("Brake_Off"); var brakeDim = TrafficCarBuilder.SharedLightMaterial("Brake_Dim"); var brakeOn = TrafficCarBuilder.SharedLightMaterial("Brake_On");
            AssetDatabase.SaveAssets();

            // ---- scene ----
            var scene = EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            var old = GameObject.Find("Traffic"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("Traffic");
            var manager = root.AddComponent<TrafficManager>();

            var cars = new List<TrafficCar>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                inst.SetActive(false);
                var car = inst.GetComponent<TrafficCar>();
                if (car != null) cars.Add(car);
            }

            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            var res = RoadGeometryBuilder.Build(net, cfg, geo);
            var heads = SignalBuilder.Place(root.transform, signalSet, net, cfg, res, graph);
            manager.Configure(graph, cars.ToArray(), heads.ToArray(), new Material[4], headOff, headOn, brakeOff, brakeDim, brakeOn);
            manager.SetSignals(heads.ToArray());

            // ---- PROMPT_37: parked cars ----
            var instancerComp = root.AddComponent<CarBatchRenderer>();
            var layout = MapLayoutGenerator.Generate(net, cfg, res, MapSeed(net));
            // parked fleet: every pool model that fits the parking strip (no utility vehicles; both LOD meshes needed)
            var candidates = new List<int>(); var sizes = new List<ParkedModel>();
            for (int i = 0; i < cars.Count; i++)
            {
                var m = cars[i].model;
                if (m == null || m.lod1 == null || m.lod2 == null || TrafficVariety.IsUtility(m.modelId)) continue;
                var box = cars[i].GetComponent<BoxCollider>();
                if (box.size.x > ParkedCarPlanner.MaxWidth) continue;
                candidates.Add(i);
                sizes.Add(new ParkedModel { width = box.size.x, length = box.size.z, side = box.center.x, ahead = box.center.z });
            }
            var fleet = candidates.ToArray();
            var parked = ParkedCarPlanner.Plan(net, res, layout, MapSeed(net), sizes.ToArray(), TrafficPaint.Palette.Length);
            var field = root.AddComponent<ParkedCarField>();
            field.Configure(parked.ToArray(), fleet, instancerComp, manager);
            var fsb = new StringBuilder();
            foreach (int f in fleet) fsb.Append(cars[f].model.modelId).Append(' ');
            File.WriteAllText("Logs/parked37_setup.txt", $"parked cars {parked.Count}; fleet {fleet.Length}: {fsb}\n");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            var sb = new StringBuilder();
            int roadLanes = graph.RoadLaneCount();
            int signalised = 0; foreach (var jn in graph.junctions) if (jn.signalised) signalised++;
            sb.AppendLine($"lane graph: {graph.lanes.Length} lanes ({roadLanes} road, {graph.lanes.Length - roadLanes} connectors), {graph.junctions.Length} junctions ({signalised} signalised), hash {graph.ContentHash()}");
            sb.AppendLine($"pool: {cars.Count} car prefabs; {heads.Count} signal heads");
            File.WriteAllText("Logs/traffic_setup.txt", sb.ToString());
            Debug.Log("[RealDrive] Traffic set up.\n" + sb);
        }


    }
}
