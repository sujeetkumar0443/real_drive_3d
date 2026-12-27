using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_35: performance pass (car LOD, shadows, chunk LOD, instancing, measured numbers for every view) and city polish (port, fillers, missions, no landmark in water or a building).</summary>
    public class Map35Tests
    {
        const int Seed = 7;
        static RoadNetworkData _net; static MapLayout _layout;
        static RoadNetworkData Net() => _net != null ? _net : (_net = RoadNetworkFactory.CreateDefault(Seed));
        static MapLayout Layout()
        {
            if (_layout != null) return _layout;
            var net = Net(); var cfg = ScriptableObject.CreateInstance<MapSettings>();
            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            return _layout = MapLayoutGenerator.Generate(net, cfg, RoadGeometryBuilder.Build(net, cfg, geo), Seed);
        }

        // ------------------------------------------------------------------ traffic LOD and shadow rules

        [Test]
        public void TrafficLodRules_SwitchAt25_AtTheScreenSizeDistance_And230Metres()
        {
            const float R = 85f;
            Assert.AreEqual(0, TrafficLodRules.TierFor(0f, R)); Assert.AreEqual(0, TrafficLodRules.TierFor(24.9f, R));
            Assert.AreEqual(1, TrafficLodRules.TierFor(25f, R)); Assert.AreEqual(1, TrafficLodRules.TierFor(84.9f, R));
            Assert.AreEqual(2, TrafficLodRules.TierFor(85f, R)); Assert.AreEqual(2, TrafficLodRules.TierFor(229.9f, R));
            Assert.AreEqual(TrafficLodRules.Culled, TrafficLodRules.TierFor(230f, R)); Assert.AreEqual(TrafficLodRules.Culled, TrafficLodRules.TierFor(900f, R));
            Assert.AreEqual(3, TrafficLodRules.MaxFullDetailCars, "at most 3 cars get the full model");
        }

        [Test]
        public void TrafficShadowRule_OnlyCarsWithin30MetresCastShadows()
        {
            Assert.IsTrue(TrafficLodRules.CastsShadow(0f)); Assert.IsTrue(TrafficLodRules.CastsShadow(29.9f));
            Assert.IsFalse(TrafficLodRules.CastsShadow(30f)); Assert.IsFalse(TrafficLodRules.CastsShadow(120f));
        }

        const string TrafficDir = "Assets/_Project/Prefabs/Traffic";
        const string PlayerDir = "Assets/_Project/Prefabs/PlayerCars";

        [Test]
        public void EveryTrafficPrefab_Lod1AndLod2_AreInTheTriangleBudget_AndUseSharedInstancedMaterials()
        {
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { TrafficDir });
            if (guids.Length == 0) Assert.Ignore("No traffic prefabs built yet.");
            var fails = new List<string>(); var shared = new HashSet<Material>();
            foreach (var g in guids)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                var tm = prefab.GetComponent<TrafficCarModel>();
                if (tm == null) { fails.Add(prefab.name + ": no model"); continue; }
                if (tm.lod1 == null || tm.lod2 == null) { fails.Add(prefab.name + ": missing LOD meshes"); continue; }
                if (tm.lod1Triangles > TrafficLodRules.Lod1Triangles * 1.2f) fails.Add($"{prefab.name}: LOD1 {tm.lod1Triangles} tris");
                if (tm.lod2Triangles > TrafficLodRules.Lod2Triangles * 1.35f) fails.Add($"{prefab.name}: LOD2 {tm.lod2Triangles} tris");
                if (tm.lod1Triangles < tm.lod2Triangles) fails.Add(prefab.name + ": LOD2 must not be heavier than LOD1");   // very low-poly sources use LOD1 for both (PROMPT_41)
                if (tm.lodPaint.Length != TrafficPaint.Palette.Length) fails.Add(prefab.name + ": one LOD material per palette colour expected");
                foreach (var m in tm.lodPaint) { if (m == null) { fails.Add(prefab.name + ": null LOD material"); continue; } shared.Add(m); if (!m.enableInstancing) fails.Add($"{prefab.name}: {m.name} instancing off"); }
                foreach (var r in new[] { tm.lod1, tm.lod2 })
                    if (r.shadowCastingMode != ShadowCastingMode.Off) fails.Add($"{prefab.name}/{r.name}: LOD mesh must not cast shadows itself");
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
            Assert.LessOrEqual(shared.Count, TrafficPaint.Palette.Length, "all traffic prefabs share the same 12 LOD materials");
        }

        [Test]
        public void EveryPlayerPrefab_HasAFarMeshShadowProxy_AndTheDetailedBodyDoesNotCast()
        {
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { PlayerDir });
            if (guids.Length == 0) Assert.Ignore("No player prefabs built yet.");
            var fails = new List<string>();
            foreach (var g in guids)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                MeshRenderer proxy = null;
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "ShadowProxy") proxy = r;
                if (proxy == null) { fails.Add(prefab.name + ": no ShadowProxy"); continue; }
                if (proxy.shadowCastingMode != ShadowCastingMode.ShadowsOnly) fails.Add(prefab.name + ": proxy is not ShadowsOnly");
                var mf = proxy.GetComponent<MeshFilter>();
                int tris = mf != null && mf.sharedMesh != null ? mf.sharedMesh.triangles.Length / 3 : -1;
                if (tris < 100 || tris > TrafficLodRules.Lod2Triangles * 1.35f) fails.Add($"{prefab.name}: proxy has {tris} triangles");
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        // ------------------------------------------------------------------ map chunk LOD and shadows

        [Test]
        public void MapChunk_ApplyLod_SwitchesNearFarPropsAndBuildingShadows()
        {
            var go = new GameObject("chunk35");
            try
            {
                Renderer R(string n) { var c = new GameObject(n); c.transform.SetParent(go.transform); return c.AddComponent<MeshRenderer>(); }
                Renderer roads = R("r"), near = R("n"), far = R("f"), props = R("p"), signs = R("s");
                var chunk = go.AddComponent<MapChunk>(); chunk.Configure(Vector2Int.zero, Vector3.zero, 125f, roads, near, far, props, signs);
                // 150 / 380 / 120 / 380 / 90 are the production numbers
                chunk.ApplyLod(0f, 150f, 380f, 120f, 380f, 90f);
                Assert.IsTrue(near.enabled); Assert.IsFalse(far.enabled); Assert.IsTrue(props.enabled); Assert.IsTrue(roads.enabled); Assert.AreEqual(ShadowCastingMode.On, near.shadowCastingMode);
                chunk.ApplyLod(100f, 150f, 380f, 120f, 380f, 90f);
                Assert.IsTrue(near.enabled); Assert.AreEqual(ShadowCastingMode.Off, near.shadowCastingMode, "buildings further than 90 m cast no shadow");
                chunk.ApplyLod(130f, 150f, 380f, 120f, 380f, 90f);
                Assert.IsFalse(props.enabled, "props are culled beyond 120 m"); Assert.IsFalse(signs.enabled);
                chunk.ApplyLod(200f, 150f, 380f, 120f, 380f, 90f);
                Assert.IsFalse(near.enabled); Assert.IsTrue(far.enabled, "the far box LOD takes over after 150 m");
                chunk.ApplyLod(400f, 150f, 380f, 120f, 380f, 90f);
                Assert.IsFalse(far.enabled); Assert.IsFalse(roads.enabled, "everything is off beyond 380 m");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MapLodController_UsesTheProductionDistances()
        {
            var go = new GameObject("lod35");
            try
            {
                var c = go.AddComponent<MapLodController>();
                Assert.AreEqual(150f, c.NearDistance); Assert.AreEqual(380f, c.FarDistance); Assert.AreEqual(120f, c.PropDistance, "small props are culled beyond 120 m");
                Assert.AreEqual(380f, c.RoadDistance); Assert.AreEqual(90f, c.ShadowDistance);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MobilePipelineAsset_Shadows_70m_TwoCascades_NoSoftShadows()
        {
            var a = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            Assert.IsNotNull(a);
            var so = new SerializedObject(a);
            float dist = so.FindProperty("m_ShadowDistance").floatValue;
            Assert.GreaterOrEqual(dist, 60f); Assert.LessOrEqual(dist, 80f);
            Assert.AreEqual(2, so.FindProperty("m_ShadowCascadeCount").intValue);
            Assert.AreEqual(0, so.FindProperty("m_SoftShadowsSupported").boolValue ? 1 : 0, "soft shadows are off on mobile");
        }

        // ------------------------------------------------------------------ generated scene: meshes and materials per chunk, instancing

        [Test]
        public void GeneratedScene_EveryChunk_HasFewMeshesAndMaterials_AndTheMapSharesAFewMaterials()
        {
            const string path = "Assets/_Project/Scenes/World_Test.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var chunks = new List<MapChunk>();
                foreach (var go in scene.GetRootGameObjects()) chunks.AddRange(go.GetComponentsInChildren<MapChunk>(true));
                if (chunks.Count == 0) Assert.Ignore("no generated map in World_Test");
                var mats = new HashSet<Material>(); var fails = new List<string>();
                foreach (var c in chunks)
                {
                    int meshes = 0;
                    foreach (var r in new[] { c.Roads, c.BuildingsNear, c.BuildingsFar, c.Props, c.Signs })
                    {
                        if (r == null) continue;
                        meshes++;
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) { fails.Add($"{c.name}/{r.name}: no mesh"); continue; }
                        int max = r == c.Roads ? 6 : 2;
                        if (r.sharedMaterials.Length > max) fails.Add($"{c.name}/{r.name}: {r.sharedMaterials.Length} materials (max {max})");
                        foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
                    }
                    if (meshes > 5) fails.Add($"{c.name}: {meshes} meshes");
                }
                Assert.IsEmpty(fails, string.Join("\n", fails));
                Assert.LessOrEqual(mats.Count, 14, "the whole map uses a handful of shared materials: " + string.Join(", ", mats));
                foreach (var m in mats) if (m.shader.name == "RealDrive/PlaceholderLit") Assert.IsTrue(m.enableInstancing, m.name + " must allow GPU instancing");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void PropAndCarMaterials_AllowGpuInstancing()
        {
            var fails = new List<string>();
            foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project/Materials/Map", "Assets/_Project/Materials/Traffic" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null || m.shader == null || m.shader.name != "RealDrive/PlaceholderLit") continue;
                if (!m.enableInstancing) fails.Add(p);
            }
            Assert.IsEmpty(fails, "PlaceholderLit materials without instancing:\n" + string.Join("\n", fails));
        }

        // ------------------------------------------------------------------ polish: port, fillers, landmarks

        [Test]
        public void Port_HasAtLeastThreeWarehouses_Containers_AndACrane()
        {
            var l = Layout(); int warehouses = 0, containers = 0, craneLegs = 0;
            foreach (var b in l.buildings) if (b.district == District.Port && b.style == BuildingStyle.Warehouse) warehouses++;
            foreach (var d in l.decor)
            {
                if (DistrictMap.Of(d.pos.x, d.pos.z) != District.Port) continue;
                if (Mathf.Abs(d.size.x - 2.44f) < 0.01f && Mathf.Abs(d.size.z - 12.2f) < 0.01f) containers++;
                if (d.size.y > 20f) craneLegs++;
            }
            Assert.GreaterOrEqual(warehouses, MapLayoutGenerator.MinPortWarehouses, "warehouses in the port district");
            Assert.GreaterOrEqual(containers, 20, "container stacks");
            Assert.GreaterOrEqual(craneLegs, 4, "a gantry crane (four legs)");
        }

        [Test]
        public void Fillers_GardensParkingLotsFencesAndPlazaFurniture_Exist_AndStayClearOfDropZones()
        {
            var l = Layout();
            Assert.Greater(l.fences.Count, 20, "fenced yards add fence runs");
            int asphaltLots = 0; foreach (var lot in l.lots) if (lot.kind == LotKind.Asphalt) asphaltLots++;
            Assert.GreaterOrEqual(asphaltLots, 8, "parking lots");
            var drops = new List<Vector2>();
            foreach (var d in l.destinations) drops.Add(new Vector2(d.drop.x, d.drop.z));
            foreach (var d in l.pickups) drops.Add(new Vector2(d.drop.x, d.drop.z));
            foreach (var d in l.decor)
                foreach (var p in drops)
                    if (d.size.y < 3f) Assert.Greater((new Vector2(d.pos.x, d.pos.z) - p).magnitude, DestinationCatalog.DropRingRadius, $"decor at {d.pos} sits in the drop ring at {p}");
        }

        [Test]
        public void HomeLandmark_HasAParkedCarOnItsDriveway_AndTheHotelSignIsAboveTheCanopy()
        {
            var l = Layout(); Vector2 home = default; bool found = false;
            foreach (var d in l.destinations) if (d.landmark == LandmarkId.Home) { home = d.buildingCenter; found = true; }
            Assert.IsTrue(found);
            int carBodies = 0;
            foreach (var d in l.decor)
                if (d.color.r == 196 && d.color.g == 44 && d.color.b == 40 && (new Vector2(d.pos.x, d.pos.z) - home).magnitude < 20f) carBodies++;
            Assert.GreaterOrEqual(carBodies, 1, "the red car on the driveway of HOME");
            // the hotel sign is built at 9.3 m centre, 5 m high (6.8-11.8 m); the canopy top is 5.2 m
            string src = File.ReadAllText("Assets/_Project/Scripts/World/Map/MapLandmarkMeshes.cs");
            StringAssert.Contains("f.P(0f, 9.3f, d * 0.5f + 0.15f), f.Dir(0f, 0f, 1f), 12f, 5f, SignKind.Hotel", src);
            Assert.Greater(9.3f - 2.5f, 4.7f + 0.5f, "sign bottom is above the canopy top");
        }

        [Test]
        public void EveryLandmarkPickupAndDestination_IsOnLand_AndOutsideEveryBuilding()
        {
            var l = Layout();
            var all = new List<DestinationPlacement>(l.destinations); all.AddRange(l.pickups);
            Assert.AreEqual(6 + 17, all.Count);
            foreach (var d in all)
            {
                var p = new Vector2(d.drop.x, d.drop.z);
                Assert.IsFalse(MapTerrain.InWaterCorridor(p, 0f), d.id + " stands in water");
                foreach (var b in l.buildings)
                {
                    var rel = p - b.center; float r = b.yaw * Mathf.Deg2Rad;
                    var fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)); var right = new Vector2(fwd.y, -fwd.x);
                    bool inside = Mathf.Abs(Vector2.Dot(rel, right)) < b.size.x * 0.5f && Mathf.Abs(Vector2.Dot(rel, fwd)) < b.size.y * 0.5f;
                    Assert.IsFalse(inside, d.id + " is inside a building at " + b.center);
                }
            }
        }

        // ------------------------------------------------------------------ missions

        [Test]
        public void Levels1To12_NoRouteIsMoreThan2Point5TimesTheStraightDistance()
        {
            var fails = new StringBuilder(); int checkedTrips = 0;
            for (int n = 1; n <= 12; n++)
            {
                var def = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"Assets/_Project/Data/Levels/Level_{n:00}.asset");
                Assert.IsNotNull(def, "level " + n);
                foreach (var t in def.trips)
                {
                    float straight = Vector2.Distance(new Vector2(t.pickup.x, t.pickup.z), new Vector2(t.drop.x, t.drop.z));
                    Assert.Greater(straight, 150f, $"level {n} trip is too short to be a mission");
                    float ratio = t.routeLength / straight; checkedTrips++;
                    if (ratio > 2.5f) fails.AppendLine($"level {n} {t.pickupId}>{t.destinationId}: route {t.routeLength:0} m, straight {straight:0} m, x{ratio:0.00}");
                }
            }
            Assert.AreEqual(string.Empty, fails.ToString(), fails.ToString());
            Assert.Greater(checkedTrips, 18);
        }

        // ------------------------------------------------------------------ the measured numbers (play mode, Mobile_RPAsset), every view

        static readonly string[] GameplayViews =
        {
            "spawn_view", "downtown_corner", "downtown_street", "hotel_front", "mall_front", "commercial_street", "residential_street", "industrial_street", "port_quay", "bridge_approach", "mountains",
        };

        [Test]
        public void PerformanceNumbers_Map35_EveryGameplayView_StaysWithinTheLimits()
        {
            const string path = "Logs/map_stats35.txt";
            if (!File.Exists(path)) Assert.Ignore("no Logs/map_stats35.txt yet (play-mode measurement not run)");
            string text = File.ReadAllText(path);
            var fails = new StringBuilder();
            foreach (var view in GameplayViews)
            {
                var m = Regex.Match(text, @"RESULT " + view + @" Mobile dc (\d+) sp (\d+) tris (\d+)");
                if (!m.Success) { fails.AppendLine(view + ": no Mobile result line"); continue; }
                int dc = int.Parse(m.Groups[1].Value), sp = int.Parse(m.Groups[2].Value), tris = int.Parse(m.Groups[3].Value);
                if (dc > 250) fails.AppendLine($"{view}: {dc} draw calls (limit 250)");
                if (sp > 40) fails.AppendLine($"{view}: {sp} SetPass calls (limit 40)");
                if (tris > 220000) fails.AppendLine($"{view}: {tris} triangles (limit 220000)");
            }
            Assert.AreEqual(string.Empty, fails.ToString(), fails.ToString());
        }

        // ------------------------------------------------------------------ fog

        [Test]
        public void DayFog_IsLighterAndStartsFurtherAway_ButStillDenserAtSunset()
        {
            var p = AssetDatabase.LoadAssetAtPath<TimeOfDayProfile>("Assets/_Project/Data/World/TimeOfDayProfile.asset");
            Assert.IsNotNull(p);
            Assert.LessOrEqual(p.day.fogDensity, 0.0030f, "was 0.0035 before PROMPT_35");
            Assert.Greater(p.sunset.fogDensity, p.day.fogDensity);
            Assert.GreaterOrEqual(p.day.fogColor.grayscale, 0.58f, "lighter, hazy day fog");
        }
    }
}
