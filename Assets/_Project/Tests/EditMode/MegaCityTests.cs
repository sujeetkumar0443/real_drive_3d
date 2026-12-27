using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Crowd;
using RealDrive.EditorTools;
using RealDrive.Gameplay;
using RealDrive.Levels;
using RealDrive.Navigation;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_55: World_MegaCity (the owner's city pack) - scene, materials, roads with a flyover, traffic, footpaths, places and levels. The old city keeps its own tests.</summary>
    public class MegaCityTests
    {
        const string Pack = "Assets/Mega City Environment";
        RoadNetworkData _net; LaneGraphData _g; DestinationCatalog _places; LevelCatalog _levels;

        [OneTimeSetUp]
        public void Open()
        {
            EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
            _net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); _g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); _g.Prepare();
            _places = Resources.Load<DestinationCatalog>("DestinationCatalog_MegaCity"); _levels = Resources.Load<LevelCatalog>("LevelCatalog_MegaCity");
        }
        [OneTimeTearDown] public void Close() { WorldRules.Active = null; EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }

        static T One<T>() where T : Component { var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include); Assert.AreEqual(1, all.Length, typeof(T).Name); return all[0]; }
        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
        static Vector2 Dir(float h) => new Vector2(Mathf.Sin(h * Mathf.Deg2Rad), Mathf.Cos(h * Mathf.Deg2Rad));

        // ------------------------------------------------ scene and materials
        [Test] public void Scene_HasOneOfEverySystem_AndNoLightsOrCamerasOfThePack()
        {
            One<MapRoot>(); One<CityWorld>(); One<CityLod>(); One<TrafficManager>(); One<CrowdManager>(); One<LevelManager>(); One<PlayerCarSpawner>(); One<TimeOfDaySystem>(); One<StreetLightingController>(); One<MapBoundaryGuard>();
            Assert.AreEqual(1, Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude).Count(c => c.CompareTag("MainCamera")));
            foreach (var r in GameObject.Find("Map").GetComponentsInChildren<Transform>(true)) { Assert.IsNull(r.GetComponent<Light>(), r.name); Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(r.gameObject), r.name); }
        }

        [Test] public void EveryRenderer_HasASupportedMaterial_NothingIsPink()
        {
            var bad = new List<string>(); int n = 0;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                if (r.GetComponent<CloudLayer>() == null) foreach (var m in r.sharedMaterials) { n++;   // (the cloud layer makes its material when the game starts)
                    if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name.Contains("InternalError") || m.shader.name.StartsWith("Standard") || m.shader.name.StartsWith("Mobile/") || m.shader.name.StartsWith("Legacy")) bad.Add(r.name + ": " + (m == null ? "no material" : m.shader.name)); }
            Assert.Greater(n, 300); CollectionAssert.IsEmpty(bad);
        }

        [Test] public void City_UsesOnlyTheCityShaders_AndEveryMaterialHasItsTexture()
        {
            var used = new HashSet<string>(); foreach (var c in One<CityLod>().Cells) { var m = c.renderer.sharedMaterial; used.Add(m.shader.name); Assert.IsTrue(m.GetTexture(m.HasProperty("_BaseArray") ? "_BaseArray" : "_BaseMap") != null || AssetDatabase.GetAssetPath(m).Contains("MegaCity"), m.name); }
            CollectionAssert.IsSubsetOf(used, new[] { "RealDrive/CityLit", "RealDrive/CityCutout", "RealDrive/CityArray" });
        }

        [Test] public void Meshes_Are16Bit_AndNoTriangleOfThePackIsLost()
        {
            long tris = 0; foreach (var c in One<CityLod>().Cells) { if (c.renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue; /* PROMPT_58: simple shadow pieces are not part of the pack */ var m = c.renderer.GetComponent<MeshFilter>().sharedMesh; Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt16, m.indexFormat, m.name); for (int s = 0; s < m.subMeshCount; s++) tris += m.GetIndexCount(s) / 3; }
            Assert.That(tris, Is.InRange(160000, 215000));
        }

        [Test] public void Culling_KeepsTowersTo900Metres_AndPropsNear150()
        {
            var d = One<CityLod>().Distances; Assert.GreaterOrEqual(d[(int)CityLayer.Building], 900f); Assert.AreEqual(150f, d[(int)CityLayer.Prop], 20f); Assert.AreEqual(200f, d[(int)CityLayer.Tree], 20f); Assert.Greater(d[(int)CityLayer.Backdrop], 3000f);
        }

        [Test] public void Pack_IsImportedWithoutTheForbiddenFiles_AndWithoutItsVehiclesInTheScene()
        {
            var files = Directory.GetFiles(Pack, "*", SearchOption.AllDirectories); Assert.IsFalse(files.Any(f => f.EndsWith(".exr") || f.Contains("LightingData") || f.Contains("SkyBox") || f.Contains("Documentation")));
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include)) StringAssert.DoesNotContain("/Mega City Environment/Models/Vehicles/", AssetDatabase.GetAssetPath(mf.sharedMesh));
        }

        // ------------------------------------------------ roads
        [Test] public void Network_IsValid_AndDeadEndsAreTheFourOfThePack()
        {
            CollectionAssert.IsEmpty(_net.Validate()); CollectionAssert.AreEquivalent(new[] { 2, 28, 46, 47 }, Enumerable.Range(0, _net.nodes.Count).Where(i => _net.nodes[i].culDeSac)); Assert.IsTrue(_net.IsTraced);
        }

        [Test] public void Network_MatchesTheJson() { var fresh = MegaCityRoads.ReadNetwork(File.ReadAllText(MegaCityRoads.JsonPath)); Assert.AreEqual(fresh.ContentHash(), _net.ContentHash()); Object.DestroyImmediate(fresh); }

        [Test] public void Trace_LiesOnTheRoadSurface_WithinThirtyCentimetres()
        {
            var f = MegaCityRoads.VerifyTrace(_net, out int n); Assert.Greater(n, 2500);
            CollectionAssert.IsEmpty(f.Where(x => x.what.StartsWith("height") || x.what.StartsWith("no ground") || x.what.StartsWith("surface")).Select(x => $"road {x.segment} {x.p}: {x.what}"));
        }

        [Test] public void Lanes_HaveRoomForACar_AndNeverLeaveTheGround()
        {
            var f = MegaCityRoads.VerifyLanes(_g, _net, out int n); Assert.Greater(n, 7000); CollectionAssert.IsEmpty(f.Where(x => x.what.Contains("closer than") || x.what.Contains("no ground")).Select(x => $"{x.p}: {x.what}"));
            Assert.Less(f.Count, n / 200, "the corner of a kerb may be cut, nothing more");
        }

        [Test] public void Lanes_KeepRight_AtTheOffsetOfTheirRoad()
        {
            foreach (var l in _g.lanes)
            {
                if (l.isConnector) continue; var line = _net.Centerline(l.segment); var p = l.PointAt(l.Length * 0.5f); var d = l.DirectionAt(l.Length * 0.5f); Vector2 right = new Vector2(d.y, -d.x); float best = float.MaxValue; Vector2 c = default;
                for (float s = 0f; s <= line.Length; s += 0.5f) { var q = line.PointAt(s); float e = (q - p).sqrMagnitude; if (e < best) { best = e; c = q; } }
                Assert.AreEqual(_net.LaneOffsetOf(l.segment), Vector2.Dot(p - c, right), 1.2f, $"lane {l.id} of road {l.segment}");
            }
        }

        [Test] public void Graph_IsStronglyConnected_AndSignalsAreWhereThePackHasLights()
        {
            Assert.IsTrue(TracedLaneGraphBuilder.StronglyConnected(_g)); var lit = Enumerable.Range(0, _g.junctions.Length).Where(i => _g.junctions[i].signalised).ToArray();
            CollectionAssert.AreEquivalent(MegaCityRoads.SignalNodes(_net, MegaCityRoads.SignalFeet), lit); foreach (int j in lit) { Assert.GreaterOrEqual(_g.junctions[j].degree, 3); Assert.Less(MegaCityRoads.SignalFeet.Min(p => Vector2.Distance(Flat(p), _g.junctions[j].position)), 25f); }
            Assert.AreEqual(14, One<TrafficManager>().SignalHeadCount);
        }

        // ------------------------------------------------ the flyover and the road under it
        int Over => _net.segments.FindIndex(s => s.elevated);
        int Under => _net.segments.FindIndex(s => (s.a == 19 && s.b == 15) || (s.a == 15 && s.b == 19));

        /// <summary>The point (x, z) where the two centre lines cross, and both heights there.</summary>
        void Crossing(out Vector2 at, out float high, out float low)
        {
            var a = _net.Centerline(Over); var b = _net.Centerline(Under); float best = float.MaxValue; at = default; high = low = 0f;
            for (float s = 0f; s <= a.Length; s += 0.5f) for (float t = 0f; t <= b.Length; t += 0.5f) { float d = Vector2.Distance(a.PointAt(s), b.PointAt(t)); if (d < best) { best = d; at = a.PointAt(s); high = TracedLaneGraphBuilder.HeightAt(_net.segments[Over].line, s); low = TracedLaneGraphBuilder.HeightAt(_net.segments[Under].line, t); } }
            Assert.Less(best, 1f);
        }

        [Test] public void Flyover_PassesHighAboveTheRoadBelow_AndSharesNoJunction()
        {
            Assert.AreEqual(1, _net.segments.Count(s => s.elevated)); Crossing(out _, out float high, out float low); Assert.Greater(high - low, 6f); var o = _net.segments[Over]; var u = _net.segments[Under]; CollectionAssert.IsEmpty(new[] { o.a, o.b }.Intersect(new[] { u.a, u.b }));
            foreach (var l in _g.lanes.Where(l => !l.isConnector && l.segment == Over)) foreach (int c in l.next) foreach (int n in _g.lanes[c].next) Assert.AreNotEqual(Under, _g.lanes[n].segment, "no turn from the flyover on to the road under it");
        }

        [Test] public void NearestLane_UsesTheHeight_OnAndUnderTheFlyover()
        {
            Crossing(out var at, out float high, out float low);
            Assert.IsTrue(LevelRoadCheck.Locate(_g, new Vector3(at.x, high, at.y), 12f, out int up, out _)); Assert.AreEqual(Over, _g.lanes[up].segment); Assert.IsTrue(LevelRoadCheck.Locate(_g, new Vector3(at.x, low, at.y), 12f, out int down, out _)); Assert.AreEqual(Under, _g.lanes[down].segment);
            var planner = new RoutePlanner(_g); foreach (var (seg, y) in new[] { (Over, high), (Under, low) }) { var d = _g.lanes.First(l => !l.isConnector && l.segment == seg); var fwd = d.DirectionAt(d.Length * 0.5f); Assert.IsTrue(planner.FindStart(at, fwd, out int lane, out _, y)); Assert.AreEqual(seg, _g.lanes[lane].segment); Assert.IsTrue(planner.FindTarget(at, out lane, out _, y)); Assert.AreEqual(seg, _g.lanes[lane].segment); }
        }

        [Test] public void RouteOverTheFlyover_HasItsHeights_AndTheRouteBelowStaysDown()
        {
            Crossing(out var at, out float high, out float low); var planner = new RoutePlanner(_g); var r = new NavRoute(); var o = _net.segments[Over]; Vector2 far = _places.entries.First(e => e.id == "clock_tower").drop is var c ? Flat(c) : default;
            var up = _g.lanes.First(l => !l.isConnector && l.segment == Over && l.junction == o.a); Assert.IsTrue(planner.Plan(up.PointAt(1f), up.DirectionAt(1f), far, r, up.HeightAt(1f), 0f)); Assert.IsTrue(r.HasHeights); Assert.Greater(r.heights.Max(), 6f);
            var below = _g.lanes.First(l => !l.isConnector && l.segment == Under); Assert.IsTrue(planner.Plan(below.PointAt(0.5f), below.DirectionAt(0.5f), below.PointAt(below.Length - 0.5f), r, low, low)); Assert.Less(r.heights.Max(), 1f); Assert.Less(r.Length, below.Length + 1f);
        }

        // ------------------------------------------------ traffic, walkers, lamps
        [Test] public void ParkedCars_StandOffTheLanes()
        {
            var cars = One<ParkedCarField>().Cars; Assert.That(cars.Length, Is.InRange(200, 400));
            foreach (var c in cars) foreach (var l in _g.lanes) for (float s = 0f; s <= l.Length; s += 2f) Assert.Greater(Vector2.Distance(l.PointAt(s), c.pos), 1.9f, $"parked car {c.pos} on lane {l.id}");
        }

        [Test] public void Walkers_StayOnPavedGround_OffTheLanes_AndOutOfWalls()
        {
            var p = AssetDatabase.LoadAssetAtPath<CrowdPathData>(MegaCitySystems.PathAsset); p.Prepare(); Assert.Greater(p.TotalLength, 8000f); Assert.AreEqual(p.points.Length, p.heights.Length); int off = 0, inWall = 0, onLane = 0, n = 0;
            var lanePts = new HashSet<(int, int)>(); foreach (var l in _g.lanes) for (float s = 0f; s <= l.Length; s += 0.5f) { var q = l.PointAt(s); lanePts.Add((Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y))); }
            for (int c = 0; c < p.ChainCount; c++) for (float s = 0f; s <= p.ChainLength(c); s += 2f)
                {
                    p.PointAt(c, s, out var q, out _, out _); float y = p.HeightAt(c, s); n++; if (!MegaCityRoads.Surface(new Vector3(q.x, y, q.y), out var hit, out var type) || type != SurfaceType.Concrete || Mathf.Abs(hit.point.y - y) > 0.25f) off++;
                    if (!MegaCitySystems.Clear(new Vector3(q.x, y + 1.05f, q.y), 0.25f)) inWall++; if (lanePts.Contains((Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y)))) onLane++;
                }
            Assert.AreEqual(0, inWall, "in a wall"); Assert.AreEqual(0, onLane, "on a lane"); Assert.Less(off, n / 100, $"{off} of {n} not on paved ground");
        }

        [Test] public void NightLights_FitTheLimitOfOneMesh_SoTheHeadlightsAlwaysLightTheRoad()
        {
            var so = new SerializedObject(One<StreetLightingController>()); var pipe = new SerializedObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset"));
            Assert.LessOrEqual(so.FindProperty("maxRealLights").intValue + 2, pipe.FindProperty("m_AdditionalLightsPerObjectLimit").intValue);
        }

        [Test] public void StreetLamps_AreThePacksLamps() { var lamps = One<MapRoot>().LampHeads; Assert.AreEqual(88, lamps.Count()); }

        // ------------------------------------------------ places, levels, start
        [Test] public void Places_HaveASafeKerbStop_OnTheRightSide()
        {
            Assert.AreEqual(33, _places.entries.Length); Assert.AreEqual(33, _places.entries.Select(e => e.id).Distinct().Count());
            foreach (var e in _places.entries)
            {
                Assert.IsTrue(LevelRoadCheck.Locate(_g, e.drop, 1f, out int lane, out _), e.id); var l = _g.lanes[lane]; Assert.IsFalse(l.isConnector, e.id); Assert.IsFalse(_net.segments[l.segment].elevated, e.id);
                Assert.IsTrue(MegaCityRoads.Surface(e.drop, out var hit, out var type), e.id); Assert.AreEqual(SurfaceType.Asphalt, type, e.id); Assert.AreEqual(e.drop.y, hit.point.y, 0.3f, e.id); Assert.IsTrue(MegaCitySystems.Clear(e.drop + Vector3.up * 1.6f, 1.2f), e.id);
                foreach (var j in _g.junctions) if (j.degree >= 3) Assert.Greater(Vector2.Distance(j.position, Flat(e.drop)), 14f, e.id);
            }
        }

        [Test] public void Levels_KeepTheRulesOfTheOldCity_AndEveryTripHasARoute()
        {
            var old = Resources.Load<LevelCatalog>("LevelCatalog"); Assert.AreEqual(20, _levels.levels.Length); var planner = new RoutePlanner(_g); var r = new NavRoute(); var mood = MoodSettings.Load();
            for (int i = 0; i < 20; i++)
            {
                var a = _levels.levels[i]; var b = old.levels[i]; Assert.AreEqual(b.levelId, a.levelId); Assert.AreEqual(b.trips.Length, a.trips.Length, a.levelId); Assert.AreEqual(b.startHour, a.startHour); Assert.AreEqual(b.trafficDensity, a.trafficDensity); Assert.AreEqual(b.coinsPerStar, a.coinsPerStar); Assert.AreEqual(b.moodBonus, a.moodBonus); Assert.AreEqual(b.unlockRequiresLevelId, a.unlockRequiresLevelId); Assert.AreEqual(b.carRestriction, a.carRestriction);
                Vector3 pos = a.startPosition; Vector2 fwd = Dir(a.startHeading); Assert.IsTrue(LevelRoadCheck.Locate(_g, pos, 1.5f, out _, out _, true), a.levelId + " start");
                foreach (var t in a.trips)
                {
                    Assert.IsTrue(_places.TryFind(t.pickupId, out _), a.levelId); Assert.IsTrue(_places.TryFind(t.destinationId, out var d), a.levelId); Assert.AreEqual(d.displayName, t.destinationName, a.levelId); Assert.IsTrue(planner.Plan(Flat(pos), fwd, Flat(t.pickup), r, pos.y, t.pickup.y), a.levelId); float len = r.Length; Assert.IsTrue(planner.Plan(Flat(t.pickup), Dir(t.pickupHeading), Flat(t.drop), r, t.pickup.y, t.drop.y), a.levelId); len += r.Length;
                    Assert.AreEqual(len, t.routeLength, 30f, a.levelId); Assert.GreaterOrEqual(t.timeLimit, len / mood.limitSpeed, a.levelId + ": time for the way"); pos = t.drop; fwd = Dir(d.heading);
                }
            }
            string[] far = { "airport", "junkyard", "dockyard" }; for (int i = 0; i < 9; i++) foreach (var t in _levels.levels[i].trips) { CollectionAssert.DoesNotContain(far, t.pickupId); CollectionAssert.DoesNotContain(far, t.destinationId); }
            Assert.Less(_levels.levels[0].trips[0].routeLength, 700f);
        }

        [Test] public void LevelSelection_ShowsTheLevelsOfThisCity()
        {
            for (int n = 1; n <= 20; n++) { var d = _levels.Find(LevelInfoCatalog.IdFor(n)); var i = LevelInfoCatalog.Get(n); Assert.AreEqual(d.title.ToUpperInvariant(), i.name); Assert.AreEqual(d.trips.Length, i.passengerCount); Assert.AreEqual(d.trips.Sum(t => t.timeLimit), i.timeLimitSeconds, 1f); }
        }

        [Test] public void PlayerStart_IsOnARightHandLane_FacingAlongTheRoad()
        {
            var o = GameObject.Find("PlayerSpawn"); Assert.IsNotNull(o); Assert.IsTrue(LevelRoadCheck.Locate(_g, o.transform.position, 1f, out int lane, out _)); var l = _g.lanes[lane]; Assert.IsFalse(l.isConnector); float best = float.MaxValue, at = 0f;
            for (float s = 0f; s <= l.Length; s += 0.5f) { float d = Vector2.Distance(l.PointAt(s), Flat(o.transform.position)); if (d < best) { best = d; at = s; } } Assert.Greater(Vector2.Dot(l.DirectionAt(at), Dir(o.transform.eulerAngles.y)), 0.98f);
        }

        // ------------------------------------------------ bounds, water, switch
        [Test] public void Bounds_AreARectangleAroundEveryRoad_AndTheSeaIsWater()
        {
            var m = One<MapRoot>(); Assert.IsTrue(m.UsesRect); foreach (var n in _net.nodes) { Assert.IsTrue(m.IsInside(new Vector3(n.pos.x, 0f, n.pos.y)), n.pos.ToString()); } Assert.IsFalse(m.IsInside(new Vector3(m.RectMax.x + 5f, 0f, 0f)));
            var w = One<CityWorld>(); Assert.Greater(w.WaterCells, 1000); Assert.IsTrue(w.DeepWater(new Vector3(-600f, -1f, -560f))); Assert.IsFalse(w.DeepWater(new Vector3(-1250f, -3f, 600f)), "the grass valley by the airport is no sea"); foreach (var l in _g.lanes) for (float s = 0f; s <= l.Length; s += 5f) Assert.IsFalse(w.IsWater(l.PointAt(s)), $"lane {l.id} at {l.PointAt(s)}");
        }

        [Test] public void OneConstant_SwitchesSceneCatalogsAndBuildList()
        {
            Assert.AreEqual(SceneNames.UseMegaCity ? SceneNames.MegaCity : SceneNames.WorldTest, SceneNames.GameWorld); var on = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => Path.GetFileNameWithoutExtension(s.path)).ToList(); CollectionAssert.Contains(on, SceneNames.GameWorld);
            Assert.AreEqual("LevelCatalog_MegaCity", SceneNames.WorldAsset("LevelCatalog"), "the open scene is the new city"); Assert.IsTrue(File.Exists("Assets/_Project/Scenes/World_Test.unity"));
        }
    }
}
