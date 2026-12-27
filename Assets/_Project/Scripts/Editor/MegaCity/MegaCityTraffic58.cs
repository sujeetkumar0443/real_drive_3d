using System;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using RealDrive.Traffic;
using RealDrive.Core;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_58: the traffic's lane graph with inner lanes, and the materials that can fade.</summary>
    public static class MegaCityTraffic58
    {
        public const string GraphPath = "Assets/_Project/Data/World/LaneGraphTraffic_MegaCity.asset";
        /// <summary>Cars in the scene: the 33 models and 15 of them a second time (same meshes and materials).</summary>
        public const int PoolCars = 48;

        /// <summary>Needs the open city scene: every inner lane and connector is tested against its colliders.</summary>
        public static LaneGraphData BuildGraph(RoadNetworkData net, LaneGraphData driving, StringBuilder log)
        {
            int refused = 0, apron = MegaCityRoads.ApronIndex(net);
            bool Fits(Lane l)
            {
                if (l.segment == apron && !l.isConnector) return false;
                for (float s = 0f; ; s += 1f)
                {
                    float at = Mathf.Min(s, l.Length); var q = l.PointAt(at); var p = new Vector3(q.x, l.HeightAt(at), q.y);
                    if (!MegaCityRoads.Surface(p, out var hit, out var type) || type != SurfaceType.Asphalt || Mathf.Abs(hit.point.y - p.y) > 0.3f || MegaCityRoads.SideClearance(p, MegaCityRoads.LaneClearance, out _) < MegaCityRoads.LaneClearance)
                    { refused++; log.AppendLine($"  no inner {(l.isConnector ? $"way at node {l.junction}" : $"lane on road {l.segment}")}: ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) {type}"); return false; }
                    if (s >= l.Length) return true;
                }
            }
            var g = InnerLaneBuilder.Extend(net, driving, Fits); var inner = g.lanes.Skip(driving.lanes.Length).Where(l => !l.isConnector).ToArray(); float km = inner.Sum(l => l.Length) / 1000f, all = driving.lanes.Where(l => !l.isConnector).Sum(l => l.Length) / 1000f;
            log.AppendLine($"INNER LANES: {inner.Length} lanes, {km:0.0} km beside {all:0.0} km of outer lanes, {g.lanes.Length - driving.lanes.Length - inner.Length} new ways through junctions, {refused} tests refused");
            var old = AssetDatabase.LoadAssetAtPath<LaneGraphData>(GraphPath); g.name = Path.GetFileNameWithoutExtension(GraphPath);
            if (old == null) { AssetDatabase.CreateAsset(g, GraphPath); old = g; } else { EditorUtility.CopySerialized(g, old); UnityEngine.Object.DestroyImmediate(g); EditorUtility.SetDirty(old); }
            AssetDatabase.SaveAssets(); old.Prepare(); return old;
        }

        /// <summary>The shared far paints of the cars can fade (keyword of RealDrive/PlaceholderLit).</summary>
        public static void FadingPaints(TrafficCar[] cars, StringBuilder log)
        {
            var mats = cars.Where(c => c.model != null).SelectMany(c => c.model.lodPaint).Where(m => m != null).Distinct().ToArray();
            foreach (var m in mats) { m.EnableKeyword("_RD_FADE"); EditorUtility.SetDirty(m); }
            log.AppendLine($"FADE: {mats.Length} far paints");
        }

        /// <summary>Stepped traffic in the open city scene (real colliders, signals and parked cars), without play mode. Returns the probe; `each` runs after every step.</summary>
        public static TrafficProbe Simulate(Vector2 player, Vector2 look, float seconds, float density, float darkness, out TrafficManager tm, Action<float> each = null)
        {
            var source = UnityEngine.Object.FindAnyObjectByType<TrafficManager>(FindObjectsInactive.Include); var root = UnityEngine.Object.Instantiate(source.gameObject); root.name = "sim58"; tm = root.GetComponent<TrafficManager>(); source.gameObject.SetActive(false);
            var observer = new GameObject("observer58").transform; observer.SetParent(root.transform); observer.position = new Vector3(player.x, 0.5f, player.y); WorldRules.Active = UnityEngine.Object.FindAnyObjectByType<CityWorld>();
            tm.SimBegin(); tm.SetDensity(density); var field = root.GetComponent<ParkedCarField>(); var sim = tm;
            var prints = field == null ? new Footprint[0] : field.Cars.Select(c => { var b = sim.PoolCar(field.Fleet[c.model]).GetComponent<BoxCollider>(); return Footprint.Of(c.pos, c.yaw, b.center.x, b.center.z, b.size.x, b.size.z); }).ToArray();
            var probe = new TrafficProbe(tm, prints); int steps = Mathf.RoundToInt(seconds / 0.02f);
            for (int k = 0; k < steps; k++) { tm.SimStep(0.02f, observer, look, darkness); if (k % 10 == 0 && k > 500) probe.Sample(0.2f); each?.Invoke(k * 0.02f); }
            probe.End(); return probe;
        }

        /// <summary>Cars and people together.</summary>
        public static TrafficProbe SimulateBoth(Vector2 player, Vector2 look, float seconds, float density, float hours, float darkness, out TrafficManager tm, out CrowdProbe people)
        {
            CrowdProbe crowd = null; TrafficManager now = null; var probe = Simulate(player, look, seconds, density, darkness, out tm, t => { if (crowd == null) { now = TrafficManager.Instance; crowd = StartCrowd(now.transform); } crowd.Step(0.02f, now, player, look, hours, darkness, player, 0f, look.normalized); }); people = crowd; return probe;
        }

        public static float Seconds => float.TryParse(Environment.GetEnvironmentVariable("RD_P58_SECONDS"), out float s) ? s : 300f;

        public static void EndSimulation(TrafficManager tm)
        {
            UnityEngine.Object.DestroyImmediate(tm.gameObject); WorldRules.Active = null;
            foreach (var t in UnityEngine.Object.FindObjectsByType<TrafficManager>(FindObjectsInactive.Include)) t.gameObject.SetActive(true);
        }

        /// <summary>What the people did in a stepped simulation.</summary>
        public sealed class CrowdProbe
        {
            public CrowdManager crowd; public int crossed, onRoadSamples, touched, nearInView, most; public float closest = 99f; public double active, ahead, visible; public int samples; public readonly System.Collections.Generic.List<string> events = new System.Collections.Generic.List<string>();
            readonly System.Collections.Generic.HashSet<CrowdPerson> _on = new System.Collections.Generic.HashSet<CrowdPerson>(); int _step;
            public void Step(float dt, TrafficManager tm, Vector2 player, Vector2 look, float hours, float dark, Vector2 car, float kmh, Vector2 carForward)
            {
                look.Normalize(); Vector2 eye = player - look * 8f; crowd.Tick(dt, player, eye, look, hours, dark, true, car, kmh, 3f, carForward); if (++_step % 5 != 0) return; samples++; active += crowd.ActiveCount; most = Mathf.Max(most, crowd.ActiveCount);
                for (int i = 0; i < crowd.ActiveCount; i++)
                {
                    var p = crowd.Active(i); if (Vector2.Dot(p.Position2 - player, carForward) > 0f) ahead++; if (CrowdRules.InViewWithin(p.Position2, eye, look, 45f, CrowdRules.DrawDistance)) visible++; if (!p.OnRoad) { _on.Remove(p); continue; } if (_on.Add(p)) crossed++; onRoadSamples++;
                    for (int k = 0; k < tm.ActiveCount; k++) { var c = tm.ActiveAt(k); Vector2 rel = p.Position2 - new Vector2(c.at.x, c.at.z); if (rel.sqrMagnitude > 100f) continue; float r = c.yaw * Mathf.Deg2Rad; Vector2 f = new Vector2(Mathf.Sin(r), Mathf.Cos(r)); float along = Mathf.Abs(Vector2.Dot(rel, f)) - c.HalfLength, side = Mathf.Abs(rel.x * f.y - rel.y * f.x) - 0.95f, d = Mathf.Max(along, side); closest = Mathf.Min(closest, d); if (d < 0.15f) { touched++; if (events.Count < 12) events.Add($"TOUCH crossing {p.Crossing} at ({p.Position2.x:0}, {p.Position2.y:0}) car {c.name} v {c.v:0.0} lane {c.lane} {(tm.Graph.lanes[c.lane].isConnector ? "way" : "road")} s {c.s:0.0} gap {d:0.0} stop {c.stop}"); } }
                }
            }
        }

        /// <summary>The crowd of the scene for a stepped simulation (after Simulate has made its traffic).</summary>
        public static CrowdProbe StartCrowd(Transform parent)
        {
            var source = UnityEngine.Object.FindAnyObjectByType<CrowdManager>(); var o = UnityEngine.Object.Instantiate(source.gameObject, parent); var probe = new CrowdProbe { crowd = o.GetComponent<CrowdManager>() }; probe.crowd.BuildPool(); probe.crowd.LogicOnly = true;
            probe.crowd.Appeared = (p, d, seen, fill) => { if (seen && !fill && d < CrowdRules.NoSpawnViewRange) probe.nearInView++; }; return probe;
        }

        /// <summary>-executeMethod ...SimBatch: 4 places, 5 minutes each; Logs/p58_sim.txt.</summary>
        public static void SimBatch()
        {
            var log = new StringBuilder();
            try
            {
                EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single);
                foreach (var (name, x, z) in new[] { ("downtown", -250f, 110f), ("stadium", 290f, -290f), ("beach", -650f, -330f), ("airport", -1000f, 530f) })
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew(); var p = SimulateBoth(new Vector2(x, z), Vector2.up, Seconds, 1f, 12f, 0f, out var tm, out var people);
                    log.AppendLine($"SIM {name}: cars {tm.ActiveCount}, moving share {p.AverageShare:0.00} (worst minute {p.MinWindowShare:0.00}), overlaps {p.OverlapMovingMoving} moving / {p.OverlapMovingParked} parked, crooked {p.CrookedEvents}, off lane {p.OffLaneEvents}, removed as stuck {tm.StuckRemoved}, longest stop without red {p.LongestNotRed:0} s, took {clock.Elapsed.TotalSeconds:0} s");
                    log.AppendLine($"   PEOPLE active {people.active / people.samples:0.0} (most {people.most}), ahead {people.ahead / System.Math.Max(1, people.active):0.00}, in the picture {people.visible / people.samples:0.0}, crossings begun {people.crossed}, closest car {people.closest:0.0} m, touched {people.touched}, appeared near in view {people.nearInView}"); foreach (var e in people.events) log.AppendLine("   " + e);
                    foreach (var e in p.Events.Take(25)) log.AppendLine("   " + e);
                    foreach (var s in p.Stops.Where(s => s.unexplained > 15f).OrderByDescending(s => s.unexplained).Take(8)) log.AppendLine($"   stop {s.seconds:0} s, unexplained {s.unexplained:0} s, {s.why}, junction {s.junction}, lane {s.lane}, car {s.car} at ({s.at.x:0}, {s.at.y:0})");
                    EndSimulation(tm);
                }
                File.WriteAllText("Logs/p58_sim.txt", log.ToString()); EditorApplication.Exit(0);
            }
            catch (Exception e) { File.WriteAllText("Logs/p58_sim.txt", log + "\nFAILED " + e); EditorApplication.Exit(1); }
        }

        /// <summary>-executeMethod ...QueueBatch: how long cars stand in front of the junctions without lights (traffic 0.8, 3 minutes each); Logs/p58_queue.txt.</summary>
        public static void QueueBatch()
        {
            var log = new StringBuilder();
            try
            {
                EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single);
                foreach (var (x, z) in new[] { (-640f, 600f), (-885f, 120f), (-565f, 544f) })
                {
                    var stand = new System.Collections.Generic.Dictionary<int, float>(); var waits = new System.Collections.Generic.List<float>(); int node = -1, before = 0; float next = 0f; TrafficManager sim = null;
                    // the observer stands 45 m beside the junction
                    var p = Simulate(new Vector2(x + 30f, z - 30f), new Vector2(-1f, 1f), 180f, 0.8f, 0f, out var tm, t =>
                    {
                        if (sim == null) { sim = TrafficManager.Instance; var js = sim.Graph.junctions; node = Enumerable.Range(0, js.Length).Where(i => js[i].degree >= 3 && !js[i].signalised).OrderBy(i => (js[i].position - new Vector2(x, z)).sqrMagnitude).First(); }
                        if (t < next) return; next = t + 0.1f; if (t < 20f) { before = sim.JunctionPasses[node]; return; }
                        for (int i = 0; i < sim.PoolSize; i++)
                        {
                            var c = sim.PoolCar(i); bool here = c != null && c.lane >= 0 && c.gameObject.activeInHierarchy && !sim.Graph.lanes[c.lane].isConnector && sim.Graph.lanes[c.lane].junction == node; stand.TryGetValue(i, out float s);
                            if (here) { stand[i] = s + (c.v < 0.5f ? 0.1f : 0f); } else if (stand.ContainsKey(i)) { waits.Add(s); stand.Remove(i); }
                        }
                    });
                    waits.AddRange(stand.Values.Where(v => v > 10f)); waits.Sort(); int n = Mathf.Max(1, waits.Count);
                    log.AppendLine($"QUEUE ({x:0}, {z:0}) node {node}: claims run out {tm.ClaimsLost}, passed {(tm.JunctionPasses[node] - before) / 2.67f:0.0} a minute, standing time mean {waits.Sum() / n:0.0} s, 9 of 10 under {(waits.Count > 0 ? waits[(int)(n * 0.9f)] : 0f):0} s, longest {waits.LastOrDefault():0} s, cars {waits.Count}, overlaps {p.OverlapMovingMoving}, stuck removed {tm.StuckRemoved}");
                    foreach (var e in p.Events.Take(8)) log.AppendLine("   " + e);
                    foreach (var s in p.Stops.Where(s => s.unexplained > 8f).OrderByDescending(s => s.unexplained).Take(12)) log.AppendLine($"   stop {s.seconds:0} s, unexplained {s.unexplained:0} s, {s.why}, junction {s.junction}, lane {s.lane}, car {s.car} at ({s.at.x:0}, {s.at.y:0})");
                    EndSimulation(tm); File.WriteAllText("Logs/p58_queue.txt", log.ToString());
                }
                EditorApplication.Exit(0);
            }
            catch (Exception e) { File.WriteAllText("Logs/p58_queue.txt", log + "\nFAILED " + e); EditorApplication.Exit(1); }
        }

        /// <summary>Ground kinds of the city, one byte per metre (0 none, 1 asphalt, 2 other, 3 something solid stands there), seen from 2.5 m above the street level near it.</summary>
        public static void GroundBatch()
        {
            try
            {
                EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); const int X0 = -1450, X1 = 700, Z0 = -700, Z1 = 850; var data = new byte[(X1 - X0) * (Z1 - Z0)];
                for (int z = Z0; z < Z1; z++) for (int x = X0; x < X1; x++)
                {
                    byte b = 0; if (Physics.Raycast(new Vector3(x + 0.5f, 5f, z + 0.5f), Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)) { var m = hit.collider.GetComponent<SurfaceMarker>(); b = MegaCityRoads.IsSolid(hit.collider) ? (byte)3 : m != null && m.Surface == SurfaceType.Asphalt ? (byte)1 : (byte)2; }
                    data[(z - Z0) * (X1 - X0) + x - X0] = b;
                }
                File.WriteAllBytes("Logs/p58_ground.bin", data); EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        /// <summary>Facts for the parked cars: free asphalt beside the lanes and the triangles of the pack's car parks with their picture coordinates.</summary>
        public static void RoomBatch()
        {
            var sb = new StringBuilder();
            try
            {
                EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); g.Prepare();
                foreach (var l in g.lanes)
                {
                    if (l.isConnector) continue; sb.Append($"L {l.id} {l.segment} {net.WidthOf(l.segment)}");
                    for (float s = 0f; s <= l.Length; s += 4f) { var q = l.PointAt(s); var d = l.DirectionAt(s); float free = 0f; for (float r = 0.25f; r < 9f; r += 0.25f) { var o = q + new Vector2(d.y, -d.x) * r; if (!MegaCityRoads.Surface(new Vector3(o.x, l.HeightAt(s), o.y), out var hit, out var type) || type != SurfaceType.Asphalt || Mathf.Abs(hit.point.y - l.HeightAt(s)) > 0.1f) break; free = r; } sb.Append($" {free}"); }
                    sb.AppendLine();
                }
                foreach (var m in AssetDatabase.LoadAllAssetsAtPath("Assets/_Project/Art/Generated/MegaCity/CityMeshes.asset").OfType<Mesh>().Where(m => m.name.Contains("Parking_Lot")))
                { var v = m.vertices; var uv = m.uv; var t = m.triangles; for (int i = 0; i < t.Length; i += 3) { sb.Append("P"); for (int k = 0; k < 3; k++) sb.Append($" {v[t[i + k]].x:0.00} {v[t[i + k]].y:0.00} {v[t[i + k]].z:0.00} {uv[t[i + k]].x:0.000} {uv[t[i + k]].y:0.000}"); sb.AppendLine(); } }
                File.WriteAllText("Logs/p58_room.txt", sb.ToString()); EditorApplication.Exit(0);
            }
            catch (Exception e) { File.WriteAllText("Logs/p58_room.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        /// <summary>-executeMethod RealDrive.EditorTools.MegaCityTraffic58.InstallBatch: traffic (and parked cars) of the city again; places, levels and people stay.</summary>
        public static void InstallBatch()
        {
            var log = new StringBuilder();
            try { MegaCitySystems.TrafficOnly(log); File.WriteAllText("Logs/p58_traffic.txt", log.ToString()); EditorApplication.Exit(0); }
            catch (Exception e) { File.WriteAllText("Logs/p58_traffic.txt", log + "\nFAILED " + e); Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
