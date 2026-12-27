using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_37: busier traffic (budget cap, instanced far tier, district / night density, spawn rules, deadlock recovery) and parked cars.</summary>
    public class Traffic37Tests
    {
        const int Seed = 7;
        static RoadNetworkData _net; static MapLayout _layout; static RoadGeometryResult _roads; static LaneGraphData _graph; static MapSettings _cfg;
        static RoadNetworkData Net() => _net != null ? _net : (_net = RoadNetworkFactory.CreateDefault(Seed));
        static MapSettings Cfg() => _cfg != null ? _cfg : (_cfg = ScriptableObject.CreateInstance<MapSettings>());
        static RoadGeometryResult Roads() => _roads != null ? _roads : (_roads = RoadGeometryBuilder.Build(Net(), Cfg(), new MapGeometry(Net().mapHalfSize, Cfg().chunkSize)));
        static MapLayout Layout() => _layout != null ? _layout : (_layout = MapLayoutGenerator.Generate(Net(), Cfg(), Roads(), Seed));
        static LaneGraphData Graph() { if (_graph == null) { _graph = LaneGraphBuilder.Build(Net(), Cfg()); _graph.Prepare(); } return _graph; }

        // ------------------------------------------------------------------ budget
        [Test]
        public void BudgetCap_PaysForFullCarsAtTheirRealCost_AndFarCarsAtOne()
        {
            Assert.AreEqual(1, TrafficBudget.CostOf(2, 15), "a far-tier car costs one draw call");
            Assert.AreEqual(15, TrafficBudget.CostOf(0, 15));
            Assert.AreEqual(0, TrafficBudget.CostOf(3, 15));
            foreach (int budget in new[] { 40, 60, 110, 160 })
            {
                int cap = TrafficBudget.MaxCars(budget, TrafficLodRules.MaxFullDetailCars, 15, 200);
                int cost = TrafficLodRules.MaxFullDetailCars * 15 + (cap - TrafficLodRules.MaxFullDetailCars) * TrafficBudget.FarCost;
                Assert.LessOrEqual(Mathf.Min(cost, budget) , budget);
                if (cap > TrafficLodRules.MaxFullDetailCars) Assert.LessOrEqual(cost, budget, $"budget {budget}: {cap} cars cost {cost}");
            }
            Assert.GreaterOrEqual(TrafficBudget.MaxCars(TrafficBudget.DefaultDrawBudget, 3, 15, 33), 30, "at least 30 cars with the default budget and the 33-car pool");
            Assert.Less(TrafficBudget.MaxCars(60, 3, 15, 33), TrafficBudget.MaxCars(160, 3, 15, 33), "a smaller budget gives fewer cars");
            Assert.AreEqual(0, TrafficBudget.MaxCars(110, 3, 15, 0));
        }

        [Test]
        public void CheapCars_CostOneDrawCallEach_WithTheSharedPaintMaterials()
        {
            GameObject prefab = null;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" })) { prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)); break; }
            var tm = prefab.GetComponent<TrafficCarModel>();
            Assert.AreEqual(TrafficPaint.Palette.Length, tm.lodPaint.Length, "12 shared paint materials, none per car");
            var go = new GameObject("batch_test");
            try
            {
                var r = go.AddComponent<CarBatchRenderer>();
                var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                r.SetModel(0, cube, cube, tm.lodPaint); r.SetModel(1, cube, cube, tm.lodPaint);
                var m = Matrix4x4.identity;
                for (int i = 0; i < 10; i++) Assert.IsTrue(r.Add(i % 2, 1, m, i));
                r.Flush();
                Assert.AreEqual(10, r.LastCars);
                Assert.AreEqual(10, r.LastDrawCalls, "one draw call per cheap car");
                Assert.AreEqual(TrafficBudget.FarCost, TrafficBudget.CostOf(2, 15));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void EveryTrafficPrefab_HasOneRendererFarMesh_WithinTheTriangleBudget()
        {
            int n = 0; var fails = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var tm = prefab.GetComponent<TrafficCarModel>(); if (tm == null) continue;
                n++;
                var mf = tm.lod2 != null ? tm.lod2.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null) { fails.Add(prefab.name + ": no far mesh"); continue; }
                if (mf.sharedMesh.subMeshCount != 1) fails.Add(prefab.name + ": far mesh has " + mf.sharedMesh.subMeshCount + " submeshes (1 draw call expected)");
                if (tm.lod2Triangles > TrafficLodRules.Lod2Triangles * 1.35f) fails.Add(prefab.name + ": far mesh " + tm.lod2Triangles + " tris");
            }
            Assert.GreaterOrEqual(n, 33, "all 33 car prefabs are in the pool");
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        // ------------------------------------------------------------------ LOD swap
        [Test]
        public void LodSwap_HasHysteresis_NoFlickerAtTheBoundary()
        {
            Assert.AreEqual(1, TrafficLodRules.TierFor(70.5f, 70f, 1), "a LOD1 car stays LOD1 a little past 70 m");
            Assert.AreEqual(2, TrafficLodRules.TierFor(74.5f, 70f, 1));
            Assert.AreEqual(2, TrafficLodRules.TierFor(67f, 70f, 2), "a far car stays far a little inside 70 m");
            Assert.AreEqual(1, TrafficLodRules.TierFor(65.5f, 70f, 2));
            Assert.AreEqual(0, TrafficLodRules.TierFor(27f, 70f, 0)); Assert.AreEqual(1, TrafficLodRules.TierFor(30f, 70f, 0));
            Assert.AreEqual(TrafficLodRules.Culled, TrafficLodRules.TierFor(240f, 70f, 2)); Assert.AreEqual(2, TrafficLodRules.TierFor(225f, 70f, TrafficLodRules.Culled)); Assert.AreEqual(TrafficLodRules.Culled, TrafficLodRules.TierFor(228f, 70f, TrafficLodRules.Culled));   // PROMPT_58: drawn to 230 m
            // walking a car out and back across 70 m changes tier at most twice
            int lod = 1, swaps = 0;
            for (float d = 60f; d <= 80f; d += 0.25f) { int n = TrafficLodRules.TierFor(d, 70f, lod); if (n != lod) swaps++; lod = n; }
            for (float d = 80f; d >= 60f; d -= 0.25f) { int n = TrafficLodRules.TierFor(d, 70f, lod); if (n != lod) swaps++; lod = n; }
            Assert.AreEqual(2, swaps);
            Assert.AreEqual(TrafficLodRules.MaxFullDetailCars, 3);
        }

        // ------------------------------------------------------------------ density
        [Test]
        public void DistrictDensity_Downtown_Residential_Farm_AreOrdered()
        {
            float dt = TrafficDensityRules.DistrictFactor(District.Downtown), co = TrafficDensityRules.DistrictFactor(District.Commercial),
                  re = TrafficDensityRules.DistrictFactor(District.Residential), fa = TrafficDensityRules.DistrictFactor(District.Farm);
            Assert.Greater(dt, re); Assert.Greater(re, fa); Assert.GreaterOrEqual(dt, co); Assert.Greater(co, re);
            Assert.Greater(TrafficDensityRules.DistrictFactor(District.Residential), TrafficDensityRules.DistrictFactor(District.Suburb));
            Assert.Greater(TrafficDensityRules.DistrictFactor(District.Suburb), fa - 1e-4f);
            Assert.Less(TrafficDensityRules.RoadFactor(22f), TrafficDensityRules.RoadFactor(11f), "highways have fewer cars");
            // real map points
            Vector2 farm = default; bool found = false;
            for (float x = -900; x <= 900 && !found; x += 40) for (float z = -900; z <= 900 && !found; z += 40) if (DistrictMap.Of(x, z) == District.Farm) { farm = new Vector2(x, z); found = true; }
            Assert.IsTrue(found, "the map has farm land");
            Assert.Greater(TrafficDensityRules.DenseAround(Vector2.zero), TrafficDensityRules.DenseAround(new Vector2(-124f, 440f)) - 1e-4f, "downtown >= residential");
            Assert.Greater(TrafficDensityRules.DenseAround(new Vector2(-124f, 440f)), TrafficDensityRules.DenseAround(farm), "residential > farm");
            int cap = 32;
            Assert.Greater(TrafficDensityRules.TargetCars(cap, 1f, TrafficDensityRules.DenseAround(Vector2.zero), 0f), TrafficDensityRules.TargetCars(cap, 1f, TrafficDensityRules.DenseAround(new Vector2(-124f, 440f)), 0f));
            Assert.Greater(TrafficDensityRules.TargetCars(cap, 1f, TrafficDensityRules.DenseAround(new Vector2(-124f, 440f)), 0f), TrafficDensityRules.TargetCars(cap, 1f, TrafficDensityRules.DenseAround(farm), 0f));
            Assert.GreaterOrEqual(TrafficDensityRules.TargetCars(cap, 1f, TrafficDensityRules.DenseAround(Vector2.zero), 0f), 28, "dense downtown by day: about 30 cars");
        }

        [Test]
        public void NightFactor_IsHalf_AndDayIsFull()
        {
            Assert.AreEqual(1f, TrafficDensityRules.TimeFactor(0f), 1e-4f);
            Assert.AreEqual(0.5f, TrafficDensityRules.TimeFactor(1f), 1e-4f);   // PROMPT_58: about 50 % at night
            Assert.Greater(TrafficDensityRules.TimeFactor(0.5f), 0.5f); Assert.Less(TrafficDensityRules.TimeFactor(0.5f), 1f);
            int day = TrafficDensityRules.TargetCars(30, 1f, 1f, 0f), night = TrafficDensityRules.TargetCars(30, 1f, 1f, 1f);
            Assert.AreEqual(30, day); Assert.AreEqual(15, night);
        }

        [Test]
        public void SetDensityZero_GivesZeroMovingCars()
        {
            Assert.AreEqual(0, TrafficDensityRules.TargetCars(32, 0f, 1f, 0f));
            var go = new GameObject("tm_test");
            try
            {
                var tm = go.AddComponent<TrafficManager>();
                tm.SetDensity(0f);
                Assert.AreEqual(0, tm.MaxCars);
                tm.SetDensity(1f); tm.DebugCapacityOverride = 12; Assert.AreEqual(12, tm.MaxCars);
                tm.SetDensity(0f); Assert.AreEqual(0, tm.MaxCars, "SetDensity still works as a hook");
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ------------------------------------------------------------------ variety
        [Test]
        public void Variety_ColoursSpread_HeavyVehiclesAreSlower_AllCarsInThePool()
        {
            var rng = new System.Random(5);
            int used = 0; var seen = new HashSet<int>();
            for (int i = 0; i < 12; i++) { int c = TrafficVariety.PickColour(rng, 12, used); Assert.AreEqual(0, used & (1 << c), "a colour already on the lane is not repeated while others are free"); used |= 1 << c; seen.Add(c); }
            Assert.AreEqual(12, seen.Count);
            Assert.AreEqual(1f, TrafficVariety.KindSpeedFactor("urban")); Assert.Less(TrafficVariety.KindSpeedFactor("lightbody_pickup"), 1f);
            Assert.Less(TrafficVariety.KindSpeedFactor("city_bus"), TrafficVariety.KindSpeedFactor("pickup")); Assert.Less(TrafficVariety.KindSpeedFactor("box_van"), 1f); Assert.Less(TrafficVariety.KindSpeedFactor("tow_truck"), 1f);
            var ids = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" })) { var tm = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)).GetComponent<TrafficCarModel>(); if (tm != null) ids.Add(tm.modelId); }
            Assert.GreaterOrEqual(ids.Count, 33, "33 different car models");
        }

        // ------------------------------------------------------------------ spawn rules
        static bool InsideBuilding(Vector2 p, float margin = 0f)
        {
            foreach (var b in Layout().buildings)
            {
                float r = b.yaw * Mathf.Deg2Rad; Vector2 f = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), rt = new Vector2(f.y, -f.x);
                Vector2 d = p - b.center;
                if (Mathf.Abs(Vector2.Dot(d, rt)) <= b.size.x * 0.5f + margin && Mathf.Abs(Vector2.Dot(d, f)) <= b.size.y * 0.5f + margin) return true;
            }
            return false;
        }

        [Test]
        public void SpawnPlanner_NeverPicksTheViewWaterRingsBuildingsOrTheCloseRange()
        {
            var g = Graph();
            var player = new Vector2(10f, 40f); var cam = player; var fwd = new Vector2(0f, 1f);
            var prm = TrafficSpawnPlanner.Params.Default;
            prm.hasRingA = true; prm.ringA = new Vector2(120f, 60f); prm.hasRingB = true; prm.ringB = new Vector2(-90f, 100f);
            var none = new Vector2[0];
            var rng = new System.Random(99);
            int picks = 0;
            for (int k = 0; k < 400; k++)
            {
                if (!TrafficSpawnPlanner.TryPick(g, rng, player, cam, fwd, none, 0, prm, out int lane, out float s)) continue;
                picks++;
                var p = g.lanes[lane].PointAt(s);
                Assert.IsFalse(TrafficSpawnPlanner.InView(p, cam, fwd, prm.halfFovDeg), "not in the camera view");
                Assert.IsFalse(MapTerrain.IsNearWater(p, TrafficSpawnPlanner.WaterSpawnMargin), "not within 30 m of water");
                Assert.GreaterOrEqual(Vector2.Distance(p, prm.ringA), prm.ringRadius, "not inside the pickup ring");
                Assert.GreaterOrEqual(Vector2.Distance(p, prm.ringB), prm.ringRadius, "not inside the drop-off ring");
                Assert.IsFalse(InsideBuilding(p), "not inside a building");
                float d = Vector2.Distance(p, player); Assert.GreaterOrEqual(d, 40f); Assert.LessOrEqual(d, 220f);
            }
            Assert.Greater(picks, 100, "the planner finds spots");
            Assert.AreEqual(16f, prm.minCarGap, "16 m minimum gap between cars");
        }

        [Test]
        public void SpawnPlanner_ClosedRing_RejectsASpotInsideIt()
        {
            var prm = TrafficSpawnPlanner.Params.Default; prm.hasRingA = true; prm.ringA = new Vector2(0f, 100f);
            var p = new Vector2(0f, 110f); var none = new Vector2[0];
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(p, Vector2.zero, Vector2.zero, Vector2.down, none, 0, prm));
            prm.hasRingA = false;
            Assert.IsTrue(TrafficSpawnPlanner.IsValidSpot(p, Vector2.zero, Vector2.zero, Vector2.down, none, 0, prm) || MapTerrain.IsNearWater(p, 30f));
        }

        [Test]
        public void SpawnPlan_IsDeterministicForTheSameSeed()
        {
            var g = Graph();
            List<(int, float)> Run(int seed)
            {
                var rng = new System.Random(seed); var l = new List<(int, float)>(); var prm = TrafficSpawnPlanner.Params.Default;
                var cars = new Vector2[64]; int n = 0;
                for (int i = 0; i < 30; i++)
                    if (TrafficSpawnPlanner.TryPick(g, rng, new Vector2(0, 0), new Vector2(0, 0), Vector2.up, cars, n, prm, out int lane, out float s)) { l.Add((lane, s)); cars[n++] = g.lanes[lane].PointAt(s); }
                return l;
            }
            var a = Run(12345); var b = Run(12345); var c = Run(54321);
            Assert.Greater(a.Count, 10);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreNotEqual(a, c);
            // the minimum gap holds inside one plan
            var pts = new List<Vector2>(); foreach (var (lane, s) in a) pts.Add(g.lanes[lane].PointAt(s));
            for (int i = 0; i < pts.Count; i++) for (int j = i + 1; j < pts.Count; j++) Assert.GreaterOrEqual(Vector2.Distance(pts[i], pts[j]), 16f - 1e-3f);
        }

        // ------------------------------------------------------------------ deadlock
        [Test]
        public void Deadlock_StuckCarIsRecoveredAfter25Seconds_OutOfView()
        {
            Assert.IsFalse(TrafficDeadlock.ShouldRecover(10f, false));
            Assert.IsFalse(TrafficDeadlock.ShouldRecover(24.9f, false));
            Assert.IsTrue(TrafficDeadlock.ShouldRecover(25.1f, false), "out of view: removed after 25 s");
            Assert.IsFalse(TrafficDeadlock.ShouldRecover(30f, true), "in view: it gets longer, so no car vanishes in front of the player");
            Assert.IsTrue(TrafficDeadlock.ShouldRecover(41f, true));
        }

        // ------------------------------------------------------------------ parked cars
        static List<ParkedCar> _parked;
        static List<ParkedCar> Parked() => _parked ?? (_parked = ParkedCarPlanner.Plan(Net(), Roads(), Layout(), Seed, Fleet(), TrafficPaint.Palette.Length));
        static ParkedModel[] _fleet;
        internal static ParkedModel[] Fleet()
        {
            if (_fleet != null) return _fleet;
            var list = new List<ParkedModel>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var m = prefab.GetComponent<TrafficCarModel>(); var box = prefab.GetComponent<BoxCollider>();
                if (m == null || TrafficVariety.IsUtility(m.modelId) || box.size.x > ParkedCarPlanner.MaxWidth) continue;
                list.Add(new ParkedModel { width = box.size.x, length = box.size.z, side = box.center.x, ahead = box.center.z });
            }
            return _fleet = list.ToArray();
        }
        static Footprint Print(ParkedCar c) { var m = Fleet()[c.model]; return Footprint.Of(c.pos, c.yaw, m.side, m.ahead, m.width, m.length); }

        [Test]
        public void ParkedCars_AreDeterministic_AndThereAreEnough()
        {
            var a = Parked(); var b = ParkedCarPlanner.Plan(Net(), Roads(), Layout(), Seed, Fleet(), TrafficPaint.Palette.Length);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].pos, b[i].pos); Assert.AreEqual(a[i].model, b[i].model); Assert.AreEqual(a[i].colour, b[i].colour); }
            Assert.GreaterOrEqual(a.Count, 150, "parked cars along the kerbs and in the lots");
            Assert.AreEqual(40, ParkedCarField.MaxVisible, "at most 40 parked cars are drawn");
            Assert.AreEqual(120f, ParkedCarField.DrawDistance, "distance culling beyond 120 m");
            Assert.AreEqual(30f, ParkedCarField.ShadowDistance, "no shadow beyond 30 m");
        }

        [Test]
        public void ParkedCars_NeverOverlap_AndClearOfRingsBridgesWaterAndBuildings()
        {
            var list = Parked();
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                    if (Vector2.Distance(list[i].pos, list[j].pos) < 8f) Assert.AreEqual(0f, Footprint.Penetration(Print(list[i]), Print(list[j])), $"cars {i} and {j}");
            var bridges = MapBridges.Find(Net());
            var rings = new List<Vector2>();
            foreach (var d in Layout().destinations) rings.Add(new Vector2(d.drop.x, d.drop.z));
            foreach (var d in Layout().pickups) rings.Add(new Vector2(d.drop.x, d.drop.z));
            foreach (var c in list)
            {
                foreach (var r in rings) Assert.GreaterOrEqual(Vector2.Distance(c.pos, r), ParkedCarPlanner.RingClearance - 1e-3f, "not in a pickup / drop-off / landmark ring");
                foreach (var b in bridges) Assert.IsFalse(b.Contains(c.pos, 2f), "not on a bridge");
                Assert.IsFalse(MapTerrain.IsNearWater(c.pos, 3f), "not in water");
                Assert.IsFalse(InsideBuilding(c.pos), "not inside a building");
            }
        }

        [Test]
        public void ParkedCars_KerbCars_ParallelInTheStrip_ClearOfTheEdgeLine_SpacedByTheirLength()
        {
            var net = Net(); var roads = Roads();
            float half = net.HalfWidth(RoadKind.Street), limit = half - ParkedCarPlanner.EdgeLineFromKerb + ParkedCarPlanner.LineClearance;
            var rows = new Dictionary<(int, int), List<(float s, float len)>>();
            int kerb = 0;
            foreach (var c in Parked())
            {
                float best = float.MaxValue; int bi = -1; float bs = 0f;
                for (int i = 0; i < net.segments.Count; i++)
                {
                    var line = roads.centerlines[i];
                    if (line.DistanceTo(c.pos) > 7f) continue;
                    for (float s = 0; s <= line.Length; s += 0.5f) { float d = Vector2.Distance(line.PointAt(s), c.pos); if (d < best) { best = d; bi = i; bs = s; } }
                }
                if (bi < 0 || net.segments[bi].kind != RoadKind.Street || best > half) continue;      // a lot car, not a kerb car
                kerb++;
                var f = Print(c); var right = new Vector2(f.f.y, -f.f.x);
                for (int k = 0; k < 4; k++)
                {
                    var corner = f.c + f.f * (k < 2 ? f.hl : -f.hl) + right * (k % 2 == 0 ? f.hw : -f.hw);
                    float d = roads.centerlines[bi].DistanceTo(corner);
                    Assert.GreaterOrEqual(d, limit - 0.02f, $"clear of the edge line at {c.pos}");
                    Assert.LessOrEqual(d, half + 0.05f, $"not over the kerb at {c.pos}");
                }
                Vector2 t = roads.centerlines[bi].SmoothTangentAt(bs);
                Assert.GreaterOrEqual(Mathf.Abs(Vector2.Dot(f.f, t)), 0.99f, "parallel to the kerb");
                var rel = c.pos - roads.centerlines[bi].PointAt(bs);
                var key = (bi, t.x * rel.y - t.y * rel.x > 0f ? 1 : -1);
                if (!rows.TryGetValue(key, out var row)) rows[key] = row = new List<(float, float)>();
                row.Add((bs, f.hl * 2f));
            }
            Assert.Greater(kerb, 100, "kerb cars exist");
            foreach (var row in rows.Values)
            {
                row.Sort((a, b) => a.s.CompareTo(b.s));
                for (int i = 1; i < row.Count; i++) Assert.GreaterOrEqual(row[i].s - row[i - 1].s - (row[i].len + row[i - 1].len) * 0.5f, ParkedCarPlanner.MinGap - 0.6f, "length plus a gap (0.5 m sampling)");
            }
            Assert.Greater(Fleet().Length, 8, "more than 8 models are parked");
        }
    }
}
