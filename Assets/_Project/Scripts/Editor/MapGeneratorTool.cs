using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Repeatable, data-driven map generator for World_Test. Reads RoadNetworkData + MapSettings (assets), writes procedural PLACEHOLDER
    /// textures, materials and chunk meshes under Assets/_Project/Art/Generated and rebuilds the "Map" object in World_Test.
    /// Menu: Real Drive > Generate Map (Phase 07). Batch: -executeMethod RealDrive.EditorTools.MapGeneratorTool.GenerateBatch.
    /// </summary>
    public static class MapGeneratorTool
    {
        public const string NetworkPath = "Assets/_Project/Data/World/RoadNetwork_Default.asset";
        public const string SettingsPath = "Assets/_Project/Data/World/MapSettings.asset";
        public const string MeshDir = "Assets/_Project/Art/Generated/Map";
        public const string MaterialDir = "Assets/_Project/Materials/Map";
        public const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";
        public const string ReportPath = "Logs/map_generation.txt";
        public const string CatalogPath = "Assets/_Project/Resources/DestinationCatalog.asset";

        sealed class Mats
        {
            public Material roadStreet, roadRing, asphalt, markings, sidewalk, grass, dirt, building, buildingFar, props, signs, terrain, water, minimapWater;
            public PhysicsMaterial physAsphalt, physGrass, physDirt, physConcrete;
        }

        [MenuItem("Real Drive/Generate Map (Phase 07)")]
        public static void Generate() => Run(7);

        public static void GenerateBatch()
        {
            try { Run(7); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] Map generation failed: " + e); EditorApplication.Exit(1); }
        }

        public static void Run(int seed)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var report = new StringBuilder();

            // ---- data assets ----
            Directory.CreateDirectory("Assets/_Project/Data/World");
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(NetworkPath);
            if (net == null) { net = ScriptableObject.CreateInstance<RoadNetworkData>(); AssetDatabase.CreateAsset(net, NetworkPath); }
            net.seed = seed;
            RoadNetworkFactory.FillDefault(net);
            EditorUtility.SetDirty(net);
            var problems = net.Validate();
            if (problems.Count > 0) throw new InvalidOperationException("Road network invalid: " + string.Join("; ", problems));
            var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(SettingsPath);
            if (cfg == null) { cfg = ScriptableObject.CreateInstance<MapSettings>(); AssetDatabase.CreateAsset(cfg, SettingsPath); }
            cfg.chunkSize = 250f; cfg.hillInner = 800f; cfg.hillOuter = 960f; cfg.warnHalfSize = 775f;
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();

            // ---- textures + materials ----
            MapTextureFactory.GenerateAll();
            var mats = BuildMaterials();

            // ---- geometry ----
            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            var roadRes = RoadGeometryBuilder.Build(net, cfg, geo);
            var layout = MapLayoutGenerator.Generate(net, cfg, roadRes, seed);
            MapMeshBuilder.BuildStatic(net, cfg, layout, geo);
            report.AppendLine($"seed {seed}; network: {net.nodes.Count} nodes, {net.segments.Count} roads; network hash {net.ContentHash()}; layout hash {layout.ContentHash()}; geometry hash {geo.ContentHash()}");
            var perDistrict = new int[(int)District.Count];
            foreach (var bd in layout.buildings) perDistrict[(int)bd.district]++;
            var dl = new StringBuilder(); for (int di = 0; di < perDistrict.Length; di++) dl.Append($"{(District)di} {perDistrict[di]}  ");
            report.AppendLine($"buildings per district: {dl}; lots {layout.lots.Count}; decor pieces {layout.decor.Count}; destinations {layout.destinations.Count}; pickups {layout.pickups.Count}");
            report.AppendLine($"layout: {layout.buildings.Count} buildings, {layout.trees.Count} trees, {layout.lamps.Count} lamps, {layout.cones.Count} cones, {layout.signs.Count} signs, {layout.busStops.Count} bus stops, {layout.barriers.Count} barrier runs, {layout.fences.Count} fence runs, {layout.spawns.Count} spawn points");

            // ---- scene ----
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var old = GameObject.Find("Map"); if (old != null) UnityEngine.Object.DestroyImmediate(old);
            var oldGround = GameObject.Find("PLACEHOLDER_Ground"); if (oldGround != null) UnityEngine.Object.DestroyImmediate(oldGround);

            if (Directory.Exists(MeshDir)) AssetDatabase.DeleteAsset(MeshDir);
            Directory.CreateDirectory(MeshDir);
            AssetDatabase.Refresh();

            var root = new GameObject("Map");
            var mapRoot = root.AddComponent<MapRoot>();
            var chunksGo = new GameObject("Chunks"); chunksGo.transform.SetParent(root.transform, false);

            var chunks = new List<MapChunk>();
            var tris = new Dictionary<string, int>();
            string terrainReport = "";
            AssetDatabase.StartAssetEditing();
            try
            {
                BuildGroundAndBoundary(root.transform, cfg, net, layout, mats);
                terrainReport = BuildTerrain(root.transform, net, cfg, mats);
                foreach (int cell in geo.UsedCells())
                {
                    var chunk = BuildChunk(chunksGo.transform, geo, cell, mats, tris);
                    if (chunk != null) chunks.Add(chunk);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();

            var instanced = BuildInstancedProps(root.transform, geo, cfg, layout, mats);

            // ---- spawns ----
            var spawnsGo = new GameObject("Spawns"); spawnsGo.transform.SetParent(root.transform, false);
            var spawnPoints = new List<PlayerSpawnPoint>();
            foreach (var s in layout.spawns)
            {
                var go = new GameObject(s.name);
                go.transform.SetParent(spawnsGo.transform, false);
                go.transform.SetPositionAndRotation(s.pos, Quaternion.Euler(0f, s.yaw, 0f));
                var sp = go.AddComponent<PlayerSpawnPoint>(); sp.Label = s.name;
                spawnPoints.Add(sp);
            }
            var heads = new Vector3[layout.lamps.Count];
            for (int i = 0; i < heads.Length; i++)
                heads[i] = layout.lamps[i].pos + Quaternion.Euler(0f, layout.lamps[i].yaw, 0f) * MapMeshBuilder.LampLightPosition(cfg.lampHeight);
            mapRoot.Configure(seed, net.mapHalfSize, cfg.warnHalfSize, 790f, spawnPoints.ToArray(), heads, net, cfg);
            Directory.CreateDirectory("Assets/_Project/Resources");
            var catalog = AssetDatabase.LoadAssetAtPath<DestinationCatalog>(CatalogPath);
            if (catalog == null) { catalog = ScriptableObject.CreateInstance<DestinationCatalog>(); AssetDatabase.CreateAsset(catalog, CatalogPath); }
            catalog.entries = DestinationCatalog.FromLayout(layout);
            EditorUtility.SetDirty(catalog);
            mapRoot.SetDestinations(catalog.entries);
            foreach (var e in catalog.entries) report.AppendLine($"destination {e.mapId} '{e.displayName}' ({e.kind}, {e.district}): drop ({e.drop.x:0.0}, {e.drop.z:0.0}) heading {e.heading:0}");

            // ---- runtime systems ----
            var sys = new GameObject("MapSystems"); sys.transform.SetParent(root.transform, false);
            sys.AddComponent<MapLodController>().Configure(chunks.ToArray());
            sys.AddComponent<PropInstancer>().Configure(instanced);
            var tod = UnityEngine.Object.FindAnyObjectByType<TimeOfDaySystem>();
            sys.AddComponent<StreetLightingController>().Configure(tod, mapRoot, cfg.maxRealStreetLights, cfg.streetLightRange);
            sys.AddComponent<MapBoundaryGuard>();
            sys.AddComponent<SpawnTeleporter>();
            sys.AddComponent<MapDevRig>();

            // the car starts at the first spawn point
            var playerSpawn = GameObject.Find("PlayerSpawn");
            if (playerSpawn != null && spawnPoints.Count > 0)
                playerSpawn.transform.SetPositionAndRotation(spawnPoints[0].transform.position + Vector3.up * 0.2f, spawnPoints[0].transform.rotation);
            var cam = Camera.main;
            int minimapOnly = LayerMask.NameToLayer("MinimapOnly");
            if (cam != null && minimapOnly >= 0) cam.cullingMask &= ~(1 << minimapOnly);   // the flat blue minimap water must never show in the main view
            if (cam != null) cam.farClipPlane = 1000f;   // fog hides almost everything beyond ~700 m; the far clip lets the mountains show through it

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            report.AppendLine(terrainReport);
            report.AppendLine($"chunks: {chunks.Count} (cell {cfg.chunkSize} m); baked static triangles: {geo.TotalTriangles()}");
            foreach (var kv in tris) report.AppendLine($"  {kv.Key}: {kv.Value} triangles");
            report.AppendLine("instanced: " + string.Join(", ", Array.ConvertAll(instanced, e => $"{e.name} x{CountInstances(e)} ({e.mesh.triangles.Length / 3} tris each)")));
            report.AppendLine($"generation time {sw.Elapsed.TotalSeconds:0.0} s");
            File.WriteAllText(ReportPath, report.ToString());
            Debug.Log("[RealDrive] Map generated.\n" + report);
        }

        static int CountInstances(PropInstancer.Entry e) { int n = 0; foreach (var b in e.batches) n += b.matrices.Length; return n; }

        // ------------------------------------------------------------------ materials

        static Mats BuildMaterials()
        {
            Directory.CreateDirectory(MaterialDir);
            var m = new Mats();
            m.roadStreet = Lit("Road_Street", MapTextureFactory.RoadStreet, 1f, 0.18f, false);
            m.roadRing = Lit("Road_Ring", MapTextureFactory.RoadRing, 1f, 0.18f, false);
            m.asphalt = Lit("Asphalt", MapTextureFactory.Asphalt, 1f, 0.18f, false);
            m.markings = Lit("Markings_Crosswalk", MapTextureFactory.Crosswalk, 1f, 0.2f, true);
            m.sidewalk = Lit("Sidewalk", MapTextureFactory.Concrete, 1f, 0.1f, false);
            m.grass = Lit("Grass", MapTextureFactory.Grass, 1f / 16f, 0.05f, false);
            m.dirt = Lit("Dirt", MapTextureFactory.Dirt, 1f / 6f, 0.04f, false);
            m.building = Custom("Building", 1, MapTextureFactory.Facade, 0.12f);
            m.buildingFar = Custom("Building_Far", 0, null, 0.1f);
            m.props = Custom("Props", 0, null, 0.12f);
            m.signs = Custom("Signs", 2, MapTextureFactory.Signs, 0.25f);
            m.terrain = Custom("Terrain", 4, null, 0.03f);
            m.water = WaterMaterial("Water");
            m.minimapWater = MinimapWaterMaterial("MinimapWater");
            m.physAsphalt = Phys("Asphalt", 0.95f, 0.9f); m.physGrass = Phys("Grass", 0.6f, 0.55f);
            m.physDirt = Phys("Dirt", 0.72f, 0.65f); m.physConcrete = Phys("Concrete", 0.85f, 0.8f);
            AssetDatabase.SaveAssets();
            return m;
        }

        static Material Lit(string name, string texPath, float tiling, float smoothness, bool alphaClip)
        {
            string path = $"{MaterialDir}/PLACEHOLDER_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader not found");
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            if (alphaClip)
            {
                mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.4f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material Custom(string name, int mode, string texPath, float smoothness)
        {
            string path = $"{MaterialDir}/PLACEHOLDER_{name}.mat";
            var shader = Shader.Find("RealDrive/PlaceholderLit");
            if (shader == null) throw new InvalidOperationException("RealDrive/PlaceholderLit shader not found (compile error?)");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetFloat("_Mode", mode);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetColor("_BaseColor", Color.white);
            if (texPath != null) mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material WaterMaterial(string name)
        {
            string path = $"{MaterialDir}/PLACEHOLDER_{name}.mat";
            var shader = Shader.Find("RealDrive/Water");
            if (shader == null) throw new InvalidOperationException("RealDrive/Water shader not found (compile error?)");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetColor("_Tint", Color.white);
            mat.renderQueue = 2990;
            mat.enableInstancing = false;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material MinimapWaterMaterial(string name)
        {
            string path = $"{MaterialDir}/PLACEHOLDER_{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetColor("_BaseColor", new Color(0.24f, 0.50f, 0.82f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static PhysicsMaterial Phys(string name, float dynamicFriction, float staticFriction)
        {
            string path = $"{MaterialDir}/Phys_{name}.asset";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (pm == null) { pm = new PhysicsMaterial(name); AssetDatabase.CreateAsset(pm, path); }
            pm.dynamicFriction = dynamicFriction; pm.staticFriction = staticFriction; pm.bounciness = 0f;
            pm.frictionCombine = PhysicsMaterialCombine.Average; pm.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(pm);
            return pm;
        }

        // ------------------------------------------------------------------ dirt patches, boundary walls (the ground itself is the terrain, see BuildTerrain)

        static void BuildGroundAndBoundary(Transform parent, MapSettings cfg, RoadNetworkData net, MapLayout layout, Mats mats)
        {
            var dirtRoot = new GameObject("DirtPatches"); dirtRoot.transform.SetParent(parent, false);
            foreach (var d in layout.dirtPatches)
            {
                var b = new MeshBucket();
                float y = cfg.dirtHeight;
                float x0 = d.center.x - d.size.x * 0.5f, x1 = d.center.x + d.size.x * 0.5f, z0 = d.center.y - d.size.y * 0.5f, z1 = d.center.y + d.size.y * 0.5f;
                b.AddQuad(new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), Vector3.up,
                          new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0), new Color32(255, 255, 255, 255));
                var mesh = SaveMesh(MapGeometry.ToMesh(b, "Dirt_" + d.name), "Dirt_" + d.name);
                var go = MakeObject(dirtRoot.transform, "Dirt_" + d.name, mesh, mats.dirt, false);
                var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(d.size.x, 1f, d.size.y); bc.center = new Vector3(d.center.x, y - 0.5f, d.center.y); bc.sharedMaterial = mats.physDirt;
                go.AddComponent<SurfaceMarker>().Surface = SurfaceType.Dirt;
            }

            var walls = new GameObject("BoundaryWalls"); walls.transform.SetParent(parent, false);
            float e = net.mapHalfSize, t = 10f, len = e * 2f + 40f;
            AddWall(walls.transform, "East", new Vector3(e + t * 0.5f, 50f, 0), new Vector3(t, 120f, len));
            AddWall(walls.transform, "West", new Vector3(-e - t * 0.5f, 50f, 0), new Vector3(t, 120f, len));
            AddWall(walls.transform, "North", new Vector3(0, 50f, e + t * 0.5f), new Vector3(len, 120f, t));
            AddWall(walls.transform, "South", new Vector3(0, 50f, -e - t * 0.5f), new Vector3(len, 120f, t));
        }

        static void AddWall(Transform parent, string name, Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Wall_" + name); go.transform.SetParent(parent, false);
            var c = go.AddComponent<BoxCollider>(); c.center = centre; c.size = size;
        }


        // ------------------------------------------------------------------ terrain, water, bridges (PROMPT_33)

        static string BuildTerrain(Transform parent, RoadNetworkData net, MapSettings cfg, Mats mats)
        {
            var sb = new StringBuilder();
            int seed = net.seed;
            var terrainRoot = new GameObject("Terrain"); terrainRoot.transform.SetParent(parent, false);
            var plans = MapTerrainMesh.Plan(cfg.chunkSize);
            int[] tierChunks = new int[3], tierTris = new int[3]; int colliders = 0;
            foreach (var p in plans)
            {
                var mesh = MapTerrainMesh.BuildChunk(p, seed);
                SaveMesh(mesh, p.Name);
                var go = MakeObject(terrainRoot.transform, p.Name, mesh, mats.terrain, false);
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                if (p.collider)
                {
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; mc.sharedMaterial = mats.physGrass;
                    go.AddComponent<SurfaceMarker>().Surface = SurfaceType.Grass;
                    colliders++;
                }
                go.AddComponent<TerrainChunk>().Configure(p.tier, p.centre, p.half, go.GetComponent<MeshRenderer>());
                tierChunks[p.tier]++; tierTris[p.tier] += mesh.triangles.Length / 3;
            }
            sb.AppendLine($"terrain: {plans.Count} chunks (250 m), tier0 fine {tierChunks[0]} ({tierTris[0]} tris, {MapTerrainMesh.ChunkSize / MapTerrainMesh.FineCells:0.0} m cells), tier1 far {tierChunks[1]} ({tierTris[1]} tris, {MapTerrainMesh.ChunkSize / MapTerrainMesh.FarCells:0.0} m cells), tier2 mountains {tierChunks[2]} ({tierTris[2]} tris, {MapTerrainMesh.ChunkSize / MapTerrainMesh.MountainCells:0.0} m cells); {colliders} MeshColliders (play area only)");

            // water: one mesh, one material, no shadows
            var waterMesh = SaveMesh(MapWaterMesh.Build("Water", false, default, MapTerrain.WaterLevel, seed), "Water");
            var water = MakeObject(parent, "Water", waterMesh, mats.water, false);
            water.GetComponent<MeshRenderer>().receiveShadows = false;
            GameObjectUtility.SetStaticEditorFlags(water, StaticEditorFlags.OccludeeStatic);
            sb.AppendLine($"water: {waterMesh.triangles.Length / 3} triangles, 1 draw call, level {MapTerrain.WaterLevel} m");

            // minimap: the same shapes as a flat blue mesh on the minimap-only layer (drawn below the roads)
            int only = LayerMask.NameToLayer("MinimapOnly");
            if (only >= 0)
            {
                var flat = SaveMesh(MapWaterMesh.Build("MinimapWater", true, new Color32(255, 255, 255, 255), -0.6f, seed), "MinimapWater");
                var mw = MakeObject(parent, "MinimapWater", flat, mats.minimapWater, false);
                mw.layer = only; mw.GetComponent<MeshRenderer>().receiveShadows = false;
                sb.AppendLine("minimap water: flat blue copy on layer MinimapOnly");
            }
            else sb.AppendLine("minimap water: SKIPPED (layer MinimapOnly missing, run Real Drive > UI > Build Gameplay HUD first)");

            // bridges
            var bridgesRoot = new GameObject("Bridges"); bridgesRoot.transform.SetParent(parent, false);
            var spans = MapBridges.Find(net);
            foreach (var b in spans)
            {
                var bucket = MapBridges.Build(b, seed);
                var mesh = SaveMesh(MapGeometry.ToMesh(bucket, b.name), b.name);
                var go = MakeObject(bridgesRoot.transform, b.name, mesh, mats.props, true);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; mc.sharedMaterial = mats.physConcrete;
                go.AddComponent<SurfaceMarker>().Surface = SurfaceType.Concrete;
                Vector2 m = b.Mid;
                sb.AppendLine($"bridge {b.name}: segment {b.segment}, length {b.Length:0.0} m, deck width {b.deckHalfWidth * 2f:0.0} m, {MapBridges.PierPositions(b).Length * 2} pier columns, {bucket.TriangleCount} triangles, at ({m.x:0}, {m.y:0})");
            }

            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------ chunks

        static Mesh SaveMesh(Mesh m, string name)
        {
            if (m == null) return null;
            m.name = name;
            AssetDatabase.CreateAsset(m, $"{MeshDir}/{name}.asset");
            return m;
        }

        static GameObject MakeObject(Transform parent, string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            Setup(r, shadows);
            return go;
        }

        static void Setup(Renderer r, bool castShadows)
        {
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static Mesh CombineLayers(MapGeometry geo, int cell, MapLayer[] layers, string name, bool attributes, out List<MapLayer> used)
        {
            used = new List<MapLayer>();
            var verts = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color32>();
            var subs = new List<List<int>>();
            foreach (var layer in layers)
            {
                if (!geo.TryGet(layer, cell, out var b)) continue;
                int off = verts.Count;
                verts.AddRange(b.Vertices); nrm.AddRange(b.Normals); uv.AddRange(b.Uvs); col.AddRange(b.Colors);
                var idx = new List<int>(b.Indices.Count);
                foreach (int i in b.Indices) idx.Add(i + off);
                subs.Add(idx); used.Add(layer);
            }
            if (used.Count == 0) return null;
            var m = new Mesh { name = name };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            if (attributes) { m.SetNormals(nrm); m.SetUVs(0, uv); m.SetColors(col); }
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i, true);
            m.RecalculateBounds();
            return m;
        }

        static Material MaterialFor(MapLayer l, Mats m)
        {
            switch (l)
            {
                case MapLayer.RoadStreet: return m.roadStreet;
                case MapLayer.RoadRing: return m.roadRing;
                case MapLayer.Asphalt: return m.asphalt;
                case MapLayer.Markings: return m.markings;
                case MapLayer.Sidewalk: return m.sidewalk;
                case MapLayer.Building: return m.building;
                case MapLayer.BuildingFar: return m.buildingFar;
                case MapLayer.Props: return m.props;
                default: return m.signs;
            }
        }

        static MapChunk BuildChunk(Transform parent, MapGeometry geo, int cell, Mats mats, Dictionary<string, int> tris)
        {
            int cx = cell % geo.Cells, cz = cell / geo.Cells;
            string id = $"{cx}_{cz}";
            var go = new GameObject("Chunk_" + id); go.transform.SetParent(parent, false);
            var flags = StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic;
            Renderer roadsR = null, nearR = null, farR = null, propsR = null, signsR = null;

            var roadLayers = new[] { MapLayer.RoadStreet, MapLayer.RoadRing, MapLayer.Asphalt, MapLayer.Markings, MapLayer.Sidewalk };
            var roadMesh = CombineLayers(geo, cell, roadLayers, "Roads_" + id, true, out var usedRoad);
            if (roadMesh != null)
            {
                SaveMesh(roadMesh, "Roads_" + id);
                var r = new GameObject("Roads"); r.transform.SetParent(go.transform, false);
                r.AddComponent<MeshFilter>().sharedMesh = roadMesh;
                var mr = r.AddComponent<MeshRenderer>();
                var ms = new Material[usedRoad.Count];
                for (int i = 0; i < ms.Length; i++) ms[i] = MaterialFor(usedRoad[i], mats);
                mr.sharedMaterials = ms; Setup(mr, false); roadsR = mr;
                GameObjectUtility.SetStaticEditorFlags(r, flags);
                foreach (var l in usedRoad) Add(tris, l.ToString(), geo, l, cell);

                var asph = CombineLayers(geo, cell, new[] { MapLayer.RoadStreet, MapLayer.RoadRing, MapLayer.Asphalt }, "RoadCol_" + id, false, out _);
                if (asph != null)
                {
                    SaveMesh(asph, "RoadCol_" + id);
                    var c = new GameObject("RoadCollider"); c.transform.SetParent(go.transform, false);
                    var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = asph; mc.sharedMaterial = mats.physAsphalt;
                    c.AddComponent<SurfaceMarker>().Surface = SurfaceType.Asphalt;
                }
                var conc = CombineLayers(geo, cell, new[] { MapLayer.Sidewalk }, "SidewalkCol_" + id, false, out _);
                if (conc != null)
                {
                    SaveMesh(conc, "SidewalkCol_" + id);
                    var c = new GameObject("SidewalkCollider"); c.transform.SetParent(go.transform, false);
                    var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = conc; mc.sharedMaterial = mats.physConcrete;
                    c.AddComponent<SurfaceMarker>().Surface = SurfaceType.Concrete;
                }
            }

            var nearMesh = CombineLayers(geo, cell, new[] { MapLayer.Building }, "BuildingsNear_" + id, true, out _);
            var farMesh = CombineLayers(geo, cell, new[] { MapLayer.BuildingFar }, "BuildingsFar_" + id, true, out _);
            if (nearMesh != null)
            {
                SaveMesh(nearMesh, "BuildingsNear_" + id);
                var o = MakeObject(go.transform, "Buildings_LOD0", nearMesh, mats.building, true);
                nearR = o.GetComponent<Renderer>(); GameObjectUtility.SetStaticEditorFlags(o, flags);
                Add(tris, "Building(LOD0)", geo, MapLayer.Building, cell);
            }
            if (farMesh != null)
            {
                SaveMesh(farMesh, "BuildingsFar_" + id);
                var o = MakeObject(go.transform, "Buildings_LOD1", farMesh, mats.buildingFar, false);
                farR = o.GetComponent<Renderer>(); farR.enabled = false; GameObjectUtility.SetStaticEditorFlags(o, flags);
                Add(tris, "Building(LOD1)", geo, MapLayer.BuildingFar, cell);
                var colMesh = CombineLayers(geo, cell, new[] { MapLayer.BuildingFar }, "BuildingCol_" + id, false, out _);
                SaveMesh(colMesh, "BuildingCol_" + id);
                var c = new GameObject("BuildingCollider"); c.transform.SetParent(go.transform, false);
                var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = colMesh; mc.sharedMaterial = mats.physConcrete;
                c.AddComponent<SurfaceMarker>().Surface = SurfaceType.Concrete;
            }

            var propMesh = CombineLayers(geo, cell, new[] { MapLayer.Props, MapLayer.Signs }, "Props_" + id, true, out var usedProps);
            if (propMesh != null)
            {
                SaveMesh(propMesh, "Props_" + id);
                var o = new GameObject("Props"); o.transform.SetParent(go.transform, false);
                o.AddComponent<MeshFilter>().sharedMesh = propMesh;
                var pr = o.AddComponent<MeshRenderer>();
                var pm = new Material[usedProps.Count];
                for (int i = 0; i < pm.Length; i++) pm[i] = MaterialFor(usedProps[i], mats);
                pr.sharedMaterials = pm; Setup(pr, false); propsR = pr;
                Add(tris, "Props(merged)", geo, MapLayer.Props, cell);
                Add(tris, "Signs", geo, MapLayer.Signs, cell);
                var colMesh = CombineLayers(geo, cell, new[] { MapLayer.Props }, "PropCol_" + id, false, out _);
                if (colMesh != null)
                {
                    SaveMesh(colMesh, "PropCol_" + id);
                    var c = new GameObject("PropCollider"); c.transform.SetParent(go.transform, false);
                    var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = colMesh; mc.sharedMaterial = mats.physConcrete;
                }
            }

            var chunk = go.AddComponent<MapChunk>();
            chunk.Configure(new Vector2Int(cx, cz), geo.CellCenter(cell), geo.ChunkSize * 0.5f, roadsR, nearR, farR, propsR, signsR);
            return chunk;
        }

        static void Add(Dictionary<string, int> tris, string key, MapGeometry geo, MapLayer l, int cell)
        {
            if (!geo.TryGet(l, cell, out var b)) return;
            tris.TryGetValue(key, out int v); tris[key] = v + b.TriangleCount;
        }

        // ------------------------------------------------------------------ instanced props

        static PropInstancer.Entry[] BuildInstancedProps(Transform parent, MapGeometry geo, MapSettings cfg, MapLayout layout, Mats mats)
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                SaveMesh(MapMeshBuilder.BuildConeMesh(), "PLACEHOLDER_Cone");
                for (int i = 0; i < 3; i++) SaveMesh(MapMeshBuilder.BuildTreeMesh(i), "PLACEHOLDER_Tree" + i);
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();
            var lampAssets = LampBuilder.BuildAssets(cfg.lampHeight);
            var cone = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/PLACEHOLDER_Cone.asset");
            var trees = new Mesh[3];
            for (int i = 0; i < 3; i++) trees[i] = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/PLACEHOLDER_Tree{i}.asset");

            var entries = new List<PropInstancer.Entry>();
            var hosts = new Dictionary<int, GameObject>();
            GameObject ColliderHost(int cell)
            {
                if (hosts.TryGetValue(cell, out var g)) return g;
                int cx = cell % geo.Cells, cz = cell / geo.Cells;
                g = new GameObject($"PropColliders_{cx}_{cz}"); g.transform.SetParent(parent, false);
                hosts[cell] = g; return g;
            }

            PropInstancer.Entry Make(string name, Mesh mesh, Material mat, float maxDist, List<(Vector3 pos, float yaw, float scale)> items,
                                      Action<GameObject, Vector3, float> collider)
            {
                // instanced batches cover 2 x 2 chunks (fewer, larger draw calls); colliders stay per chunk
                const float batchSize = 250f;
                var byCell = new Dictionary<int, List<Matrix4x4>>();
                int perRow = Mathf.CeilToInt(geo.Half * 2f / batchSize);
                foreach (var it in items)
                {
                    int bx = Mathf.Clamp(Mathf.FloorToInt((it.pos.x + geo.Half) / batchSize), 0, perRow - 1), bz = Mathf.Clamp(Mathf.FloorToInt((it.pos.z + geo.Half) / batchSize), 0, perRow - 1);
                    int key = bz * perRow + bx;
                    if (!byCell.TryGetValue(key, out var list)) byCell[key] = list = new List<Matrix4x4>();
                    list.Add(Matrix4x4.TRS(it.pos, Quaternion.Euler(0f, it.yaw, 0f), Vector3.one * it.scale));
                    collider?.Invoke(ColliderHost(geo.CellOf(it.pos.x, it.pos.z)), it.pos, it.scale);
                }
                var batches = new List<PropInstancer.ChunkBatch>();
                var cells = new List<int>(byCell.Keys); cells.Sort();
                foreach (int key in cells)
                {
                    int bx = key % perRow, bz = key / perRow;
                    batches.Add(new PropInstancer.ChunkBatch { centre = new Vector3(-geo.Half + (bx + 0.5f) * batchSize, 0f, -geo.Half + (bz + 0.5f) * batchSize), radius = batchSize * 0.75f, matrices = byCell[key].ToArray() });
                }
                return new PropInstancer.Entry { name = name, mesh = mesh, material = mat, maxDistance = maxDist, batches = batches.ToArray() };
            }

            var lampItems = new List<(Vector3, float, float)>();
            foreach (var l in layout.lamps) lampItems.Add((l.pos, l.yaw, 1f));
            entries.Add(Make(LampBuilder.LampsEntry, lampAssets.lamp, lampAssets.lampMat, 120f, lampItems,
                (host, p, s) => { var c = host.AddComponent<CapsuleCollider>(); c.direction = 1; c.radius = 0.14f; c.height = cfg.lampHeight; c.center = p + Vector3.up * (cfg.lampHeight * 0.5f); }));
            entries.Add(new PropInstancer.Entry { name = LampBuilder.GlowEntry, mesh = lampAssets.glow, material = lampAssets.glowMat, maxDistance = 120f, batches = entries[entries.Count - 1].batches, nightOnly = true });
            for (int v = 0; v < 3; v++)
            {
                var items = new List<(Vector3, float, float)>();
                foreach (var t in layout.trees) if (t.variant % 3 == v) items.Add((t.pos, t.yaw, t.scale));
                entries.Add(Make("Trees" + v, trees[v], mats.props, 150f, items,
                    (host, p, s) => { var c = host.AddComponent<CapsuleCollider>(); c.direction = 1; c.radius = 0.3f * s; c.height = 3f * s; c.center = p + Vector3.up * (1.5f * s); }));
            }
            var coneItems = new List<(Vector3, float, float)>();
            foreach (var c in layout.cones) coneItems.Add((c.pos, 0f, 1f));
            entries.Add(Make("Cones", cone, mats.props, 70f, coneItems,
                (host, p, s) => { var c = host.AddComponent<CapsuleCollider>(); c.direction = 1; c.radius = 0.18f; c.height = 0.7f; c.center = p + Vector3.up * 0.35f; }));
            return entries.ToArray();
        }
    }
}
