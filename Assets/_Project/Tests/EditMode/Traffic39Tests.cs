using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Crowd;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_39: conflict-based junctions, car following, spawning, signals, no overlaps / moving share in a stepped run, walking gait and clear sidewalk paths.</summary>
    public class Traffic39Tests
    {
        const int Seed = 7;
        static RoadNetworkData _net; static MapSettings _cfg; static RoadGeometryResult _roads; static LaneGraphData _graph; static MapLayout _layout;
        static RoadNetworkData Net() => _net != null ? _net : (_net = RoadNetworkFactory.CreateDefault(Seed));
        static MapSettings Cfg() => _cfg != null ? _cfg : (_cfg = ScriptableObject.CreateInstance<MapSettings>());
        static RoadGeometryResult Roads() => _roads != null ? _roads : (_roads = RoadGeometryBuilder.Build(Net(), Cfg(), new MapGeometry(Net().mapHalfSize, Cfg().chunkSize)));
        static MapLayout Layout() => _layout != null ? _layout : (_layout = MapLayoutGenerator.Generate(Net(), Cfg(), Roads(), Seed));
        static LaneGraphData Graph() { if (_graph == null) { _graph = LaneGraphBuilder.Build(Net(), Cfg()); _graph.Prepare(); } return _graph; }

        static bool Straight(Lane c) => Vector2.Angle(c.DirectionAt(0f), c.DirectionAt(c.Length)) < 20f;

        [Test]
        public void Junction_NonCrossingPathsPassTogether_CrossingPathsWait()
        {
            var g = Graph();
            int tested = 0;
            for (int j = 0; j < g.junctions.Length && tested < 10; j++)
            {
                if (g.junctions[j].degree != 4) continue;
                var straight = new List<Lane>();
                foreach (var l in g.lanes) if (l.isConnector && l.junction == j && Straight(l)) straight.Add(l);
                Lane a = straight[0], opposite = null, cross = null;
                foreach (var b in straight)
                {
                    float d = Vector2.Dot(a.DirectionAt(0f), b.DirectionAt(0f));
                    if (d < -0.9f) opposite = b; else if (Mathf.Abs(d) < 0.3f) cross = b;
                }
                if (opposite == null || cross == null) continue;
                var book = new JunctionBook(g);
                Assert.IsTrue(book.TryReserve(j, 1, a.id));
                Assert.IsTrue(book.TryReserve(j, 2, opposite.id), "opposite straight movements pass together");
                Assert.IsFalse(book.TryReserve(j, 3, cross.id), "a crossing movement waits");
                Assert.IsTrue(book.TryReserve(j, 4, a.id), "a follower from the same lane is not blocked here");
                book.Release(j, 1); book.Release(j, 2); book.Release(j, 4);
                Assert.IsTrue(book.TryReserve(j, 3, cross.id), "free again after release");
                tested++;
            }
            Assert.Greater(tested, 3);
        }

        [Test]
        public void ExitClear_NeedsOnlyTheCarsOwnLength()
        {
            Assert.IsTrue(TrafficFlowRules.ExitHasRoom(5.5f, 4.4f));
            Assert.IsFalse(TrafficFlowRules.ExitHasRoom(5.0f, 4.4f));
            Assert.IsTrue(TrafficFlowRules.ExitHasRoom(7f, 5.4f), "a long car needs more, but not 12 m plus its length");
        }

        [Test]
        public void Spawn_NeverInsideAQueue_AndAtLaneSpeed()
        {
            Assert.IsTrue(TrafficFlowRules.SpawnSpeed(11f, 1e9f, 0f, 1e9f, 0f, 200f, out float v)); Assert.AreEqual(11f, v, 0.01f, "free road: lane speed");
            Assert.IsFalse(TrafficFlowRules.SpawnSpeed(11f, 20f, 0f, 1e9f, 0f, 200f, out _), "a standing queue ahead");
            Assert.IsFalse(TrafficFlowRules.SpawnSpeed(11f, 5f, 9f, 1e9f, 0f, 200f, out _), "too close behind another car");
            Assert.IsFalse(TrafficFlowRules.SpawnSpeed(11f, 1e9f, 0f, 12f, 11f, 200f, out _), "a fast car right behind");
            Assert.IsTrue(TrafficFlowRules.SpawnSpeed(11f, 15f, 6f, 1e9f, 0f, 200f, out v)); Assert.AreEqual(6f, v, 0.01f, "a slower car ahead: its speed");
        }

        [Test]
        public void EveryLaneHasANextLane()
        {
            foreach (var l in Graph().lanes) Assert.Greater(l.next.Length, 0, "lane " + l.id);
        }

        [Test]
        public void Signals_RedIsShort_AndAllThirtyOneJunctionsKeepTheirLights()
        {
            var g = Graph(); int n = 0;
            for (int j = 0; j < g.junctions.Length; j++)
            {
                if (!g.junctions[j].signalised) continue;
                n++;
                var c = TrafficManager.CycleFor(g, j);
                for (int phase = 0; phase < 2; phase++)
                {
                    float red = 0f, longest = 0f;
                    for (float t = 0f; t < c.Period * 2f; t += 0.1f) { if (c.ColourFor(phase, t) == SignalColour.Red) red += 0.1f; else red = 0f; longest = Mathf.Max(longest, red); }
                    Assert.LessOrEqual(longest, 17f, $"junction {j} phase {phase}");
                }
            }
            Assert.AreEqual(31, n);
        }

        // ------------------------------------------------------------------ stepped run

        [Test]
        public void SteppedTraffic_NoOverlaps_NoCrookedCars_MostlyMoving([Values(0, 1)] int place)
        {
            var spot = place == 0 ? new Vector2(0f, 40f) : new Vector2(-240f, -240f);
            var graph = AssetDatabase.LoadAssetAtPath<LaneGraphData>("Assets/_Project/Data/World/LaneGraph_Default.asset");
            graph.Prepare();
            var root = new GameObject("sim39");
            var observer = new GameObject("observer39").transform;
            var cars = new List<TrafficCar>();
            try
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" }))
                {
                    var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)), root.transform);
                    go.SetActive(false); cars.Add(go.GetComponent<TrafficCar>());
                }
                var tm = root.AddComponent<TrafficManager>();
                tm.Configure(graph, cars.ToArray(), new SignalHead[0], new Material[4], null, null, null, null, null);
                tm.SimBegin();
                var fleet = Traffic37Tests.Fleet();
                var parked = ParkedCarPlanner.Plan(Net(), Roads(), Layout(), Seed, fleet, TrafficPaint.Palette.Length);
                var prints = parked.ConvertAll(c => { var m = fleet[c.model]; return Footprint.Of(c.pos, c.yaw, m.side, m.ahead, m.width, m.length); }).ToArray();
                var probe = new TrafficProbe(tm, prints);
                observer.position = new Vector3(spot.x, 0.5f, spot.y);
                for (int k = 0; k < 9000; k++)       // 3 simulated minutes
                {
                    int look = k / 1000 % 4;
                    tm.SimStep(0.02f, observer, look == 0 ? Vector2.up : look == 1 ? Vector2.right : look == 2 ? Vector2.down : Vector2.left);
                    if (k % 10 == 0 && k > 500) probe.Sample(0.2f);
                }
                probe.End();
                string what = string.Join("\n", probe.Events);
                Assert.AreEqual(0, probe.OverlapMovingMoving, what);
                Assert.AreEqual(0, probe.OverlapMovingParked, what);
                Assert.AreEqual(0, probe.CrookedEvents, what);
                Assert.AreEqual(0, probe.OffLaneEvents, what);
                Assert.AreEqual(0, tm.StuckRemoved, "no deadlock recovery");
                Assert.GreaterOrEqual(probe.AverageShare, place == 0 ? 0.70f : 0.75f, "share of moving cars");
                Assert.GreaterOrEqual(probe.MinWindowShare, 0.55f, "worst minute");
                Assert.LessOrEqual(probe.LongestNotRed, 25f, "no long stop without a red light");
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(observer.gameObject); }
        }

        // ------------------------------------------------------------------ walking

        static GameObject Person(int slot) => Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Art/Characters/Crowd/Prefabs/Crowd_{slot + 1:00}.prefab"));

        [Test]
        public void Gait_IsMeasuredPerBody_AndAnimatorSpeedStaysNearOne()
        {
            var speeds = new float[CrowdRules.ModelCount];
            for (int i = 0; i < CrowdRules.ModelCount; i++)
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Art/Characters/Crowd/Prefabs/Crowd_{i + 1:00}.prefab").GetComponent<CrowdPerson>();
                speeds[i] = p.ClipSpeed;
                Assert.That(p.ClipSpeed, Is.InRange(1.0f, 1.6f));
                foreach (float u in new[] { 0f, 0.5f, 1f })
                {
                    float v = CrowdRules.WalkSpeedFor(u, p.ClipSpeed);
                    Assert.That(v, Is.InRange(1.099f, 1.401f));
                    Assert.That(v / p.ClipSpeed, Is.InRange(0.849f, 1.201f));
                }
            }
            Assert.Greater(speeds[0] - speeds[10], 0f, "shorter legs never get a longer stride");      // PROMPT_40: the generated feet make the two nearly equal
        }

        static Vector2 _from, _to;

        [Test]
        public void PlantedFeet_BarelySlide_AndLodSwapKeepsThePhase([Values(0, 10)] int slot)
        {
            var path = ScriptableObject.CreateInstance<CrowdPathData>();
            path.points = new[] { new Vector2(0f, 0f), new Vector2(0f, 200f) }; path.outward = new[] { Vector2.right, Vector2.right };
            path.chainStart = new[] { 0 }; path.chainCount = new[] { 2 }; path.chainClosed = new[] { false }; path.Prepare();
            var go = Person(slot);
            try
            {
                var p = go.GetComponent<CrowdPerson>(); p.InitOnce();
                p.Activate(path, 0, 5f, 1, CrowdRules.WalkSpeedFor(0.5f, p.ClipSpeed), 0f, false, -1, -1f, 0f, 0f);
                var anim = p.Animator; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var world = new CrowdWorld { paths = path };
                int frame = 0; const float dt = 1f / 60f;
                void Frame(int lod, float dist) { p.Step(dt, world); p.ApplyLod(lod, dist, frame++, dt); if (anim.enabled) anim.Update(dt); }
                var feet = new[] { anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
                for (int i = 0; i < 90; i++) Frame(0, 10f);
                var pos = new List<Vector3>[] { new List<Vector3>(), new List<Vector3>() };
                for (int i = 0; i < 240; i++) { Frame(0, 10f); for (int f = 0; f < 2; f++) pos[f].Add(feet[f].position); }
                var slide = new List<float>();
                for (int f = 0; f < 2; f++)
                {
                    float low = float.MaxValue; foreach (var q in pos[f]) low = Mathf.Min(low, q.y);
                    for (int i = 0; i + 6 < pos[f].Count; i++)
                    {
                        bool planted = true; for (int k = 0; k <= 6; k++) if (pos[f][i + k].y > low + 0.012f) planted = false;
                        if (planted) { var d = pos[f][i + 6] - pos[f][i]; d.y = 0f; slide.Add(d.magnitude / (6 * dt)); }
                    }
                }
                slide.Sort();
                Assert.Greater(slide.Count, 40);
                Assert.Less(slide[slide.Count / 2], 0.06f, "median speed of the planted foot");
                // swap to the light mesh and the low update rate: the cycle carries on, no jump
                float Phase() => anim.GetCurrentAnimatorStateInfo(0).normalizedTime;
                float before = Phase();
                for (int i = 0; i < 60; i++) Frame(1, 30f);
                Assert.AreEqual(1f / 1.067f * anim.speed, Phase() - before, 0.05f, "LOD1: same phase speed");
                before = Phase();
                for (int i = 0; i < 60; i++) Frame(1, 50f);
                Assert.AreEqual(1f / 1.067f * anim.speed, Phase() - before, 0.08f, "stepped every second frame with the elapsed time");
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(path); }
        }

        [Test]
        public void SidewalkPaths_GoAroundPolesTreesAndPosts()
        {
            var data = CrowdPathBuilder.Build(Net(), Cfg(), Roads(), Layout());
            var obstacles = CrowdPathBuilder.Obstacles(Net(), Roads(), Layout());
            data.Prepare();
            int near = 0; var bad = new List<string>();
            var grid = new Dictionary<Vector2Int, List<(Vector2 p, float r)>>();
            foreach (var o in obstacles) { var k = Vector2Int.FloorToInt(o.p / 8f); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<(Vector2, float)>(); l.Add(o); }
            for (int c = 0; c < data.ChainCount; c++)
                for (float s = 0f; s < data.ChainLength(c); s += 0.5f)
                {
                    data.PointAt(c, s, out var p, out _, out var o);
                    var key = Vector2Int.FloorToInt(p / 8f);
                    for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
                    {
                        if (!grid.TryGetValue(key + new Vector2Int(x, y), out var l)) continue;
                        foreach (var ob in l)
                            foreach (float lat in new[] { CrowdRules.WalkLateralRoad, CrowdRules.WalkLateralWall })
                            {
                                float gap = Vector2.Distance(p + o * lat, ob.p) - ob.r;
                                if (gap < 1.5f) near++;
                                if (gap < CrowdPathBuilder.ObstacleClearance - 0.1f && bad.Count < 10) bad.Add($"chain {c} s {s}: {gap:0.00} m from the obstacle at {ob.p}");
                            }
                    }
                }
            Assert.IsEmpty(bad, string.Join("\n", bad));
            Assert.Greater(near, 500, "the check does run past obstacles");
            Assert.Greater(data.TotalLength, 5000f, "the network is still there");
        }
    }
}
