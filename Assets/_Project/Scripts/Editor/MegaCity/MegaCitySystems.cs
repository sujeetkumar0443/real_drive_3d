using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_55 steps 4-6: puts the game's systems in World_MegaCity: traffic pool, lit lenses on the pack's own traffic lights, parked cars, footpath walkers, the stops of the places and the player start.</summary>
    public static class MegaCitySystems
    {
        public const string PathAsset = "Assets/_Project/Data/World/CrowdPaths_MegaCity.asset", CatalogPath = "Assets/_Project/Resources/DestinationCatalog_MegaCity.asset", PlacesPath = "Documentation/CityPack/mega_places.json", SignalMeshes = "Assets/_Project/Art/Generated/MegaCity/CitySignals.asset", SpotsPath = "Assets/_Project/Data/World/MegaCitySpots.json";

        /// <summary>Poses taken from the pack's scene by the builder: where its cars, traffic lights and bus stops stand.</summary>
        [Serializable] public class Spots { public List<Pose> cars = new List<Pose>(), signals = new List<Pose>(), busStops = new List<Pose>(); }
        [Serializable] public struct Pose { public Vector3 pos; public float yaw; public string name; }

        public static void Install(StringBuilder log)
        {
            var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); var graph = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); graph.Prepare();
            var spots = JsonUtility.FromJson<Spots>(File.ReadAllText(SpotsPath));
            WorldRules.Active = UnityEngine.Object.FindAnyObjectByType<CityWorld>();   // the districts of this city, as in play
            var stops = Places(net, graph, log);
            Traffic(net, graph, spots, stops, log); Crowd(net, spots, stops, log); MegaCityCrossings.Bake(log);
            var root = UnityEngine.Object.FindAnyObjectByType<MapRoot>();
            var so = new SerializedObject(root); var dp = so.FindProperty("destinations"); if (dp != null) { root.GetType().GetMethod("SetDestinations")?.Invoke(root, new object[] { stops.entries }); EditorUtility.SetDirty(root); }
            Spawn(graph, log); WorldRules.Active = null;
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        }

        /// <summary>PROMPT_58: only the traffic root of the scene (pool, inner lanes, signals, parked cars).</summary>
        public static void TrafficOnly(StringBuilder log)
        {
            var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); var graph = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); graph.Prepare();
            WorldRules.Active = UnityEngine.Object.FindAnyObjectByType<CityWorld>();
            Traffic(net, graph, JsonUtility.FromJson<Spots>(File.ReadAllText(SpotsPath)), AssetDatabase.LoadAssetAtPath<DestinationCatalog>(CatalogPath), log); MegaCityCrossings.Bake(log); WorldRules.Active = null;
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        }

        /// <summary>PROMPT_58: footpaths, zebra crossings and the crowd of the scene again.</summary>
        public static void CrowdOnly(StringBuilder log)
        {
            var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); WorldRules.Active = UnityEngine.Object.FindAnyObjectByType<CityWorld>();
            Crowd(AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath), JsonUtility.FromJson<Spots>(File.ReadAllText(SpotsPath)), AssetDatabase.LoadAssetAtPath<DestinationCatalog>(CatalogPath), log); MegaCityCrossings.Bake(log); WorldRules.Active = null;
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        }

        // ================================================================ player start
        /// <summary>Beside the zoo on the avenue that leads north into the towers of downtown.</summary>
        public static readonly Vector2 SpawnNear = new Vector2(-212f, -400f), SpawnLook = new Vector2(-240f, -100f);
        static void Spawn(LaneGraphData g, StringBuilder log)
        {
            Lane best = null; float bs = 0f, bd = float.MaxValue; Vector2 want = (SpawnLook - SpawnNear).normalized;
            foreach (var l in g.lanes) { if (l.isConnector) continue; for (float s = 12f; s < l.Length - 40f; s += 2f) { if (Vector2.Dot(l.DirectionAt(s), want) < 0.7f) continue; float d = Vector2.Distance(l.PointAt(s), SpawnNear); if (d < bd) { bd = d; best = l; bs = s; } } }
            var p = best.PointAt(bs); var t = best.DirectionAt(bs); var o = GameObject.Find("PlayerSpawn"); if (o == null) throw new InvalidOperationException("PlayerSpawn is missing");
            o.transform.SetPositionAndRotation(new Vector3(p.x, best.HeightAt(bs) + 0.5f, p.y), Quaternion.Euler(0f, Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg, 0f));
            log.AppendLine($"SPAWN lane {best.id} road {best.segment} at {o.transform.position}, heading {o.transform.eulerAngles.y:0}");
        }

        // ================================================================ places
        public static bool Clear(Vector3 p, float r) { foreach (var c in Physics.OverlapSphere(p, r, ~0, QueryTriggerInteraction.Ignore)) if (MegaCityRoads.IsSolid(c) || c.name == "Trunks") return false; return true; }

        static DestinationCatalog Places(RoadNetworkData net, LaneGraphData g, StringBuilder log)
        {
            var json = (Dictionary<string, object>)MegaCityRoads.ParseJson(File.ReadAllText(PlacesPath)); var list = new List<DestinationEntry>(); int id = 0, apron = MegaCityRoads.ApronIndex(net);
            foreach (Dictionary<string, object> pl in (List<object>)json["places"])
            {
                id++; var c = ((List<object>)pl["center"]).Select(MegaCityRoads.F).ToArray(); var nr = ((List<object>)pl["nearestRoadPoint"]).Select(MegaCityRoads.F).ToArray();
                Vector2 centre = new Vector2(c[0], c[1]), near = new Vector2(nr[0], nr[1]); Lane best = null; float bs = 0f, bc = 90f; string why = "no kerb lane within reach";
                foreach (var l in g.lanes)
                {
                    if (l.isConnector || l.segment == apron || net.segments[l.segment].elevated) continue;
                    for (float s = 14f; s <= l.Length - 14f; s += 3f)
                    {
                        Vector2 p = l.PointAt(s), t = l.DirectionAt(s), right = new Vector2(t.y, -t.x); float cost = Vector2.Distance(p, near);
                        if (cost >= bc) continue;
                        if (Vector2.Dot(centre - p, right) < 3f && cost > 0f) { if (Vector2.Distance(centre, near) > 12f) continue; }
                        float y = l.HeightAt(s); if (Mathf.Abs(y) > 0.5f) continue;
                        // the stop ring is free, and so is the place on the kerb where the passenger stands
                        if (!Clear(new Vector3(p.x, y + 1.6f, p.y), 1.4f)) { why = "lane blocked"; continue; }
                        float k = RealDrive.Passengers.PassengerGeometry.KerbOffset(net, l.segment); Vector2 q = p + right * k;
                        if (!Clear(new Vector3(q.x, y + 1.1f, q.y), 0.6f)) { why = "kerb blocked"; continue; }
                        if (!MegaCityRoads.Surface(new Vector3(q.x, y, q.y), out var hit, out var type) || type == SurfaceType.Asphalt || Mathf.Abs(hit.point.y - y) > 0.4f) { why = "no kerb"; continue; }
                        bc = cost; best = l; bs = s;
                    }
                }
                string pid = (string)pl["id"], name = (string)pl["name"];
                if (best == null) { log.AppendLine($"PLACE SKIPPED {pid} ({name}): {why}"); continue; }
                var d = best.PointAt(bs); var dir = best.DirectionAt(bs);
                list.Add(new DestinationEntry { id = pid, displayName = name, mapId = id, kind = DestinationKind.Landmark, district = DistrictMap.Of(centre), landmark = LandmarkId.None, drop = new Vector3(d.x, best.HeightAt(bs), d.y), heading = Mathf.Repeat(Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 360f), buildingCenter = new Vector3(centre.x, 0f, centre.y), roadSegment = best.segment });
                log.AppendLine($"PLACE {pid}: stop ({d.x:0.0}, {d.y:0.0}) on road {best.segment}, {bc:0} m from the listed road point, {Vector2.Distance(d, centre):0} m from the centre, district {DistrictMap.Of(centre)}");
            }
            var cat = AssetDatabase.LoadAssetAtPath<DestinationCatalog>(CatalogPath); if (cat == null) { cat = ScriptableObject.CreateInstance<DestinationCatalog>(); AssetDatabase.CreateAsset(cat, CatalogPath); }
            cat.entries = list.ToArray(); EditorUtility.SetDirty(cat); return cat;
        }

        // ================================================================ traffic
        static void Traffic(RoadNetworkData net, LaneGraphData graph, Spots spots, DestinationCatalog stops, StringBuilder log)
        {
            var old = GameObject.Find("Traffic"); if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var root = new GameObject("Traffic"); var manager = root.AddComponent<TrafficManager>(); var cars = new List<TrafficCar>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir }))
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)), root.transform); inst.SetActive(false);
                var car = inst.GetComponent<TrafficCar>(); if (car != null) cars.Add(car);
            }
            int models = cars.Count, step = 0;      // PROMPT_58: some models twice, spread over the list; the parked fleet uses the first of each
            for (int i = 0; cars.Count < MegaCityTraffic58.PoolCars && i < models * 2; i++)
            {
                step = (step + 7) % models; if (cars[step].model == null || TrafficVariety.IsUtility(cars[step].model.modelId)) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(PrefabUtility.GetCorrespondingObjectFromSource(cars[step].gameObject), root.transform); inst.name += "_2"; inst.SetActive(false); cars.Add(inst.GetComponent<TrafficCar>());
            }
            MegaCityTraffic58.FadingPaints(cars.ToArray(), log); var lanes = MegaCityTraffic58.BuildGraph(net, graph, log);
            Material L(string n) => TrafficCarBuilder.SharedLightMaterial(n);
            var heads = Signals(root.transform, graph, spots, log);
            manager.Configure(lanes, cars.ToArray(), heads.ToArray(), new Material[4], L("Head_Off"), L("Head_On"), L("Brake_Off"), L("Brake_Dim"), L("Brake_On")); manager.SetSignals(heads.ToArray()); manager.SetDrivingGraph(graph);

            // parked cars stand where the pack's own cars stood (its models are not used)
            var batch = root.AddComponent<CarBatchRenderer>(); var fleet = new List<int>(); var size = new List<Vector3>(); var mid = new List<Vector3>();
            for (int i = 0; i < models; i++)
            {
                var m = cars[i].model; if (m == null || m.lod1 == null || m.lod2 == null || TrafficVariety.IsUtility(m.modelId)) continue;
                var b = cars[i].GetComponent<BoxCollider>(); if (b.size.x > ParkedCarPlanner.MaxWidth) continue; fleet.Add(i); size.Add(b.size); mid.Add(b.center);
            }
            var rng = new System.Random(5537); var parked = new List<ParkedCar>(); int moved = 0; float roadY = 0.04f; int last = -1;
            foreach (var c in spots.cars)
            {
                int f; do f = rng.Next(fleet.Count); while (f == last && fleet.Count > 1); last = f;
                Vector2 p = new Vector2(c.pos.x, c.pos.z); float r = c.yaw * Mathf.Deg2Rad; Vector2 fw = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fw.y, -fw.x);
                Vector2 origin = p - fw * mid[f].z - right * mid[f].x;
                bool onLane = graph.lanes.Any(l => { for (float s = 0f; s <= l.Length; s += 2f) if ((l.PointAt(s) - p).sqrMagnitude < 9f) return true; return false; });
                bool atStop = stops.entries.Any(e => Vector2.Distance(new Vector2(e.drop.x, e.drop.z), p) < ParkedCarPlanner.RingClearance);
                if (!MegaCityRoads.Surface(new Vector3(p.x, c.pos.y, p.y), out var hit, out _) || onLane || atStop) { moved++; log.AppendLine($"PARKED CAR left out at ({p.x:0},{p.y:0}): {(onLane ? "on a driving lane" : atStop ? "in a stop" : "no ground")}"); continue; }
                if (Physics.OverlapBox(new Vector3(p.x, hit.point.y + 0.95f, p.y), new Vector3(size[f].x * 0.5f, 0.6f, size[f].z * 0.5f), Quaternion.Euler(0f, c.yaw, 0f), ~0, QueryTriggerInteraction.Ignore).Any(MegaCityRoads.IsSolid)) { moved++; log.AppendLine($"PARKED CAR left out at ({p.x:0},{p.y:0}): touches a wall"); continue; }
                parked.Add(new ParkedCar { pos = origin, yaw = c.yaw, model = (byte)f, colour = (byte)rng.Next(TrafficPaint.Palette.Length), y = hit.point.y - roadY });
            }
            var shapes = Enumerable.Range(0, fleet.Count).Select(k => new MegaCityParking.Model { fleet = fleet[k], size = size[k], centre = mid[k] }).ToArray();
            parked = MegaCityParking.Plan(net, lanes, stops.entries.Select(e => new Vector2(e.drop.x, e.drop.z)).ToArray(), spots.busStops.Select(b => new Vector2(b.pos.x, b.pos.z)).ToArray(), shapes, parked, roadY, log);
            root.AddComponent<ParkedCarField>().Configure(parked.ToArray(), fleet.ToArray(), batch, manager);
            log.AppendLine($"TRAFFIC pool {cars.Count} cars, {heads.Count} signal phases, parked cars {parked.Count}");
        }

        // ---------------------------------------------------------------- signals: the pack's lens picture stays; dark covers hide the two colours that are off, the lit colour glows
        /// <summary>Lens centres on the pack's light, in its own space (front = -X): three columns; red below, green on top, as the pack paints them.</summary>
        static readonly float[] ColumnZ = { -6.26f, -6.99f, -7.71f }, ColourY = { 5.39f, 5.81f, 6.23f }; const float FaceX = -0.09f, LensRadius = 0.175f;
        static readonly string[] Names = { "Red", "Yellow", "Green" };

        static Mesh Disc(float radius, float outset, Color32 colour)
        {
            const int N = 10; var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>(); var c = new List<Color32>(); var n = new List<Vector3>();
            v.Add(new Vector3(-outset, 0, 0)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2f / N; v.Add(new Vector3(-outset, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius)); uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f)); t.Add(0); t.Add(1 + i); t.Add(1 + (i + 1) % N); }
            foreach (var _ in v) { c.Add(colour); n.Add(Vector3.left); }
            // front side = -X
            if (Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]).x > 0f) for (int i = 0; i < t.Count; i += 3) { int q = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = q; }
            var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0); return m;
        }

        static List<SignalHead> Signals(Transform parent, LaneGraphData g, Spots spots, StringBuilder log)
        {
            var set = SignalBuilder.BuildAssets(); if (File.Exists(SignalMeshes)) AssetDatabase.DeleteAsset(SignalMeshes); bool first = true;
            Mesh Keep(string name, List<CombineInstance> parts) { var m = new Mesh { name = name }; m.CombineMeshes(parts.ToArray(), true, true); m.RecalculateBounds(); if (first) { AssetDatabase.CreateAsset(m, SignalMeshes); first = false; } else AssetDatabase.AddObjectToAsset(m, SignalMeshes); return m; }
            MeshRenderer Part(Transform t, string name, Mesh m, Material mat)
            {
                var go = new GameObject(name); go.transform.SetParent(t, false); go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; return r;
            }
            var root = new GameObject("SignalHeads").transform; root.SetParent(parent, false); var heads = new List<SignalHead>(); var groups = new Dictionary<int, List<(Matrix4x4 m, int phase)>>();
            foreach (var s in spots.signals)
            {
                int j = -1; float bd = 45f; for (int i = 0; i < g.junctions.Length; i++) { if (!g.junctions[i].signalised) continue; float d = Vector2.Distance(g.junctions[i].position, new Vector2(s.pos.x, s.pos.z)); if (d < bd) { bd = d; j = i; } }
                if (j < 0) { log.AppendLine($"SIGNAL without junction at {s.pos}"); continue; }
                var rot = Quaternion.Euler(0f, s.yaw, 0f); Vector3 f3 = rot * Vector3.left; Vector2 face = new Vector2(f3.x, f3.z); int phase = 0; float bestDot = 2f; int road = -1;
                foreach (var l in g.lanes) { if (l.isConnector || l.junction != j) continue; float dot = Vector2.Dot(l.DirectionAt(l.Length), face); if (dot < bestDot) { bestDot = dot; phase = l.phase; road = l.segment; } }
                if (!groups.TryGetValue(j, out var list)) groups[j] = list = new List<(Matrix4x4, int)>(); list.Add((Matrix4x4.TRS(s.pos, rot, Vector3.one), phase));
                log.AppendLine($"SIGNAL at junction {j} ({bd:0} m): faces road {road} (alignment {-bestDot:0.00}), phase {phase}");
            }
            foreach (var kv in groups)
            {
                var go = new GameObject($"Signal_{kv.Key}").transform; go.SetParent(root, false); Vector3 c = Vector3.zero; foreach (var q in kv.Value) c += (Vector3)q.m.GetColumn(3); c /= kv.Value.Count; go.position = c; var back = Matrix4x4.Translate(-c);
                List<CombineInstance> Discs(int phase, int colour, float r, float outset, Color32 col)
                {
                    var l = new List<CombineInstance>();
                    foreach (var q in kv.Value) { if (phase >= 0 && q.phase != phase) continue; foreach (float z in ColumnZ) l.Add(new CombineInstance { mesh = Disc(r, outset, col), transform = back * q.m * Matrix4x4.Translate(new Vector3(FaceX, ColourY[colour], z)) }); }
                    return l;
                }
                Color32[] dark = { new Color32(74, 20, 18, 0), new Color32(72, 52, 16, 0), new Color32(16, 60, 38, 0) }; var covers = new List<CombineInstance>(); for (int k = 0; k < 3; k++) covers.AddRange(Discs(-1, k, LensRadius, 0.012f, dark[k]));
                var body = Part(go, "Covers", Keep($"Cover_{kv.Key}", covers), set.body); var all = new List<Renderer> { body };
                for (int phase = 0; phase < 2; phase++)
                {
                    if (!kv.Value.Any(q => q.phase == phase)) continue; var lens = new Renderer[3]; var glow = new Renderer[3];
                    for (int k = 0; k < 3; k++) { lens[k] = Part(go, $"Lens_{phase}_{Names[k]}", Keep($"Lens_{kv.Key}_{phase}_{Names[k]}", Discs(phase, k, LensRadius * 1.02f, 0.03f, new Color32(255, 255, 255, 255))), set.lens[k]); lens[k].enabled = k == 0; all.Add(lens[k]); }
                    heads.Add(new SignalHead { renderer = body, junction = kv.Key, phase = phase, lenses = lens, glows = new Renderer[3] });
                }
                var lod = go.gameObject.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(0.02f, all.ToArray()) }); lod.RecalculateBounds();
            }
            return heads;
        }

        // ================================================================ footpaths
        static void Crowd(RoadNetworkData net, Spots spots, DestinationCatalog stops, StringBuilder log)
        {
            var pts = new List<Vector2>(); var outs = new List<Vector2>(); var hs = new List<float>(); var start = new List<int>(); var count = new List<int>(); float metres = 0f; const float Step = 3f, MinRun = 24f;
            _lanePoints.Clear(); var graph = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); graph.Prepare();
            foreach (var l in graph.lanes) for (float s = 0f; s <= l.Length; s += 0.5f) { var q = l.PointAt(s); var key = Cell(q); if (!_lanePoints.TryGetValue(key, out var list)) _lanePoints[key] = list = new List<Vector2>(); list.Add(q); }
            for (int i = 0; i < net.segments.Count; i++)
            {
                var seg = net.segments[i]; if (seg.elevated || i == MegaCityRoads.ApronIndex(net)) continue; var line = net.Centerline(i); float half = net.WidthOf(i) * 0.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    var run = new List<(Vector2 p, Vector2 o, float h)>();
                    void Flush()
                    {
                        // the footpath is straight between two samples; single steps sideways are smoothed
                        for (int pass = 0; pass < 2; pass++) for (int k = 1; k + 1 < run.Count; k++) { var q = (run[k - 1].p + run[k].p * 2f + run[k + 1].p) * 0.25f; if (Walkable(q, run[k].h, out float h)) run[k] = (q, run[k].o, h); }
                        // walkers go straight from point to point: cut the run where that line is not free
                        int first = 0;
                        for (int k = 1; k <= run.Count; k++)
                        {
                            bool free = k < run.Count; for (int j = 1; free && j < 6; j++) { Vector2 q = Vector2.Lerp(run[k - 1].p, run[k].p, j / 6f); free = Walkable(q, Mathf.Lerp(run[k - 1].h, run[k].h, j / 6f), out _); }
                            if (free) continue;
                            if ((k - first) * Step >= MinRun) { start.Add(pts.Count); count.Add(k - first); for (int j = first; j < k; j++) { pts.Add(run[j].p); outs.Add(run[j].o); hs.Add(run[j].h); } metres += (k - first - 1) * Step; }
                            first = k;
                        }
                        run.Clear();
                    }
                    for (float s = 2f; s <= line.Length - 2f; s += Step)
                    {
                        Vector2 c = line.PointAt(s), t = line.SmoothTangentAt(s, 6f), o = new Vector2(t.y, -t.x) * side; float y = TracedLaneGraphBuilder.HeightAt(seg.line, s); bool ok = false; Vector2 best = default; float bh = 0f;
                        if (!Median(net, i, c + o * (half + 7f), t))
                        {
                            float from = -1f, to = -1f;
                            for (float d = Mathf.Max(2f, half - 1.5f); d <= half + 9f; d += 0.4f) { if (Walkable(c + o * d, y, out _)) { if (from < 0f) from = d; to = d; if (to - from >= 3.2f) break; } else if (from >= 0f) { if (to - from >= 0.8f) break; from = to = -1f; } }
                            if (from >= 0f && to - from >= 0.8f) { best = c + o * (from + Mathf.Min((to - from) * 0.5f, 1.5f)); ok = Walkable(best, y, out bh); }
                        }
                        if (ok && run.Count > 0) { var prev = run[run.Count - 1].p; Vector2 move = best - prev; if (Vector2.Dot(move, t) < 0.4f || Mathf.Abs(Vector2.Dot(move, o)) > 1.6f || !Walkable((best + prev) * 0.5f, y, out _)) { if (Vector2.Dot(move, t) < 0.4f && Mathf.Abs(Vector2.Dot(move, o)) <= 1.6f) continue; Flush(); } }
                        if (ok) run.Add((best, o, bh)); else Flush();
                    }
                    Flush();
                }
            }
            var data = AssetDatabase.LoadAssetAtPath<CrowdPathData>(PathAsset); if (data == null) { data = ScriptableObject.CreateInstance<CrowdPathData>(); AssetDatabase.CreateAsset(data, PathAsset); }
            var b = ScriptableObject.CreateInstance<CrowdPathData>(); b.points = pts.ToArray(); b.outward = outs.ToArray(); b.heights = hs.ToArray(); b.chainStart = start.ToArray(); b.chainCount = count.ToArray(); b.chainClosed = new bool[start.Count]; b.walkY = hs.Count > 0 ? hs.Average() : 0.1f; b.Prepare();
            var pc = new List<int>(); var ps = new List<float>(); var pf = new List<Vector2>(); var pk = new List<byte>();
            void Poi(Vector2 at, CrowdPoiKind kind, float reach)
            {
                int bc = -1; float bs = 0f, bd = reach; for (int c = 0; c < b.ChainCount; c++) for (float s = 1f; s < b.ChainLength(c) - 1f; s += 1.5f) { b.PointAt(c, s, out var p, out _, out _); float d = Vector2.Distance(p, at); if (d < bd) { bd = d; bc = c; bs = s; } }
                if (bc < 0) return; for (int k = 0; k < pc.Count; k++) if (pc[k] == bc && Mathf.Abs(ps[k] - bs) < 8f) return; b.PointAt(bc, bs, out var q, out _, out _); pc.Add(bc); ps.Add(bs); pf.Add((at - q).sqrMagnitude > 0.01f ? at : q + Vector2.up); /* a point to look at */ pk.Add((byte)kind);
            }
            foreach (var bus in spots.busStops) Poi(new Vector2(bus.pos.x, bus.pos.z), CrowdPoiKind.BusStop, 9f);
            foreach (var e in stops.entries) Poi(new Vector2(e.buildingCenter.x, e.buildingCenter.z), CrowdPoiKind.Landmark, 45f);
            for (int c = 0; c < b.ChainCount; c++) for (float s = 15f; s < b.ChainLength(c) - 8f; s += 45f)
                {
                    b.PointAt(c, s, out var p, out _, out var o); if (!Physics.Raycast(new Vector3(p.x, b.HeightAt(c, s) + 1.2f, p.y), new Vector3(o.x, 0f, o.y), out var hit, 9f, ~0, QueryTriggerInteraction.Ignore) || !MegaCityRoads.IsSolid(hit.collider)) continue;
                    if (pc.Where((x, k) => x == c && Mathf.Abs(ps[k] - s) < 12f).Any()) continue; pc.Add(c); ps.Add(s); pf.Add(p + o * 5f); pk.Add((byte)CrowdPoiKind.Shop);
                }
            b.poiChain = pc.ToArray(); b.poiS = ps.ToArray(); b.poiFace = pf.ToArray(); b.poiKind = pk.ToArray(); data.Set(b); UnityEngine.Object.DestroyImmediate(b); EditorUtility.SetDirty(data);

            var prefabs = new GameObject[CrowdRules.ModelCount]; for (int i = 0; i < prefabs.Length; i++) prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(i));
            var old = GameObject.Find("Crowd"); if (old != null) UnityEngine.Object.DestroyImmediate(old); new GameObject("Crowd").AddComponent<CrowdManager>().Configure(data, prefabs);
            log.AppendLine($"CROWD {start.Count} footpath runs, {metres:0} m, {pts.Count} points; stops: bus {pk.Count(k => k == 0)}, shop {pk.Count(k => k == 1)}, place {pk.Count(k => k == 3)}");
        }

        /// <summary>The strip between two carriageways is no footpath.</summary>
        static bool Median(RoadNetworkData net, int self, Vector2 p, Vector2 tangent)
        {
            for (int i = 0; i < net.segments.Count; i++)
            {
                if (i == self || !net.segments[i].HasLine) continue; var l = net.segments[i].line; float half = net.WidthOf(i) * 0.5f;
                for (int k = 0; k + 1 < l.Length; k++) { Vector2 a = new Vector2(l[k].x, l[k].z), d = new Vector2(l[k + 1].x, l[k + 1].z) - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-4f, d.sqrMagnitude)); if ((a + d * t - p).magnitude < half && Mathf.Abs(Vector2.Dot(d.normalized, tangent)) > 0.95f) return true; }
            }
            return false;
        }

        // lane points in cells of 4 m: nobody walks where a turning car cuts the corner
        static readonly Dictionary<(int, int), List<Vector2>> _lanePoints = new Dictionary<(int, int), List<Vector2>>();
        static (int, int) Cell(Vector2 p) => (Mathf.FloorToInt(p.x / 4f), Mathf.FloorToInt(p.y / 4f));
        static bool NearLane(Vector2 p, float reach) { var c = Cell(p); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (_lanePoints.TryGetValue((c.Item1 + x, c.Item2 + z), out var list)) foreach (var q in list) if ((q - p).sqrMagnitude < reach * reach) return true; return false; }

        /// <summary>Paved ground (no road, grass or sand) with room for a person, clear of the cars.</summary>
        static bool Walkable(Vector2 p, float y, out float h)
        {
            h = y; if (NearLane(p, 1.7f) || !MegaCityRoads.Surface(new Vector3(p.x, y, p.y), out var hit, out var type) || type != SurfaceType.Concrete || MegaCityRoads.IsSolid(hit.collider) || Mathf.Abs(hit.point.y - y) > 0.6f) return false;
            h = hit.point.y; return Clear(new Vector3(p.x, h + 1.05f, p.y), 0.42f);
        }

        /// <summary>Batch: systems, places and levels in the scene that is already built. -executeMethod RealDrive.EditorTools.MegaCitySystems.InstallBatch</summary>
        public static void InstallBatch()
        {
            try { RunAll(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] Mega city systems failed: " + e); File.WriteAllText("Logs/p55_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        public static void RunAll()
        {
            var log = new StringBuilder(); Install(log); File.WriteAllText("Logs/p55_systems.txt", log.ToString());
            LevelBuilder.BuildMegaCity();
            if (File.Exists(MegaCityStills.ShotFile)) MegaCityStills.Render();
        }
    }
}
