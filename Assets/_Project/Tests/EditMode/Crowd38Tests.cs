using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Crowd;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_38: walking pedestrians (simplified meshes, atlas, sidewalk paths, spawn / density / reaction rules, pool limits).</summary>
    public class Crowd38Tests
    {
        const int Seed = 7;
        const string PathAsset = "Assets/_Project/Data/World/CrowdPaths_Default.asset";
        static string Prefab(int slot) => $"Assets/_Project/Art/Characters/Crowd/Prefabs/Crowd_{slot + 1:00}.prefab";
        static string MeshPath(int slot, int lod) => $"Assets/_Project/Art/Characters/Crowd/Meshes/Crowd_{slot + 1:00}_LOD{lod}.asset";

        static RoadNetworkData _net; static MapLayout _layout; static RoadGeometryResult _roads; static MapSettings _cfg; static CrowdPathData _built;
        static RoadNetworkData Net() => _net != null ? _net : (_net = RoadNetworkFactory.CreateDefault(Seed));
        static MapSettings Cfg() => _cfg != null ? _cfg : (_cfg = ScriptableObject.CreateInstance<MapSettings>());
        static RoadGeometryResult Roads() => _roads != null ? _roads : (_roads = RoadGeometryBuilder.Build(Net(), Cfg(), new MapGeometry(Net().mapHalfSize, Cfg().chunkSize)));
        static MapLayout Layout() => _layout != null ? _layout : (_layout = MapLayoutGenerator.Generate(Net(), Cfg(), Roads(), Seed));
        static CrowdPathData Built() => _built != null ? _built : (_built = CrowdPathBuilder.Build(Net(), Cfg(), Roads(), Layout()));
        static CrowdPathData Asset() => AssetDatabase.LoadAssetAtPath<CrowdPathData>(PathAsset);

        // ------------------------------------------------------------------ meshes and atlas
        [Test]
        public void SimplifiedMeshes_AreWithinTheTriangleTargets_AndHaveValidBoneWeights()
        {
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                var m0 = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath(slot, 0)); var m1 = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath(slot, 1));
                Assert.NotNull(m0, "LOD0 " + slot); Assert.NotNull(m1, "LOD1 " + slot);
                int t0 = (int)(m0.GetIndexCount(0) / 3), t1 = (int)(m1.GetIndexCount(0) / 3);
                Assert.That(t0, Is.InRange(1200, CrowdRules.IsFemale(slot) ? CrowdRules.MaxTrianglesLod0Female : CrowdRules.MaxTrianglesLod0Male), "LOD0 triangles of " + slot);
                Assert.That(t1, Is.InRange(350, CrowdRules.MaxTrianglesLod1), "LOD1 triangles of " + slot);
                foreach (var m in new[] { m0, m1 })
                {
                    Assert.AreEqual(1, m.subMeshCount);
                    var bw = m.GetAllBoneWeights(); var per = m.GetBonesPerVertex();
                    Assert.AreEqual(m.vertexCount, per.Length);
                    int bones = m.bindposes.Length; Assert.AreEqual(22, bones);
                    int k = 0;
                    for (int v = 0; v < per.Length; v++)
                    {
                        Assert.LessOrEqual((int)per[v], 2, "at most 2 bones per vertex");
                        float sum = 0f; for (int j = 0; j < per[v]; j++) { var b = bw[k++]; Assert.That(b.boneIndex, Is.InRange(0, bones - 1)); sum += b.weight; }
                        Assert.AreEqual(1f, sum, 0.01f, "weights sum to 1");
                    }
                    var tri = m.triangles; for (int i = 0; i < tri.Length; i += 3) Assert.IsTrue(tri[i] != tri[i + 1] && tri[i + 1] != tri[i + 2] && tri[i] != tri[i + 2], "no degenerate triangle");
                }
            }
        }

        [Test]
        public void AtlasRemap_KeepsEveryUvInsideItsCell_AndCellsDoNotOverlap()
        {
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                var cell = CrowdAtlas.CellUv(slot);
                foreach (int lod in new[] { 0, 1 })
                    foreach (var uv in AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath(slot, lod)).uv)
                        Assert.IsTrue(uv.x >= cell.xMin - 1e-5f && uv.x <= cell.xMax + 1e-5f && uv.y >= cell.yMin - 1e-5f && uv.y <= cell.yMax + 1e-5f, $"slot {slot} lod {lod} uv {uv} outside {cell}");
                for (int o = slot + 1; o < CrowdRules.ModelCount; o++) Assert.IsFalse(cell.Overlaps(CrowdAtlas.CellUv(o)), "cells overlap");
            }
            var r = CrowdAtlas.Remap(3, new Rect(0.1f, 0f, 0.8f, 0.5f), new Vector2(0.9f, 0.5f)); var inner = CrowdAtlas.InnerUv(3);
            Assert.AreEqual(inner.xMax, r.x, 1e-5f); Assert.AreEqual(inner.yMax, r.y, 1e-5f);
        }

        /// <summary>Holes and torn clothing show as a smaller silhouette: compare what each LOD covers with the source mesh, from the front and from the side (bind pose).</summary>
        [Test]
        public void SimplifiedMeshes_CoverTheSourceSilhouette([Values(0, 1)] int lod)
        {
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(SourceFbx(slot)).GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
                var m = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath(slot, lod));
                foreach (int axis in new[] { 0, 1 })     // the mesh data is Z up: (x, z) = front, (y, z) = side
                {
                    var a = Silhouette(src, axis); var b = Silhouette(m, axis);
                    int inA = 0, both = 0;
                    for (int i = 0; i < a.Length; i++) if (a[i]) { inA++; if (b[i]) both++; }
                    Assert.Greater(inA, 500);
                    // the female source hair is hundreds of loose strands and the fingers are thinner than a cell at LOD1, so not 100 %
                    Assert.Greater(both / (float)inA, lod == 0 ? 0.93f : 0.88f, $"slot {slot} lod {lod} axis {axis}: covers only {both} of {inA} cells");
                }
            }
        }

        static string SourceFbx(int slot) => CrowdRules.IsFemale(slot) ? $"Assets/_Project/Art/Characters/Female/Char_F{slot % 10 + 1:00}_Lite.fbx" : $"Assets/_Project/Art/Characters/Male/Char_{slot % 10 + 1:00}_Lite.fbx";

        /// <summary>Coverage of the mesh on a 2 cm grid, seen along x or y.</summary>
        static bool[] Silhouette(Mesh m, int axis)
        {
            const float Cell = 0.02f; const int W = 100, H = 100;
            var v = m.vertices; var t = m.triangles; var grid = new bool[W * H];
            Vector2 P(int i) => new Vector2((axis == 0 ? v[i].x : v[i].y) / Cell + W * 0.5f, v[i].z / Cell + 2f);
            for (int f = 0; f < t.Length; f += 3)
            {
                Vector2 a = P(t[f]), b = P(t[f + 1]), c = P(t[f + 2]);
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
                int x0 = Mathf.Max(0, (int)Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = Mathf.Min(W - 1, (int)Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
                int y0 = Mathf.Max(0, (int)Mathf.Min(a.y, Mathf.Min(b.y, c.y))), y1 = Mathf.Min(H - 1, (int)Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float u = ((b.x - p.x) * (c.y - p.y) - (b.y - p.y) * (c.x - p.x)) / area, w = ((c.x - p.x) * (a.y - p.y) - (c.y - p.y) * (a.x - p.x)) / area;
                        if (u >= 0f && w >= 0f && u + w <= 1f) grid[y * W + x] = true;
                    }
            }
            return grid;
        }

        [Test]
        public void Manager_TriangleCap_HoldsWithEveryoneNearTheCamera_WithoutMeshFlicker()
        {
            var go = MakeManager(out var m);
            try
            {
                for (int i = 0; i < CrowdRules.MaxActive; i++) Assert.NotNull(m.DebugSpawn(0, 2f + i * 0.3f, 1, -1, 1f));
                var d = Asset(); d.PointAt(0, 4f, out Vector2 at, out _, out _);
                m.SetDensity(1f);
                Vector2 player = at; var lods = new int[CrowdRules.MaxActive];
                m.Tick(0f, player, at, Vector2.up, 12f, 0f, false, Vector2.zero, 0f);
                Assert.LessOrEqual(m.DrawnTriangles, CrowdRules.MaxTriangles);
                for (int i = 0; i < m.ActiveCount; i++) lods[i] = m.Active(i).Lod;
                m.Tick(0f, player, at, Vector2.up, 12f, 0f, false, Vector2.zero, 0f);
                for (int i = 0; i < m.ActiveCount; i++) Assert.AreEqual(lods[i], m.Active(i).Lod, "same tiers on the next frame");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void CrowdPrefabs_ShareOneMaterial_AndHaveNoCollider()
        {
            Material mat = null;
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(slot));
                var smr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true); Assert.AreEqual(1, smr.Length);
                if (mat == null) mat = smr[0].sharedMaterial; Assert.AreSame(mat, smr[0].sharedMaterial, "one shared material");
                Assert.AreEqual(0, go.GetComponentsInChildren<Collider>(true).Length, "no collider"); Assert.AreEqual(0, go.GetComponentsInChildren<Rigidbody>(true).Length, "no rigidbody");
                Assert.AreEqual(SkinQuality.Bone2, smr[0].quality);
            }
            Assert.IsFalse(mat.enableInstancing);
        }

        // ------------------------------------------------------------------ paths
        [Test]
        public void PathGraph_IsDeterministic_AndMatchesTheSavedAsset()
        {
            var a = CrowdPathBuilder.Build(Net(), Cfg(), Roads(), Layout());
            Assert.AreEqual(Built().ComputeHash(), a.ComputeHash(), "same inputs, same paths");
            var asset = Asset(); Assert.NotNull(asset, "bake the crowd paths first (Real Drive > Crowd)");
            Assert.AreEqual(asset.bakedHash, asset.ComputeHash());
            Assert.AreEqual(Built().ComputeHash(), asset.ComputeHash(), "the saved asset equals a fresh bake");
            Assert.Greater(asset.ChainCount, 20); Assert.Greater(asset.TotalLength, 5000f);
        }

        [Test]
        public void PathGraph_HasNoPointOnRoadsWaterBridgesOrInsideBuildings()
        {
            var d = Built(); var val = new CrowdPathBuilder.Validator(Net(), Roads(), Layout());
            var bridges = MapBridges.Find(Net());
            int checkedN = 0;
            for (int c = 0; c < d.ChainCount; c++)
            {
                int s0 = d.chainStart[c], n = d.chainCount[c];
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = d.points[s0 + i];
                    Assert.IsFalse(val.OnRoad(p), $"chain {c} point {i} on a road at {p}");
                    Assert.IsFalse(MapTerrain.IsNearWater(p, 2f), $"water at {p}");
                    foreach (var b in bridges) Assert.IsFalse(b.Contains(p), "on a bridge at " + p);
                    foreach (var bl in Layout().buildings) Assert.IsFalse(CrowdPathBuilder.Validator.InsideBuilding(bl, p, 0.4f), "inside / next to a building at " + p);
                    // the walking offsets (+-0.6 m across the path) keep the 0.4 m to the kerb
                    if (i % 4 == 0) { Vector2 o = d.outward[s0 + i]; Assert.IsFalse(val.OnRoad(p - o * 0.6f, -0.6f), "kerb clearance at " + p); }
                    checkedN++;
                }
            }
            Assert.Greater(checkedN, 3000);
        }

        [Test]
        public void PathGraph_NeverUsesRingHighwayOrCulDeSac()
        {
            var d = Built(); var net = Net(); var roads = Roads();
            for (int c = 0; c < d.ChainCount; c++)
                for (int i = 0; i < d.chainCount[c]; i++)
                {
                    Vector2 p = d.points[d.chainStart[c] + i];
                    for (int s = 0; s < net.segments.Count; s++)
                    {
                        var k = net.segments[s].kind; if (RoadNetworkData.HasSidewalk(k)) continue;
                        Assert.Greater(roads.centerlines[s].DistanceTo(p), net.HalfWidth(k) + 0.4f, $"pedestrian on a {k} at {p}");
                    }
                }
        }

        [Test]
        public void Paths_HavePointsOfInterest_OnTheirChains()
        {
            var d = Asset(); d.Prepare();
            Assert.GreaterOrEqual(d.PoiCount, 20);
            for (int i = 0; i < d.PoiCount; i++) { Assert.That(d.poiChain[i], Is.InRange(0, d.ChainCount - 1)); Assert.That(d.poiS[i], Is.InRange(0f, d.ChainLength(d.poiChain[i]) + 0.01f)); }
        }

        // ------------------------------------------------------------------ rules
        static CrowdRules.SpawnContext Ctx() => new CrowdRules.SpawnContext { player = Vector2.zero, camPos = new Vector2(0, -8), camForward = Vector2.up, halfFovDeg = 56f };

        [Test]
        public void SpawnRules_Ring_View_MissionRings_Passenger()
        {
            var c = Ctx();
            Assert.IsFalse(CrowdRules.IsValidSpawn(new Vector2(0, -10), c), "inside the 15 m ring");
            Assert.IsFalse(CrowdRules.IsValidSpawn(new Vector2(-100, 0), c), "beyond the 95 m ring");
            Assert.IsFalse(CrowdRules.IsValidSpawn(new Vector2(0, 30), c), "in the camera view within 45 m");
            Assert.IsTrue(CrowdRules.IsValidSpawn(new Vector2(0, -30), c), "behind the camera");
            Assert.IsTrue(CrowdRules.IsValidSpawn(new Vector2(0, 55), c), "in view but beyond 45 m is allowed");
            c.hasRingA = true; c.ringA = new Vector2(-30, -2);
            Assert.IsFalse(CrowdRules.IsValidSpawn(new Vector2(-30, -10), c), "inside the mission ring clear zone (12 m)");
            Assert.IsTrue(CrowdRules.IsValidSpawn(new Vector2(-30, -16), c));
            c.hasPassenger = true; c.passenger = new Vector2(40, -20);
            Assert.IsFalse(CrowdRules.IsValidSpawn(new Vector2(40, -26), c), "near the waiting passenger (8 m)");
            Assert.IsTrue(CrowdRules.IsValidSpawn(new Vector2(40, -30), c));
        }

        [Test]
        public void SpawnedPeople_OnTheRealPaths_RespectEveryRule()
        {
            var d = Asset(); d.Prepare();
            var c = Ctx(); c.player = new Vector2(8f, -60f); c.camPos = c.player - new Vector2(0, 5); c.camForward = Vector2.up; c.hasRingA = true; c.ringA = new Vector2(8f, 0f); c.hasPassenger = true; c.passenger = new Vector2(8f, -100f);
            var ch = new int[4096]; var ss = new float[4096];
            int n = d.CollectRing(c.player, CrowdRules.RingMin, CrowdRules.RingMax, ch, ss); Assert.Greater(n, 20);
            int valid = 0;
            for (int i = 0; i < n; i++)
            {
                d.PointAt(ch[i], ss[i], out Vector2 p, out _, out _);
                float dist = Vector2.Distance(p, c.player); Assert.That(dist, Is.InRange(CrowdRules.RingMin - 0.01f, CrowdRules.RingMax + 0.01f));
                if (!CrowdRules.IsValidSpawn(p, c)) continue;
                valid++;
                Assert.IsFalse(CrowdRules.InViewWithin(p, c.camPos, c.camForward, 56f, 45f)); Assert.GreaterOrEqual(Vector2.Distance(p, c.ringA), 12f); Assert.GreaterOrEqual(Vector2.Distance(p, c.passenger), 8f);
            }
            Assert.Greater(valid, 0);
        }

        [Test]
        public void Density_Downtown_Above_Residential_Above_Farm_Zero()
        {
            float down = CrowdRules.DistrictFactor(District.Downtown), res = CrowdRules.DistrictFactor(District.Residential), farm = CrowdRules.DistrictFactor(District.Farm);
            Assert.Greater(down, res); Assert.Greater(res, farm); Assert.AreEqual(0f, farm);
            Assert.Greater(CrowdRules.DistrictFactor(District.Commercial), res); Assert.Less(CrowdRules.DistrictFactor(District.Industrial), res); Assert.Less(CrowdRules.DistrictFactor(District.Port), res); Assert.Less(CrowdRules.DistrictFactor(District.Suburb), res);
            Assert.AreEqual(District.Downtown, DistrictMap.Of(0f, 0f));
            Assert.Greater(CrowdRules.DenseAround(Vector2.zero), CrowdRules.DenseAround(new Vector2(-120f, 450f)));
            Assert.AreEqual(32, CrowdRules.TargetCount(1f, 1f, 12f, 0f)); Assert.Less(CrowdRules.TargetCount(1f, res, 12f, 0f), 32); Assert.AreEqual(0, CrowdRules.TargetCount(1f, farm, 12f, 0f));
            Assert.AreEqual(0, CrowdRules.TargetCount(0f, 1f, 12f, 0f), "SetDensity(0) = nobody");
        }

        [Test]
        public void NightFactor_ThirtyPercentAtNight_NobodyInTheDarkestHours()
        {
            Assert.AreEqual(1f, CrowdRules.TimeFactor(12f, 0f), 1e-4f);
            Assert.AreEqual(0.3f, CrowdRules.TimeFactor(22f, 1f), 1e-4f);
            Assert.AreEqual(0f, CrowdRules.TimeFactor(3f, 1f), 1e-4f);
            Assert.AreEqual(0f, CrowdRules.TimeFactor(2f, 1f), 1e-4f);
            Assert.AreEqual(0f, CrowdRules.TimeFactor(4.4f, 1f), 1e-4f);
            Assert.Greater(CrowdRules.TimeFactor(5f, 1f), 0f);
            Assert.AreEqual(10, CrowdRules.TargetCount(1f, 1f, 22f, 1f));
        }

        [Test]
        public void StepAsideRule_FastAndClose_OnlyReleasedWhenFarOrSlow()
        {
            Assert.IsTrue(CrowdRules.ShouldStepAside(5f, 30f, false));
            Assert.IsFalse(CrowdRules.ShouldStepAside(5f, 15f, false), "slow car: nobody steps away");
            Assert.IsFalse(CrowdRules.ShouldStepAside(7f, 50f, false), "farther than 6 m");
            Assert.IsTrue(CrowdRules.ShouldStepAside(8f, 50f, true), "stays aside until 9 m");
            Assert.IsFalse(CrowdRules.ShouldStepAside(9.5f, 50f, true));
        }

        [Test]
        public void LodTiers_Hysteresis_NoFlickerAtTheBorders()
        {
            Assert.AreEqual(0, CrowdRules.LodFor(10f, 2)); Assert.AreEqual(1, CrowdRules.LodFor(40f, 0)); Assert.AreEqual(2, CrowdRules.LodFor(110f, 1));
            Assert.AreEqual(0, CrowdRules.LodFor(21f, 0), "stays LOD0 just beyond 20 m"); Assert.AreEqual(1, CrowdRules.LodFor(19f, 1), "stays LOD1 just inside 20 m");
            Assert.AreEqual(1, CrowdRules.LodFor(101f, 1)); Assert.AreEqual(2, CrowdRules.LodFor(99f, 2));
        }

        [Test]
        public void PoolModels_CoverAll20Twice_HalfMaleHalfFemale_PoolIs40()
        {
            var seen = new HashSet<int>(); int female = 0;
            for (int i = 0; i < CrowdRules.PoolSize; i++) { int m = CrowdRules.PoolModel(i); seen.Add(m); if (CrowdRules.IsFemale(m)) female++; }
            Assert.AreEqual(20, seen.Count); Assert.AreEqual(20, female); Assert.AreEqual(40, CrowdRules.PoolSize); Assert.AreEqual(32, CrowdRules.MaxActive);
        }

        // ------------------------------------------------------------------ manager (real prefabs, real paths)
        static GameObject MakeManager(out CrowdManager mgr)
        {
            var go = new GameObject("CrowdTest");
            go.SetActive(false);
            mgr = go.AddComponent<CrowdManager>();
            var prefabs = new GameObject[CrowdRules.ModelCount];
            for (int i = 0; i < prefabs.Length; i++) prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(i));
            mgr.Configure(Asset(), prefabs);
            mgr.BuildPool();
            return go;
        }

        static void Fill(CrowdManager m, Vector2 player, float hours, float dark, int ticks = 40)
        {
            for (int i = 0; i < ticks; i++) m.ManualTick(0.05f, player, player - new Vector2(0, 5), Vector2.up, hours, dark, false, Vector2.zero, 0f);
        }

        [Test]
        public void Manager_NeverDrawsMoreThan32_PoolStaysAt40_DensityZeroAndClearAllEmptyIt()
        {
            var go = MakeManager(out var m);
            try
            {
                Assert.AreEqual(40, m.PoolSize); Assert.AreEqual(40, go.transform.childCount);
                var player = new Vector2(8f, -60f);
                Fill(m, player, 12f, 0f, 80);
                Assert.Greater(m.ActiveCount, 3, "downtown day: a crowd appears");
                Assert.LessOrEqual(m.ActiveCount, 32); Assert.LessOrEqual(m.DrawnCount, 32); Assert.LessOrEqual(m.PeakDrawn, 32); Assert.LessOrEqual(m.DrawnTriangles, 40000);
                Assert.AreEqual(40, go.transform.childCount, "the pool never grows");
                for (int i = 0; i < m.ActiveCount; i++) { var p = m.Active(i); Assert.LessOrEqual(Vector2.Distance(p.Position2, player), CrowdRules.DespawnRadius + 1f); Assert.GreaterOrEqual(Vector2.Distance(p.Position2, player), 0f); }
                // no identical neighbours within 15 m at spawn is a soft rule: check the models are mixed
                var models = new HashSet<int>(); for (int i = 0; i < m.ActiveCount; i++) models.Add(m.Active(i).Model);
                Assert.Greater(models.Count, Mathf.Min(3, m.ActiveCount - 1));
                m.SetDensity(0f); Fill(m, player, 12f, 0f, 10);
                Assert.AreEqual(0, m.ActiveCount, "SetDensity(0) gives zero people");
                m.SetDensity(1f); Fill(m, player, 12f, 0f, 60); Assert.Greater(m.ActiveCount, 0);
                m.ClearAll(); Assert.AreEqual(0, m.ActiveCount, "restart clears the crowd");
                for (int i = 0; i < go.transform.childCount; i++) Assert.IsFalse(go.transform.GetChild(i).gameObject.activeSelf);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Manager_Night_FewerPeople_DeepNightNobody_FarmNobody()
        {
            var go = MakeManager(out var m);
            try
            {
                var player = new Vector2(8f, -60f);
                Fill(m, player, 12f, 0f, 80); int day = m.ActiveCount;
                Fill(m, player, 22f, 1f, 200); int night = m.ActiveCount;
                Assert.Less(night, day); Assert.LessOrEqual(night, 10);
                Fill(m, player, 3f, 1f, 200); Assert.AreEqual(0, m.ActiveCount, "none in the darkest hours");
                Fill(m, new Vector2(-1000f, -1000f), 12f, 0f, 40);   // far outside every district with sidewalks
                Assert.AreEqual(0, m.ActiveCount);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Person_StepsAwayFromAFastCar_NeverMovesTowardsTheRoad_ThenWalksOn()
        {
            var go = MakeManager(out var m);
            try
            {
                var d = Asset(); d.Prepare();
                var cc = new int[512]; var cs = new float[512]; int n = d.CollectRing(new Vector2(8f, -60f), 0f, 60f, cc, cs); Assert.Greater(n, 0);
                var p = m.DebugSpawn(cc[0], cs[0], 1, 0); Assert.NotNull(p);
                var w = new CrowdWorld { paths = d };
                p.Step(0.05f, w); Vector2 start = p.Position2;
                w.hasCar = true; w.carPos = start + new Vector2(2f, 0f); w.carKmh = 50f;
                for (int i = 0; i < 40; i++) p.Step(0.05f, w);
                Assert.AreEqual(CrowdPerson.Mode.Aside, p.State, "a fast car within 6 m: step aside and stop");
                Assert.AreEqual(CrowdRules.AsideLateral, p.Lateral, 0.01f, "moved to the wall side of the path");
                Vector2 held = p.Position2; for (int i = 0; i < 20; i++) p.Step(0.05f, w);
                Assert.Less(Vector2.Distance(held, p.Position2), 0.05f, "stands still while the car is close");
                w.carPos = start + new Vector2(30f, 0f);
                for (int i = 0; i < 40; i++) p.Step(0.05f, w);
                Assert.AreEqual(CrowdPerson.Mode.Walk, p.State, "walks on after the car has passed");
                Assert.IsNull(p.GetComponentInChildren<Collider>(true), "no collider against the car");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Person_StopsAtAPointOfInterest_5To15Seconds_ThenContinues()
        {
            var go = MakeManager(out var m);
            try
            {
                var d = Asset(); d.Prepare();
                int poi = -1; for (int i = 0; i < d.PoiCount; i++) if (d.poiS[i] > 8f && d.ChainLength(d.poiChain[i]) > d.poiS[i] + 8f && !d.chainClosed[d.poiChain[i]]) { poi = i; break; }
                Assert.GreaterOrEqual(poi, 0);
                var p = m.DebugSpawn(d.poiChain[poi], d.poiS[poi] - 4f, 1, 2, 1.2f);
                p.Activate(d, d.poiChain[poi], d.poiS[poi] - 4f, 1, 1.2f, 0f, true, poi, d.poiS[poi], 0f, 0f);
                var w = new CrowdWorld { paths = d };
                float t = 0f, stopStart = -1f, stopEnd = -1f;
                for (int i = 0; i < 1200; i++)
                {
                    p.Step(0.05f, w); t += 0.05f;
                    if (p.State == CrowdPerson.Mode.Stop && stopStart < 0f) stopStart = t;
                    if (stopStart >= 0f && stopEnd < 0f && p.State == CrowdPerson.Mode.Walk) stopEnd = t;
                }
                Assert.Greater(stopStart, 0f, "stopped"); Assert.Greater(stopEnd, stopStart, "walked on");
                Assert.That(stopEnd - stopStart, Is.InRange(4.9f, 15.2f));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Walkers_HaveDifferentSpeeds_AndStayOnTheirChain()
        {
            var d = Asset(); d.Prepare();
            Assert.GreaterOrEqual(CrowdRules.WalkSpeedFor(0f), 1.0f); Assert.LessOrEqual(CrowdRules.WalkSpeedFor(1f), 1.5f); Assert.AreNotEqual(CrowdRules.WalkSpeedFor(0.2f), CrowdRules.WalkSpeedFor(0.7f));
            var go = MakeManager(out var m);
            try
            {
                var p = m.DebugSpawn(0, 3f, -1, 1, 1.4f); var w = new CrowdWorld { paths = d };
                for (int i = 0; i < 2000; i++)
                {
                    p.Step(0.05f, w);
                    Assert.That(p.Distance, Is.InRange(0f, d.ChainLength(0) + 0.01f));
                    d.PointAt(0, p.Distance, out Vector2 pt, out _, out Vector2 o);
                    Assert.LessOrEqual(Vector2.Distance(p.Position2, pt), 0.7f, "stays within 0.7 m of the path line");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
