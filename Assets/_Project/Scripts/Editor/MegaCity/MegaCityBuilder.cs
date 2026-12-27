using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_55 step 3: builds World_MegaCity. The game objects (car spawner, camera, HUD, sky, managers) come from a copy of World_Test without its Map, Traffic and Crowd; the city is the pack's Day_URP with its exact
    /// transforms, combined per cell and material. Nothing in Day_URP or World_Test is written. Batch: -executeMethod RealDrive.EditorTools.MegaCityBuilder.BuildBatch
    /// </summary>
    public static class MegaCityBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/World_MegaCity.unity", MeshPath = "Assets/_Project/Art/Generated/MegaCity/CityMeshes.asset", CollisionPath = "Assets/_Project/Art/Generated/MegaCity/CityCollision.asset";
        public const string Root = "Map", RenderRoot = "City", ColliderRoot = "CityColliders", SolidName = "Solid", PackBoxName = "PackBox";
        /// <summary>The playable rectangle (x, z). The built area is x -1350..450, z -560..1050; the hills outside it are backdrop.</summary>
        public static readonly Vector2 RectMin = new Vector2(-1400f, -620f), RectMax = new Vector2(520f, 1120f);
        /// <summary>Size of a combined cell per layer. Ground and roads are only 25,000 triangles in the whole city, so they are drawn in large pieces (draw calls are the tight budget, triangles are not).</summary>
        static float CellOf(CityLayer l) => l == CityLayer.Backdrop ? float.PositiveInfinity : l == CityLayer.Ground || l == CityLayer.Road ? 1000f : l == CityLayer.Building ? 500f : 250f;
        public const float CellSize = 250f, WarnInset = 25f, HardInset = 10f;
        public static readonly float[] Distances = { 3000f, 3000f, 3000f, 150f, 200f, 10000f };   // PROMPT_56: only props and trees are culled by distance, and they fade

        static readonly string[] PropModels = { "Street_Light_Model", "Signal_Light_Model", "BusStand", "SB_", "Airport.fbx", "BillBoard_Model", "JunckyardBoard_Model", "Dockyard_Model", "DeadEndBarrier", "BasketballHanger", "RoadBarrier", "BasketBall_Ground_Fence", "WorkShop_Fence" };
        static readonly string[] TreeModels = { "Tree", "Palm" };

        public sealed class Item { public MeshRenderer r; public Mesh mesh; public string model; public Matrix4x4 m; }

        /// <summary>The box reaches into the space of a car on some lane (1.5 m to each side, 0.4 to 2.4 m above the road).</summary>
        static bool BlocksLane(BoxCollider bc, RealDrive.Traffic.LaneGraphData g)
        {
            if (g == null) return false; g.Prepare();
            var b = bc.bounds; b.Expand(new Vector3(3.2f, 0f, 3.2f)); var t = bc.transform; Vector3 half = bc.size * 0.5f;
            foreach (var l in g.lanes)
                for (float s = 0f; s <= l.Length; s += 2f)
                {
                    var q = l.PointAt(s); float y = l.HeightAt(s); if (q.x < b.min.x || q.x > b.max.x || q.y < b.min.z || q.y > b.max.z) continue;
                    for (float h = 0.4f; h <= 2.4f; h += 1f)
                    {
                        var p = new Vector3(q.x, y + h, q.y); var o = t.InverseTransformPoint(p) - bc.center; o = new Vector3(Mathf.Clamp(o.x, -half.x, half.x), Mathf.Clamp(o.y, -half.y, half.y), Mathf.Clamp(o.z, -half.z, half.z));
                        if (Vector3.Distance(t.TransformPoint(o + bc.center), p) < 1.5f) return true;
                    }
                }
            return false;
        }

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] Mega city build failed: " + e); Directory.CreateDirectory("Logs"); File.WriteAllText("Logs/p55_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        /// <summary>Every drawn object of Day_URP that belongs in the game: no camera, lights, parked cars, fire trucks or empty renderers.</summary>
        public static List<Item> Collect(Scene2 day)
        {
            var list = new List<Item>();
            foreach (var r in day.roots.SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(false)))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!r.enabled || mf == null || mf.sharedMesh == null) continue;
                string p = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (p.Contains("/Vehicles/")) continue;
                list.Add(new Item { r = r, mesh = mf.sharedMesh, model = Path.GetFileName(p), m = r.transform.localToWorldMatrix });
            }
            return list;
        }

        public sealed class Scene2 { public UnityEngine.SceneManagement.Scene scene; public GameObject[] roots; }
        public static Scene2 OpenDay(OpenSceneMode mode) { var s = EditorSceneManager.OpenScene(MegaCityInspector.DayScene, mode); return new Scene2 { scene = s, roots = s.GetRootGameObjects() }; }

        static bool StartsWithAny(string s, string[] list) => list.Any(x => s.StartsWith(x, StringComparison.OrdinalIgnoreCase));

        public static CityLayer LayerOf(string model, string material)
        {
            if (model.StartsWith("BGAlpha") || model.StartsWith("Ocean")) return CityLayer.Backdrop;
            if (material.StartsWith("Fence")) return CityLayer.Prop;
            if (StartsWithAny(model, TreeModels)) return CityLayer.Tree;
            if (StartsWithAny(model, PropModels)) return CityLayer.Prop;
            if (material.StartsWith("Road0") || material.StartsWith("ZebraCrossing")) return CityLayer.Road;
            if (model.StartsWith("Ground_Base") || model.StartsWith("Beach") || model.StartsWith("Dockyard_Ground") || model.StartsWith("BasketBall_Ground_Model")) return CityLayer.Ground;
            return CityLayer.Building;
        }

        public static SurfaceType SurfaceOf(string material)
        {
            if (material.StartsWith("Road0") || material.StartsWith("Zebra") || material.StartsWith("Asphalt") || material.StartsWith("Parking")) return SurfaceType.Asphalt;
            if (material.StartsWith("Grass") || material.StartsWith("Station_Terrain")) return SurfaceType.Grass;
            if (material.StartsWith("Ground0") || material.StartsWith("Beach")) return SurfaceType.Dirt;
            return SurfaceType.Concrete;
        }

        static bool IsGroundModel(string model) => model.StartsWith("Ground_Base") || model.StartsWith("Beach") || model.StartsWith("Dockyard_Ground") || model.StartsWith("BasketBall_Ground_Model") || model.StartsWith("RailwayStation");

        [MenuItem("Real Drive/Mega City/1 Build scene World_MegaCity")]
        public static void Build()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); var log = new StringBuilder();
            Directory.CreateDirectory(Path.GetDirectoryName(MeshPath)); Directory.CreateDirectory("Logs");
            if (!File.Exists(ScenePath) && !AssetDatabase.CopyAsset(MapGeneratorTool.ScenePath, ScenePath)) throw new InvalidOperationException("could not copy World_Test");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var name in new[] { Root, "Traffic", "Crowd" }) { var o = GameObject.Find(name); if (o != null) UnityEngine.Object.DestroyImmediate(o); }

            var day = OpenDay(OpenSceneMode.Additive);
            EditorSceneManager.SetActiveScene(scene);
            MegaCityMaterials.Reset();
            var items = Collect(day);
            var root = new GameObject(Root); var mapRoot = root.AddComponent<MapRoot>(); var world = root.AddComponent<CityWorld>();
            var city = new GameObject(RenderRoot).transform; city.SetParent(root.transform, false);
            var cols = new GameObject(ColliderRoot).transform; cols.SetParent(root.transform, false);

            // ------------------------------------------------ meshes
            var render = new CityMeshBaker<(CityLayer layer, string material)>(); var solid = new CityMeshBaker<string>(); var mats = new Dictionary<string, Material>();
            var spinners = new List<(Item it, Vector3 speed)>(); long sourceTris = 0;
            var trunks = new List<(Vector3 pos, float height)>(); var lampItems = new List<Item>(); var signalItems = new List<Item>();
            var spots = new MegaCitySystems.Spots();
            foreach (var mr in day.roots.SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(false)))
            {
                var mf = mr.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; string path = AssetDatabase.GetAssetPath(mf.sharedMesh);
                var size = mf.sharedMesh.bounds.size; Vector3 mid = mr.transform.TransformPoint(mf.sharedMesh.bounds.center);
                if (path.Contains("/Vehicles/") && mr.bounds.size.y > 0.9f && Mathf.Max(mr.bounds.size.x, mr.bounds.size.z) < 9f)
                {
                    Vector3 lx = mr.transform.TransformVector(new Vector3(size.x, 0, 0)), ly = mr.transform.TransformVector(new Vector3(0, size.y, 0)), lz = mr.transform.TransformVector(new Vector3(0, 0, size.z)); Vector3 a = lx; if (ly.magnitude > a.magnitude) a = ly; if (lz.magnitude > a.magnitude) a = lz;
                    if (a.magnitude > 3f) spots.cars.Add(new MegaCitySystems.Pose { pos = new Vector3(mid.x, mr.bounds.min.y, mid.z), yaw = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg, name = mr.name });
                }
                if (path.Contains("BusStand")) spots.busStops.Add(new MegaCitySystems.Pose { pos = mid, yaw = mr.transform.eulerAngles.y, name = mr.name });
                if (path.Contains("Signal_Light")) spots.signals.Add(new MegaCitySystems.Pose { pos = mr.transform.position, yaw = mr.transform.eulerAngles.y, name = mr.name });
            }
            File.WriteAllText(MegaCitySystems.SpotsPath, JsonUtility.ToJson(spots, true)); log.AppendLine($"pack places: {spots.cars.Count} cars, {spots.busStops.Count} bus stops, {spots.signals.Count} traffic lights");
            foreach (var it in items)
            {
                var (v, n, uv, tris) = CityMeshBaker<int>.Read(it.mesh); var src = it.r.sharedMaterials; bool spins = Spin(it.r, out var speed);
                if (it.model.StartsWith("Street_Light")) lampItems.Add(it); if (it.model.StartsWith("Signal_Light")) signalItems.Add(it);
                if (spins) spinners.Add((it, speed));
                bool ground = IsGroundModel(it.model), tree = StartsWithAny(it.model, TreeModels), backdrop = it.model.StartsWith("BGAlpha") || it.model.StartsWith("Ocean");
                for (int s = 0; s < tris.Length && s < src.Length; s++)
                {
                    if (src[s] == null) throw new InvalidOperationException("missing material on " + MegaCityInspector.PathOf(it.r.transform));
                    var gm = MegaCityMaterials.For(src[s]); var layer = LayerOf(it.model, src[s].name); mats[gm.name] = gm; sourceTris += tris[s].Length / 3;
                    if (!spins) render.Add(v, n, uv, tris[s], it.m, CellOf(layer), (mid, face) => (layer, gm.name));
                    if (backdrop || tree || spins) continue;
                    string surface = ground ? "Ground_" + SurfaceOf(src[s].name) : SolidName;
                    solid.Add(v, null, null, tris[s], it.m, CellSize, (mid, face) => surface);
                }
                if (tree) Trunks(v, tris, src, it, trunks);
            }
            int fixedTex = MegaCityMaterials.FixTextures(mats.Values);

            // ------------------------------------------------ rendered cells
            foreach (var p in new[] { MeshPath, CollisionPath }) if (File.Exists(p)) AssetDatabase.DeleteAsset(p);
            var cells = new List<CityLod.Cell>(); long outTris = 0; bool first = true;
            int roadLayer = LayerMask.NameToLayer("MinimapRoad"), buildingLayer = LayerMask.NameToLayer("MinimapBuilding");
            foreach (var b in render.Buckets)
            {
                string name = $"{b.key.layer}_{b.key.material}_{b.cell.x}_{b.cell.y}";
                var mesh = CityMeshBaker<(CityLayer, string)>.ToMesh(b, name, false); NotReadable(mesh); outTris += b.t.Count / 3;
                if (first) { AssetDatabase.CreateAsset(mesh, MeshPath); first = false; } else AssetDatabase.AddObjectToAsset(mesh, MeshPath);
                bool casts = b.key.layer == CityLayer.Building || b.key.layer == CityLayer.Tree || b.key.layer == CityLayer.Prop;
                var r = MakeRenderer(city, name, mesh, mats[b.key.material], casts);
                if (b.key.layer == CityLayer.Road || b.key.material == "Ocean_Mat") r.gameObject.layer = roadLayer; else if (b.key.layer == CityLayer.Building) r.gameObject.layer = buildingLayer;
                if (b.key.layer == CityLayer.Backdrop) r.receiveShadows = false;
                cells.Add(new CityLod.Cell { renderer = r, layer = b.key.layer, min = mesh.bounds.min, max = mesh.bounds.max, casts = casts });
            }
            var spinRoot = new GameObject("Spinners").transform; spinRoot.SetParent(city, false);
            foreach (var (it, speed) in spinners)
            {
                var r = MakeRenderer(spinRoot, it.r.name, it.mesh, MegaCityMaterials.For(it.r.sharedMaterial), false);
                r.transform.SetPositionAndRotation(it.r.transform.position, it.r.transform.rotation); r.transform.localScale = it.r.transform.lossyScale;
                r.gameObject.AddComponent<CitySpinner>().Configure(speed, r);
                bool brush = it.model.StartsWith("WashStation");
                cells.Add(new CityLod.Cell { renderer = r, layer = brush ? CityLayer.Prop : CityLayer.Building, min = it.r.bounds.min, max = it.r.bounds.max, casts = false }); outTris += Tris(it.mesh);
                if (!brush) continue;
                var bc = r.gameObject.AddComponent<BoxCollider>(); bc.center = it.mesh.bounds.center; bc.size = it.mesh.bounds.size;
            }

            // ------------------------------------------------ colliders
            PhysicsMaterial Phys(SurfaceType s) => AssetDatabase.LoadAssetAtPath<PhysicsMaterial>($"{MapGeneratorTool.MaterialDir}/Phys_{s}.asset");
            first = true; int colliders = 0;
            foreach (var b in solid.Buckets)
            {
                var mesh = CityMeshBaker<string>.ToMesh(b, $"Col_{b.key}_{b.cell.x}_{b.cell.y}", true);
                if (first) { AssetDatabase.CreateAsset(mesh, CollisionPath); first = false; } else AssetDatabase.AddObjectToAsset(mesh, CollisionPath);
                var go = new GameObject($"{b.key}_{b.cell.x}_{b.cell.y}"); go.transform.SetParent(cols, false);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh;
                var surface = b.key == SolidName ? SurfaceType.Concrete : (SurfaceType)Enum.Parse(typeof(SurfaceType), b.key.Substring(7));
                mc.sharedMaterial = Phys(surface); go.AddComponent<SurfaceMarker>().Surface = surface; colliders++;
            }
            int boxes = 0;
            var lanes = AssetDatabase.LoadAssetAtPath<RealDrive.Traffic.LaneGraphData>(MegaCityRoads.GraphPath);
            foreach (var bc in day.roots.SelectMany(g => g.GetComponentsInChildren<BoxCollider>(false)))
            {
                if (bc.isTrigger || !bc.enabled || bc.name.StartsWith("Rotater") || InVehicle(bc.transform)) continue;
                if (BlocksLane(bc, lanes)) { log.AppendLine($"PACK BOX left out, it stands on a driving lane (the mesh collider of the same model stays): {bc.name} at {bc.bounds.center} size {bc.bounds.size}"); continue; }
                var go = new GameObject($"{PackBoxName}_{bc.name}"); go.transform.SetParent(cols, false);
                go.transform.SetPositionAndRotation(bc.transform.position, bc.transform.rotation); go.transform.localScale = bc.transform.lossyScale;
                var c = go.AddComponent<BoxCollider>(); c.center = bc.center; c.size = bc.size; c.sharedMaterial = Phys(SurfaceType.Concrete); boxes++;
            }
            var trunkRoot = new GameObject("Trunks"); trunkRoot.transform.SetParent(cols, false);
            foreach (var t in trunks) { var c = trunkRoot.AddComponent<CapsuleCollider>(); c.radius = 0.35f; c.height = Mathf.Clamp(t.height, 2f, 6f); c.center = t.pos + Vector3.up * c.height * 0.5f; c.sharedMaterial = Phys(SurfaceType.Concrete); }
            Physics.SyncTransforms();

            // ------------------------------------------------ boundary, water grid, systems
            var walls = new GameObject("BoundaryWalls"); walls.transform.SetParent(root.transform, false);
            Vector2 c0 = (RectMin + RectMax) * 0.5f, sz = RectMax - RectMin;
            Wall(walls, "East", new Vector3(RectMax.x + 5f, 50f, c0.y), new Vector3(10f, 140f, sz.y + 40f)); Wall(walls, "West", new Vector3(RectMin.x - 5f, 50f, c0.y), new Vector3(10f, 140f, sz.y + 40f));
            Wall(walls, "North", new Vector3(c0.x, 50f, RectMax.y + 5f), new Vector3(sz.x + 40f, 140f, 10f)); Wall(walls, "South", new Vector3(c0.x, 50f, RectMin.y - 5f), new Vector3(sz.x + 40f, 140f, 10f));
            BuildWater(world, items.Where(i => i.model.StartsWith("Ocean")).Select(i => i.r.bounds).ToArray(), log);

            var lamps = lampItems.Select(LampHead).ToArray();
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(MapGeneratorTool.SettingsPath);
            float half = Mathf.Max(sz.x, sz.y) * 0.5f;
            mapRoot.Configure(net != null ? net.seed : 0, half, half - WarnInset, half - HardInset, new PlayerSpawnPoint[0], lamps, net, cfg); mapRoot.SetRect(RectMin, RectMax);
            var sys = new GameObject("MapSystems"); sys.transform.SetParent(root.transform, false);
            var lod = sys.AddComponent<CityLod>(); lod.Configure(cells.ToArray(), Distances, 75f);
            // the pipeline lights one mesh with 4 lights at most and the road pieces are large: 2 lamps + the 2 headlights of the car always fit, more lamps would switch the headlights off
            sys.AddComponent<StreetLightingController>().Configure(UnityEngine.Object.FindAnyObjectByType<TimeOfDaySystem>(), mapRoot, Mathf.Min(2, cfg.maxRealStreetLights), cfg.streetLightRange);
            sys.AddComponent<RealDrive.Gameplay.MapBoundaryGuard>(); sys.AddComponent<RealDrive.Gameplay.SpawnTeleporter>(); sys.AddComponent<RealDrive.Gameplay.MapDevRig>();

            log.Insert(0, $"objects {items.Count} ({sourceTris} source triangles) -> {cells.Count} renderers, {outTris} triangles, {mats.Count} materials ({mats.Values.Count(m => m.shader.name.EndsWith("Cutout"))} alpha-clipped); textures given Android settings now: {fixedTex}\n" +
                $"colliders: {colliders} baked mesh cells, {boxes} pack boxes, {trunks.Count} tree trunks; lamps {lamps.Length}; signals {signalItems.Count}; spinners {spinners.Count}\n");
            foreach (var g in cells.GroupBy(c => c.layer)) log.AppendLine($"  {g.Key}: {g.Count()} renderers");
            Probe(items, lampItems, signalItems, log);
            EditorSceneManager.CloseScene(day.scene, true);
            MegaCityNight.Install(log); MegaCityMerge.Install(log);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            log.AppendLine($"build time {sw.Elapsed.TotalSeconds:0} s");
            File.WriteAllText("Logs/p55_build.txt", log.ToString()); Debug.Log("[RealDrive] Mega city built.\n" + log);
        }

        static bool InVehicle(Transform t) { for (; t != null; t = t.parent) { var mf = t.GetComponentInChildren<MeshFilter>(); if (mf != null && mf.transform == t && AssetDatabase.GetAssetPath(mf.sharedMesh).Contains("/Vehicles/")) return true; if (t.name.StartsWith("Car0") || t.name.StartsWith("FireTruck")) return true; } return false; }
        static long Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3; return n; }
        static void NotReadable(Mesh m) { var so = new SerializedObject(m); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }

        static bool Spin(MeshRenderer r, out Vector3 speed)
        {
            speed = Vector3.zero;
            foreach (var c in r.GetComponents<MonoBehaviour>())
            {
                if (c == null || c.GetType().Name != "Rotation") continue;
                var so = new SerializedObject(c); speed = so.FindProperty("rotationDirection").vector3Value * so.FindProperty("rotatspeed").floatValue; return speed != Vector3.zero;
            }
            return false;
        }

        public static MeshRenderer MakeRenderer(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return r;
        }

        static void Wall(GameObject parent, string name, Vector3 centre, Vector3 size) { var go = new GameObject("Wall_" + name); go.transform.SetParent(parent.transform, false); var c = go.AddComponent<BoxCollider>(); c.center = centre; c.size = size; }

        /// <summary>Tree trunks: the leaf-material vertices within 0.8 m of the ground, clustered.</summary>
        static void Trunks(Vector3[] v, int[][] tris, Material[] src, Item it, List<(Vector3, float)> into)
        {
            var pts = new List<Vector3>();
            for (int s = 0; s < tris.Length && s < src.Length; s++) if (src[s].name.StartsWith("Tree")) foreach (int i in tris[s].Distinct()) pts.Add(it.m.MultiplyPoint3x4(v[i]));
            if (pts.Count == 0) return;
            float min = pts.Min(p => p.y), top = pts.Max(p => p.y); var groups = new List<List<Vector3>>();
            foreach (var p in pts.Where(p => p.y < min + 0.8f))
            {
                var g = groups.FirstOrDefault(x => (new Vector2(x[0].x - p.x, x[0].z - p.z)).sqrMagnitude < 1.7f * 1.7f);
                if (g == null) groups.Add(g = new List<Vector3>()); g.Add(p);
            }
            foreach (var g in groups) { Vector3 c = Vector3.zero; foreach (var p in g) c += p; c /= g.Count; c.y = min; into.Add((c, top - min)); }
        }

        /// <summary>The lamp of a street light: the highest vertices farthest from the pole.</summary>
        public static Vector3 LampHead(Item it)
        {
            var (v, _, _, _) = CityMeshBaker<int>.Read(it.mesh); var w = v.Select(p => it.m.MultiplyPoint3x4(p)).ToArray();
            float max = w.Max(p => p.y); var foot = it.m.MultiplyPoint3x4(Vector3.zero);   // the pivot is the foot of the pole; the lowest vertices are the disc of the light cone on the road
            float reach = w.Where(p => p.y > max - 1.5f).Max(p => new Vector2(p.x - foot.x, p.z - foot.z).magnitude);
            var head = w.Where(p => p.y > max - 1.5f && new Vector2(p.x - foot.x, p.z - foot.z).magnitude > reach - 0.8f).ToArray(); var c = head.Aggregate(Vector3.zero, (a, b) => a + b) / head.Length;
            c.y = head.Min(p => p.y) - 0.05f; return c;
        }

        /// <summary>Cells where the highest solid surface lies under the sea (or there is none) are water.</summary>
        static void BuildWater(CityWorld world, Bounds[] ocean, StringBuilder log)
        {
            const float step = 10f; int w = Mathf.CeilToInt((RectMax.x - RectMin.x) / step), h = Mathf.CeilToInt((RectMax.y - RectMin.y) / step); var cells = new byte[w * h]; int n = 0, holes = 0;
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector3(RectMin.x + (x + 0.5f) * step, 200f, RectMin.y + (z + 0.5f) * step);
                    // open water: no part of the cell is land
                    bool land = false, any = false, sea = ocean.Any(b => p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z);
                    foreach (var o in new[] { Vector3.zero, new Vector3(4f, 0f, 4f), new Vector3(-4f, 0f, 4f), new Vector3(4f, 0f, -4f), new Vector3(-4f, 0f, -4f) })
                    {
                        bool hit = Physics.Raycast(p + o, Vector3.down, out var rh, 400f, ~0, QueryTriggerInteraction.Ignore); any |= hit; if (hit && (rh.point.y >= CityWorld.SeaLevel - 0.15f || !sea)) land = true;   // the ground west of the airport slopes down below 0: a valley, not the sea
                    }
                    if (!any && p.z > 0f) log.AppendLine($"  no ground at all in cell ({p.x:0}, {p.z:0})");
                    if (!land) { cells[z * w + x] = 1; n++; if (!any) holes++; }
                }
            world.Configure(MegaCityZones.Zones, MegaCityZones.Elsewhere, RectMin, step, w, cells);
            log.AppendLine($"water grid {w}x{h} at {step} m: {n} water cells ({holes} of them without any ground)");
        }

        // ------------------------------------------------ facts written to the log for the later steps
        static void Probe(List<Item> items, List<Item> lamps, List<Item> signals, StringBuilder log)
        {
            foreach (var it in new[] { lamps[0], signals[0] })
            {
                var (v, _, uv, tris) = CityMeshBaker<int>.Read(it.mesh);
                log.AppendLine($"MESH {it.model}: {v.Length} vertices, submeshes {string.Join(",", tris.Select(t => t.Length / 3))}, transform pos {it.r.transform.position} euler {it.r.transform.eulerAngles} scale {it.r.transform.lossyScale}");
                for (int i = 0; i < v.Length; i++) log.AppendLine($"  {v[i].x:0.00} {v[i].y:0.00} {v[i].z:0.00}  uv {uv[i].x:0.000} {uv[i].y:0.000}");
            }
            foreach (var s in signals) log.AppendLine($"SIGNAL {s.r.name} pos {s.r.transform.position:0.00} euler {s.r.transform.eulerAngles:0.0} scale {s.r.transform.lossyScale:0.00} bounds {s.r.bounds.min:0.0}..{s.r.bounds.max:0.0}");
            // height profile across the beach
            for (float x = -1200f; x <= 0f; x += 300f)
            {
                log.Append($"PROFILE x {x}: ");
                for (float z = -620f; z <= -200f; z += 20f) log.Append(Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out var h, 400f) ? $"{z:0}:{h.point.y:0.0}({h.collider.name.Split('_')[0]}{(h.collider.name.StartsWith("Ground") ? h.collider.name.Split('_')[1] : "")}) " : $"{z:0}:none ");
                log.AppendLine();
            }
        }
    }

    /// <summary>Districts of the city (traffic, parked-car and crowd density), from the places of mega_places.json. The first zone that contains a point wins.</summary>
    public static class MegaCityZones
    {
        public const District Elsewhere = District.Residential;
        static CityWorld.Zone Z(string n, float x, float z, float r, District d) => new CityWorld.Zone { name = n, centre = new Vector2(x, z), radius = r, district = d };
        public static readonly CityWorld.Zone[] Zones =
        {
            Z("downtown east", 90f, 150f, 230f, District.Downtown), Z("downtown west", -240f, 130f, 230f, District.Downtown), Z("hill towers", -420f, 400f, 160f, District.Downtown), Z("south towers", -310f, -300f, 200f, District.Downtown),
            Z("market", 360f, -60f, 200f, District.Commercial), Z("hospital", 300f, -330f, 190f, District.Commercial), Z("old town", -660f, -220f, 190f, District.Commercial), Z("electronics", -790f, 460f, 150f, District.Commercial),
            Z("dockyard", -1060f, -500f, 260f, District.Port), Z("depots", 110f, -330f, 260f, District.Industrial), Z("junkyard", -1190f, 60f, 180f, District.Industrial), Z("trucks", -720f, 50f, 170f, District.Industrial),
            Z("recycling", -900f, 720f, 180f, District.Industrial), Z("airport", -1220f, 860f, 340f, District.Suburb), Z("homes", -410f, 580f, 240f, District.Residential), Z("beach", -900f, -330f, 200f, District.Suburb),
        };
    }
}
