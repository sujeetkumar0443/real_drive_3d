using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Crowd;
using RealDrive.EditorTools;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_58: the living city. The real scene with its colliders, stepped without play mode.</summary>
    public sealed class Prompt58Tests
    {
        LaneGraphData _g, _driving;

        [OneTimeSetUp] public void Open()
        {
            EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); WorldRules.Active = Object.FindAnyObjectByType<CityWorld>();
            _g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityTraffic58.GraphPath); _g.Prepare(); _driving = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); _driving.Prepare();
        }
        [OneTimeTearDown] public void Close() { WorldRules.Active = null; CityLevel.Set(1f); EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }

        static readonly Vector2 Downtown = new Vector2(-250f, 110f), Beach = new Vector2(-650f, -330f), Suburb = new Vector2(-1000f, 530f);

        // ------------------------------------------------ places for cars
        [Test] public void SpawnIndex_FindsLanesInTheRing_Everywhere()
        {
            var index = new TrafficSpawnIndex(_g);
            foreach (var p in new[] { Downtown, Beach, Suburb })
            {
                index.Refresh(p, TrafficViewRules.MaxRadius); Assert.Greater(index.Count, 100, p.ToString()); int beyond = 0;
                for (int i = 0; i < index.Count; i++) { var s = index[i]; Assert.LessOrEqual(Vector2.Distance(s.pos, p), TrafficViewRules.MaxRadius + 1f); Assert.Less(Vector2.Distance(_g.lanes[s.lane].PointAt(s.s), s.pos), 0.1f, "the place is on its lane"); if (Vector2.Distance(s.pos, p) > TrafficViewRules.OpenAppearDistance) beyond++; }
                Assert.Greater(beyond, 20, "room beyond the distance where cars may appear in the open picture");
            }
        }

        [Test] public void InnerLanes_KeepEveryLaneOfTheNavigation_AndEveryLaneLeadsOn()
        {
            Assert.Greater(_g.lanes.Length, _driving.lanes.Length); for (int i = 0; i < _driving.lanes.Length; i++) { Assert.AreEqual(_driving.lanes[i].segment, _g.lanes[i].segment); Assert.AreEqual(_driving.lanes[i].Length, _g.lanes[i].Length, 0.01f); }
            foreach (var l in _g.lanes) Assert.Greater(l.next.Length, 0, $"lane {l.id} is a dead end"); Assert.IsTrue(TracedLaneGraphBuilder.StronglyConnected(_driving));
            var home = new HashSet<int> { 0 }; for (bool more = true; more;) { more = false; foreach (var l in _g.lanes) if (!home.Contains(l.id) && l.next.Any(home.Contains)) { home.Add(l.id); more = true; } } Assert.AreEqual(_g.lanes.Length, home.Count, "no car is caught on the added lanes: every lane leads back to the network of the navigation");
        }

        // ------------------------------------------------ how many
        [Test] public void TargetCars_ByDistrictAndHour()
        {
            var tm = Object.FindAnyObjectByType<TrafficManager>(); int cap = tm.MaxCapacity; float level = TrafficDensityRules.LevelDensity(0.8f); int T(District d, float dark, float setting) => TrafficDensityRules.TargetCars(cap, setting, TrafficDensityRules.DistrictFactor(d), dark);
            Assert.AreEqual(MegaCityTraffic58.PoolCars, tm.PoolSize);
            Assert.That(T(District.Downtown, 0f, level), Is.InRange(24, 32)); Assert.That(T(District.Commercial, 0f, level), Is.InRange(24, 32)); Assert.Greater(T(District.Suburb, 0f, level), 12); Assert.AreEqual(0, T(District.Downtown, 0f, TrafficDensityRules.LevelDensity(0f)));
            Assert.AreEqual(0.5f, T(District.Downtown, 1f, level) / (float)T(District.Downtown, 0f, level), 0.04f, "about half at night");
        }

        [Test] public void TargetPeople_ByDistrictAndHour()
        {
            int T(District d, float h, float dark) => CrowdRules.TargetCount(1f, CrowdRules.DistrictFactor(d), h, dark);
            Assert.AreEqual(32, T(District.Downtown, 12f, 0f)); Assert.GreaterOrEqual(T(District.Commercial, 12f, 0f), 26); Assert.That(T(District.Residential, 12f, 0f), Is.InRange(12, 20)); Assert.Less(T(District.Downtown, 22f, 1f), 14); Assert.AreEqual(0, T(District.Downtown, 3f, 1f));
        }

        // ------------------------------------------------ nothing pops
        [Test] public void NothingAppearsOrVanishesInTheOpenPicture_WhileDrivingUpTheAvenue()
        {
            var lane = _driving.lanes.Where(l => !l.isConnector).OrderByDescending(l => l.Length - Vector2.Distance(l.PointAt(l.Length * 0.5f), Downtown)).First();
            var bad = new List<string>(); int cars = 0, people = 0; bool hooked = false; Transform me = null; TrafficManager sim = null; MegaCityTraffic58.CrowdProbe crowd = null;
            try
            {
                MegaCityTraffic58.Simulate(lane.PointAt(0f), lane.DirectionAt(0f), 45f, 0.8f, 0f, out sim, t =>
                {
                    var tm = TrafficManager.Instance; float s = Mathf.Min(lane.Length, t * 12f); Vector2 at = lane.PointAt(s), dir = lane.DirectionAt(s);
                    if (!hooked)
                    {
                        hooked = true; me = GameObject.Find("observer58").transform; crowd = MegaCityTraffic58.StartCrowd(tm.transform);
                        tm.Appeared = (c, d, inView, hidden, fill) => { cars++; if (fill || !inView) return; if (d < (hidden ? TrafficViewRules.HiddenAppearDistance : TrafficViewRules.OpenAppearDistance)) bad.Add($"car appeared {d:0} m, hidden {hidden}"); };
                        tm.Vanished = (c, d, inView, hidden, fill) => { if (inView && !hidden && d < TrafficViewRules.OpenAppearDistance) bad.Add($"car vanished {d:0} m"); };
                        crowd.crowd.Appeared = (p, d, inView, fill) => { people++; if (inView && !fill && d < CrowdRules.NoSpawnViewRange) bad.Add($"person appeared {d:0} m"); }; crowd.crowd.Vanished = (p, d, inView, fill) => { if (inView && d < CrowdRules.NoSpawnViewRange) bad.Add($"person vanished {d:0} m"); };
                    }
                    me.position = new Vector3(at.x, 0.5f, at.y); crowd.Step(0.02f, tm, at, dir, 12f, 0f, at, 43f, dir);
                });
                Assert.Greater(cars, 25); Assert.Greater(people, 25); CollectionAssert.IsEmpty(bad); Assert.Greater(crowd.ahead / crowd.active, 0.5, "most people are ahead");
            }
            finally { MegaCityTraffic58.EndSimulation(sim ?? TrafficManager.Instance); }
        }

        [Test] public void SlowPhone_LowersTheCity_WithoutTakingAnythingOutOfThePicture()
        {
            var bad = new List<string>(); bool hooked = false; int before = 0, after = 0, folkBefore = 0, folkAfter = 0; TrafficManager sim = null; MegaCityTraffic58.CrowdProbe crowd = null;
            try
            {
                MegaCityTraffic58.Simulate(Downtown, Vector2.up, 60f, 0.8f, 0f, out sim, t =>
                {
                    var tm = TrafficManager.Instance; if (!hooked) { hooked = true; crowd = MegaCityTraffic58.StartCrowd(tm.transform); }
                    crowd.Step(0.02f, tm, Downtown, Vector2.up, 12f, 0f, Downtown, 0f, Vector2.up); if (t < 15f) { before = tm.ActiveCount; folkBefore = crowd.crowd.ActiveCount; return; }
                    if (CityLevel.Share > 0.6f) { CityLevel.Set(0.5f); tm.Vanished = (c, d, inView, hidden, fill) => { if (inView && !hidden && d < TrafficViewRules.ShownDistance) bad.Add($"car {d:0} m"); }; crowd.crowd.Vanished = (p, d, inView, fill) => { if (inView && d < CrowdRules.DrawDistance) bad.Add($"person {d:0} m"); }; }
                    after = tm.ActiveCount; folkAfter = crowd.crowd.ActiveCount;
                });
                CollectionAssert.IsEmpty(bad); Assert.Less(after, before * 0.8f, "fewer cars"); Assert.Less(folkAfter, folkBefore, "fewer people"); Assert.Greater(after, 8);
            }
            finally { CityLevel.Set(1f); MegaCityTraffic58.EndSimulation(sim ?? TrafficManager.Instance); }
        }

        // ------------------------------------------------ zebra crossings
        [Test] public void Crossings_JoinTwoFootpaths_OverTheLanes()
        {
            var data = AssetDatabase.LoadAssetAtPath<PedestrianCrossings>(MegaCityCrossings.AssetPath); var paths = AssetDatabase.LoadAssetAtPath<CrowdPathData>(MegaCitySystems.PathAsset); paths.Prepare(); Assert.GreaterOrEqual(data.crossings.Length, 20);
            foreach (var c in data.crossings)
            {
                foreach (var p in new[] { c.a, c.b }) { Assert.IsTrue(MegaCityRoads.Surface(p, out _, out var type)); Assert.AreNotEqual(SurfaceType.Asphalt, type, "people wait on the pavement"); }
                Assert.IsTrue(MegaCityRoads.Surface(new Vector3((c.stripeA.x + c.stripeB.x) * 0.5f, 0f, (c.stripeA.y + c.stripeB.y) * 0.5f), out _, out var road)); Assert.AreEqual(SurfaceType.Asphalt, road); Assert.Greater(c.cuts.Length, 0); Assert.That(c.Length, Is.InRange(6f, 24f));
                paths.PointAt(c.chainA, c.sA, out var a, out _, out _); paths.PointAt(c.chainB, c.sB, out var b, out _, out _); Assert.Less(Vector2.Distance(a, new Vector2(c.a.x, c.a.z)), 17f); Assert.Less(Vector2.Distance(b, new Vector2(c.b.x, c.b.z)), 17f); if (c.phase >= 0) Assert.IsTrue(_g.junctions[c.junction].signalised);
            }
        }

        [Test] public void PeopleCross_OnlyWithRedForTheCars_AndNobodyIsTouched([Values(0, 1)] int place)
        {
            var at = place == 0 ? Downtown : Beach; TrafficManager sim = null; MegaCityTraffic58.CrowdProbe crowd = null; var on = new HashSet<CrowdPerson>(); var early = new List<string>(); int lit = 0;
            try
            {
                var probe = MegaCityTraffic58.Simulate(at, Vector2.up, 150f, 1f, 0f, out sim, t =>
                {
                    var tm = TrafficManager.Instance; if (crowd == null) crowd = MegaCityTraffic58.StartCrowd(tm.transform); crowd.Step(0.02f, tm, at, Vector2.up, 12f, 0f, at + new Vector2(500f, 0f), 0f, Vector2.up);
                    for (int i = 0; i < crowd.crowd.ActiveCount; i++)
                    {
                        var p = crowd.crowd.Active(i); if (!p.OnRoad) { on.Remove(p); continue; } if (!on.Add(p)) continue; var c = tm.Crossings.crossings[p.Crossing]; if (c.phase < 0) continue; lit++;
                        if (TrafficManager.CycleFor(tm.Graph, c.junction).ColourFor(c.phase, tm.SimTime) != SignalColour.Red) early.Add($"crossing {p.Crossing} at {t:0.0} s");
                    }
                });
                Assert.Greater(crowd.crossed, 5, "people use the crossings"); if (place == 0) Assert.Greater(lit, 0); CollectionAssert.IsEmpty(early); Assert.AreEqual(0, crowd.touched, string.Join("\n", crowd.events)); Assert.AreEqual(0, probe.OverlapMovingMoving); Assert.AreEqual(0, probe.OverlapMovingParked); Assert.Greater(probe.AverageShare, 0.45f, "the traffic still flows");
            }
            finally { MegaCityTraffic58.EndSimulation(sim ?? TrafficManager.Instance); }
        }

        [Test] public void NobodyStepsOut_InsideTheBrakingDistanceOfThePlayer()
        {
            Vector2 a = new Vector2(-6f, 0f), b = new Vector2(6f, 0f), north = Vector2.up;
            Assert.IsFalse(CrowdRules.PlayerLetsCross(a, b, new Vector2(2f, -30f), north * 16f), "58 km/h, 30 m away"); Assert.IsTrue(CrowdRules.PlayerLetsCross(a, b, new Vector2(2f, -80f), north * 16f)); Assert.IsTrue(CrowdRules.PlayerLetsCross(a, b, new Vector2(2f, -12f), Vector2.zero), "he stands");
            Assert.IsFalse(CrowdRules.PlayerLetsCross(a, b, new Vector2(2f, -2f), Vector2.zero), "right in front of the bumper"); Assert.IsTrue(CrowdRules.PlayerLetsCross(a, b, new Vector2(2f, 9f), north * 16f), "he has passed");
            for (float v = 2f; v < 35f; v += 1f) Assert.Greater(CrowdRules.SafeStop(v), v * v / (2f * 7f) + v * 0.8f, "always more than the car needs to stop");
        }

        [Test] public void OnTheStripes_PeopleStopHurryOrStepBack_AndNeverWalkIntoTheCar()
        {
            for (float speed = 0f; speed <= 22f; speed += 2f) for (float start = -40f; start <= -5f; start += 5f) for (float x = -6f; x <= 6f; x += 1f)
            {
                // the player keeps his speed and does not brake at all: whoever has the time to get out of the way does it
                Vector2 p = new Vector2(x, 0f), car = new Vector2(1.7f, start), walk = Vector2.right; float into = 0f; if (speed > 0f && (-start - 2.4f) / speed < 1.1f) continue;
                for (int k = 0; k < 400; k++) { var r = CrowdRules.React(p, walk, car, Vector2.up, Vector2.up * speed); p += walk * (0.02f * (r == CrowdRules.Reaction.Hold ? 0f : r == CrowdRules.Reaction.Go ? CrowdRules.CrossSpeed : r == CrowdRules.Reaction.Hurry ? CrowdRules.HurrySpeed : -CrowdRules.HurrySpeed)); if (p.x > 7f) break; car.y += speed * 0.02f; if (Mathf.Abs(p.y - car.y) < 2.2f && Mathf.Abs(p.x - car.x) < 0.9f) into += 0.02f; }
                Assert.Less(into, 0.021f, $"speed {speed} start {start} x {x}");
            }
        }

        // ------------------------------------------------ parked cars
        [Test] public void ParkedCars_AreClearOfLanesStopsZebrasAndEachOther()
        {
            var field = Object.FindAnyObjectByType<ParkedCarField>(); var tm = Object.FindAnyObjectByType<TrafficManager>(); var cars = field.Cars; Assert.That(cars.Length, Is.InRange(200, 400)); int same = 0;
            var prints = cars.Select(c => { var b = tm.PoolCar(field.Fleet[c.model]).GetComponent<BoxCollider>(); return Footprint.Of(c.pos, c.yaw, b.center.x, b.center.z, b.size.x, b.size.z); }).ToArray(); var stops = Resources.Load<DestinationCatalog>("DestinationCatalog_MegaCity").entries.Select(e => new Vector2(e.drop.x, e.drop.z)).ToArray(); var zebra = AssetDatabase.LoadAssetAtPath<PedestrianCrossings>(MegaCityCrossings.AssetPath);
            var near = new List<Vector2>(); const float Needed = 1.4f;      // half a car (1.1 m) and 0.3 m
            for (int i = 0; i < cars.Length; i++)
            {
                var f = prints[i]; Vector2 right = new Vector2(f.f.y, -f.f.x);
                foreach (var l in _g.lanes) { if ((l.PointAt(l.Length * 0.5f) - f.c).magnitude > l.Length * 0.5f + 8f) continue; for (float s = 0f; s <= l.Length; s += 1f) { Vector2 d = l.PointAt(s) - f.c; if (d.sqrMagnitude > 64f) continue; float dx = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, right)) - f.hw), dy = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, f.f)) - f.hl), gap = Mathf.Sqrt(dx * dx + dy * dy); if (gap < Needed - 0.06f) near.Add(f.c); } }
                foreach (var s in stops) Assert.Greater(Vector2.Distance(s, f.c), 8f, "mission stop"); foreach (var z in zebra.crossings) Assert.Greater(Vector2.Distance((z.stripeA + z.stripeB) * 0.5f, f.c), 5f, "zebra");
                for (int k = 0; k < i; k++) if ((prints[k].c - f.c).sqrMagnitude < 64f) Assert.AreEqual(0f, Footprint.Penetration(f, prints[k]), $"cars {i} and {k}");
                if (i > 25 && cars[i].model == cars[i - 1].model && cars[i].colour == cars[i - 1].colour) same++;
            }
            Assert.AreEqual(0, near.Distinct().Count(), string.Join(" ", near.Distinct())); Assert.AreEqual(0, same, "neighbours are different");
        }

        // ------------------------------------------------ automatic level
        static void Run(CityLevelRule r, float seconds, float frameMs, float workMs) { for (float t = 0f; t < seconds; t += frameMs / 1000f) r.Frame(frameMs / 1000f, workMs); }

        [Test] public void CityLevel_GoesDownAfterFiveSlowSeconds_AndUpOnlyAfterThirtyFastOnes()
        {
            var r = new CityLevelRule(); Run(r, 60f, 16.7f, 9f); Assert.AreEqual(1f, r.Share); Run(r, 3f, 30f, 30f); Assert.AreEqual(1f, r.Share, "three slow seconds are not enough"); Run(r, 4f, 30f, 30f); Assert.AreEqual(0.75f, r.Share); Run(r, 7f, 30f, 30f); Assert.AreEqual(0.5f, r.Share); Run(r, 30f, 30f, 30f); Assert.AreEqual(0.5f, r.Share, "never below half");
            Run(r, 25f, 16.7f, 9f); Assert.AreEqual(0.5f, r.Share); Run(r, 8f, 16.7f, 9f); Assert.AreEqual(0.75f, r.Share, "a 60 FPS cap does not keep it down"); Run(r, 60f, 16.7f, 16f); Assert.AreEqual(0.75f, r.Share, "16 ms of work is not fast enough");
        }

        [Test] public void CityLevel_WaitsLonger_AfterARiseThatWasTooMuch_AndIgnoresHitches()
        {
            var r = new CityLevelRule(); Run(r, 6f, 30f, 30f); Assert.AreEqual(0.75f, r.Share); Run(r, 32f, 16.7f, 9f); Assert.AreEqual(1f, r.Share); Run(r, 7f, 30f, 30f); Assert.AreEqual(0.75f, r.Share); Run(r, 40f, 16.7f, 9f); Assert.AreEqual(0.75f, r.Share, "60 seconds this time"); Run(r, 24f, 16.7f, 9f); Assert.AreEqual(1f, r.Share);
            for (int i = 0; i < 10; i++) r.Frame(2f, 2000f); Assert.AreEqual(1f, r.Share, "loading hitches do not count");
        }
    }
}
