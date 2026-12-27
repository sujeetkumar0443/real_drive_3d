using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_39: steps the real TrafficManager of World_Test in five places (no play mode, scene not saved) and writes what it measures.
    /// Batch: -executeMethod RealDrive.EditorTools.TrafficDiagnostic.RunBatch ; RD_DIAG=before|after names the file, RD_DIAG_MIN the simulated minutes (default 10).
    /// </summary>
    public static class TrafficDiagnostic
    {
        const float Step = 0.02f, SampleEvery = 0.2f;

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] TrafficDiagnostic failed: " + e); File.WriteAllText("Logs/traffic39_diag_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        static List<(string name, Vector2 pos)> Places()
        {
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath);
            var list = new List<(string, Vector2)> { ("downtown", new Vector2(0f, 40f)) };
            foreach (var (name, d) in new[] { ("commercial", District.Commercial), ("residential", District.Residential), ("industrial", District.Industrial) })
            {
                // the middle of the district: the street node with the most street nodes of the same district within 150 m
                Vector2 best = default; int bestN = -1;
                foreach (var a in net.nodes)
                {
                    if (DistrictMap.Of(a.pos) != d) continue;
                    int c = 0; foreach (var b in net.nodes) if (DistrictMap.Of(b.pos) == d && (b.pos - a.pos).sqrMagnitude < 150f * 150f) c++;
                    if (c > bestN) { bestN = c; best = a.pos; }
                }
                list.Add((name, best));
            }
            float longest = -1f; Vector2 hw = default;
            for (int i = 0; i < net.segments.Count; i++)
            {
                if (net.segments[i].kind != RoadKind.Highway) continue;
                var line = net.Centerline(i);
                if (line.Length > longest) { longest = line.Length; hw = line.PointAt(line.Length * 0.5f); }
            }
            list.Add(("highway", hw));
            return list;
        }

        /// <summary>Footprints of the baked parked cars with the real size of each model.</summary>
        public static Footprint[] ParkedFootprints(TrafficManager tm, ParkedCarField field)
        {
            if (field == null) return new Footprint[0];
            var cars = field.Cars; var res = new Footprint[cars.Length];
            for (int i = 0; i < cars.Length; i++)
            {
                var car = tm.PoolCar(field.Fleet[Mathf.Clamp(cars[i].model, 0, field.Fleet.Length - 1)]);
                var box = car.GetComponent<BoxCollider>();
                res[i] = Footprint.Of(cars[i].pos, cars[i].yaw, box.center.x, box.center.z, box.size.x, box.size.z);
            }
            return res;
        }

        static void Run()
        {
            Directory.CreateDirectory("Logs");
            string tag = System.Environment.GetEnvironmentVariable("RD_DIAG"); if (string.IsNullOrEmpty(tag)) tag = "before";
            if (!float.TryParse(System.Environment.GetEnvironmentVariable("RD_DIAG_MIN"), out float minutes) || minutes <= 0f) minutes = 10f;
            var sb = new StringBuilder();
            sb.AppendLine($"PROMPT_39 traffic diagnostic ({tag}): {minutes} simulated minutes per place, step {Step} s, sample {SampleEvery} s, noon");
            bool staticDone = false;
            foreach (var (name, pos) in Places())
            {
                EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
                var tm = Object.FindAnyObjectByType<TrafficManager>();
                var field = Object.FindAnyObjectByType<ParkedCarField>();
                if (tm == null) throw new System.Exception("no TrafficManager in the scene");
                var observer = new GameObject("DiagObserver").transform;
                observer.position = new Vector3(pos.x, 0.5f, pos.y);
                tm.SimBegin();
                var parked = ParkedFootprints(tm, field);
                if (!staticDone) { staticDone = true; Static(sb, tm, field, parked); }
                var probe = new TrafficProbe(tm, parked);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                int steps = Mathf.RoundToInt(minutes * 60f / Step), every = Mathf.RoundToInt(SampleEvery / Step);
                double cars = 0;
                for (int k = 0; k < steps; k++)
                {
                    // the camera looks another way every 20 s, so cars can appear on every side
                    int look = (int)(k * Step / 20f) % 4;
                    var fwd = look == 0 ? Vector2.up : look == 1 ? Vector2.right : look == 2 ? Vector2.down : Vector2.left;
                    tm.SimStep(Step, observer, fwd);
                    if (k % every == 0 && k * Step > 10f) probe.Sample(SampleEvery);
                    cars += tm.ActiveCount;
                }
                probe.End();
                sb.AppendLine();
                sb.AppendLine($"==== {name} at ({pos.x:0},{pos.y:0}) district {DistrictMap.Of(pos)}: target {tm.TargetCars} cars, on average {cars / steps:0.0} active (capacity {tm.MaxCapacity}); {watch.Elapsed.TotalMilliseconds / steps:0.000} ms per step");
                probe.Report(sb, minutes);
                sb.AppendLine($"junction entries at traffic lights: green {tm.SignalEntries[2]}, yellow {tm.SignalEntries[1]}, red {tm.SignalEntries[0]}");
                sb.AppendLine("events:");
                foreach (var e in probe.Events) sb.AppendLine("    " + e);
                File.WriteAllText($"Logs/traffic39_diag_{tag}.txt", sb.ToString());
            }
            EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            Debug.Log("[RealDrive] traffic diagnostic\n" + sb);
        }

        /// <summary>The parked cars do not move: overlaps, clearance to the road and lots are checked once.</summary>
        static void Static(StringBuilder sb, TrafficManager tm, ParkedCarField field, Footprint[] parked)
        {
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath);
            var lines = new Polyline2D[net.segments.Count];
            for (int i = 0; i < lines.Length; i++) lines[i] = net.Centerline(i);
            float movingHalf = 0f, maxW = 0f, maxL = 0f;
            for (int i = 0; i < tm.PoolSize; i++) { var b = tm.PoolCar(i).GetComponent<BoxCollider>(); maxW = Mathf.Max(maxW, b.size.x); maxL = Mathf.Max(maxL, b.size.z); movingHalf += b.size.x * 0.5f / tm.PoolSize; }
            int pp = 0, onRoad = 0, inLane = 0; var examples = new List<string>();
            for (int i = 0; i < parked.Length; i++)
            {
                for (int j = i + 1; j < parked.Length; j++)
                    if ((parked[i].c - parked[j].c).sqrMagnitude < 49f && Footprint.Penetration(parked[i], parked[j]) > TrafficProbe.OverlapDepth) { pp++; if (examples.Count < 8) examples.Add($"parked {i} and {j} overlap at ({parked[i].c.x:0},{parked[i].c.y:0})"); }
                var f = parked[i]; var right = new Vector2(f.f.y, -f.f.x);
                float nearest = float.MaxValue; float half = 5f; int seg = -1;
                for (int k = 0; k < 4; k++)
                {
                    var corner = f.c + f.f * (k < 2 ? f.hl : -f.hl) + right * (k % 2 == 0 ? f.hw : -f.hw);
                    for (int s = 0; s < lines.Length; s++)
                    {
                        float d = lines[s].DistanceTo(corner) - net.HalfWidth(net.segments[s].kind);
                        if (d < nearest) { nearest = d; seg = s; half = net.HalfWidth(net.segments[s].kind); }
                    }
                }
                float inner = nearest + half;       // distance of the closest corner from the centre line
                float lane = net.LaneOffset(seg >= 0 ? net.segments[seg].kind : RoadKind.Street);
                if (nearest < -ParkedCarPlanner.EdgeLineFromKerb) onRoad++;     // over the painted edge line
                if (seg >= 0 && nearest < 0f && inner < lane + movingHalf) { inLane++; if (examples.Count < 16) examples.Add($"parked {i} at ({f.c.x:0},{f.c.y:0}) reaches to {inner:0.00} m from the centre of segment {seg}: a moving car of average width needs up to {lane + movingHalf:0.00} m"); }
            }
            sb.AppendLine($"parked cars: {parked.Length}; widest traffic car {maxW:0.00} m, longest {maxL:0.00} m, average half width {movingHalf:0.00} m");
            sb.AppendLine($"parked-parked overlaps > 0.5 m: {pp}; parked cars reaching over the painted edge line: {onRoad}; reaching into the path of a moving car: {inLane}");
            foreach (var e in examples) sb.AppendLine("    " + e);
            // parked cars that stand at an angle on (or right at) a road, and parked cars near the box cars of the lots
            var tans = new List<string>(); int crooked = 0;
            for (int i = 0; i < parked.Length; i++)
            {
                var f = parked[i]; var right = new Vector2(f.f.y, -f.f.x);
                for (int s = 0; s < lines.Length; s++)
                {
                    float d = lines[s].DistanceTo(f.c, out Vector2 dir) - net.HalfWidth(net.segments[s].kind);
                    float ang = Vector2.Angle(dir, f.f); if (ang > 90f) ang = 180f - ang;
                    if (ang <= 25f) continue;
                    float reach = 0f;
                    for (int k = 0; k < 4; k++) reach = Mathf.Min(reach, lines[s].DistanceTo(f.c + f.f * (k < 2 ? f.hl : -f.hl) + right * (k % 2 == 0 ? f.hw : -f.hw)) - net.HalfWidth(net.segments[s].kind));
                    if (reach < -0.1f) { crooked++; if (tans.Count < 12) tans.Add($"parked {i} at ({f.c.x:0},{f.c.y:0}) stands {ang:0} deg across segment {s} ({net.segments[s].kind}), {-reach:0.0} m onto the road"); break; }
                }
            }
            sb.AppendLine($"parked cars standing more than 25 deg across a road they reach onto: {crooked}");
            foreach (var e in tans) sb.AppendLine("    " + e);
        }
    }
}
