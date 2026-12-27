using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Tests
{
    public class TrafficTests
    {
        static LaneGraphData _graph;
        static RoadNetworkData _net;

        static LaneGraphData Graph()
        {
            if (_graph == null)
            {
                _net = RoadNetworkFactory.CreateDefault(7);
                _graph = LaneGraphBuilder.Build(_net, ScriptableObject.CreateInstance<MapSettings>());
            }
            return _graph;
        }

        // ---------------------------------------------------------------- lane graph

        [Test]
        public void LaneGraph_HasTwoLanesPerRoad_AndConnectors()
        {
            var g = Graph();
            Assert.AreEqual(_net.segments.Count * 2, g.RoadLaneCount());
            Assert.Greater(g.lanes.Length, g.RoadLaneCount() * 2);
            foreach (var l in g.lanes) Assert.Greater(l.points.Length, 1);
        }

        [Test]
        public void LaneGraph_IsStronglyConnected_EveryLaneReachesEveryRoadLane()
        {
            var g = Graph();
            int roadLanes = g.RoadLaneCount();
            for (int i = 0; i < g.lanes.Length; i += 7)
            {
                var reach = g.Reachable(i);
                int road = 0; foreach (int id in reach) if (!g.lanes[id].isConnector) road++;
                Assert.AreEqual(roadLanes, road, $"lane {i} cannot reach every road lane");
            }
        }

        [Test]
        public void Connectors_JoinTheEndOfOneLaneToTheStartOfTheNext()
        {
            var g = Graph();
            foreach (var l in g.lanes)
            {
                if (l.isConnector)
                {
                    Assert.AreEqual(1, l.next.Length);
                    var to = g.lanes[l.next[0]];
                    Assert.Less(Vector2.Distance(l.points[l.points.Length - 1], to.points[0]), 0.05f);
                    Assert.IsFalse(to.isConnector);
                }
                else
                    foreach (int n in l.next)
                    {
                        Assert.IsTrue(g.lanes[n].isConnector);
                        Assert.Less(Vector2.Distance(l.points[l.points.Length - 1], g.lanes[n].points[0]), 0.05f);
                    }
            }
        }

        [Test]
        public void Lanes_AreOnTheRightHandSideOfTheirRoad()
        {
            var g = Graph();
            int checkedLanes = 0;
            foreach (var l in g.lanes)
            {
                if (l.isConnector) continue;
                var line = _net.Centerline(l.segment, 3f);
                Vector2 p = l.points[l.points.Length / 2], d = (l.points[l.points.Length / 2 + 1] - l.points[l.points.Length / 2]).normalized;
                float dist = line.DistanceTo(p, out Vector2 roadDir);
                Assert.AreEqual(_net.LaneOffset(_net.segments[l.segment].kind), dist, 0.6f);
                // vector from the centre line to the lane must be to the right of the driving direction
                Vector2 toLane = p - line.PointAt(NearestS(line, p));
                float cross = d.x * toLane.y - d.y * toLane.x;
                Assert.Less(cross, 0f, "lane is on the left of its driving direction");
                checkedLanes++;
            }
            Assert.Greater(checkedLanes, 100);
        }

        static float NearestS(Polyline2D line, Vector2 p)
        {
            float best = float.MaxValue, bs = 0f;
            for (float s = 0f; s <= line.Length; s += 1f) { float d = (line.PointAt(s) - p).sqrMagnitude; if (d < best) { best = d; bs = s; } }
            return bs;
        }

        [Test]
        public void BigJunctions_AreSignalised_AndDeadEndHasAUTurn()
        {
            var g = Graph();
            int signalised = 0;
            for (int i = 0; i < g.junctions.Length; i++) if (g.junctions[i].signalised) { signalised++; Assert.GreaterOrEqual(g.junctions[i].degree, 4); }
            Assert.Greater(signalised, 8);
            int cul = -1; for (int i = 0; i < _net.nodes.Count; i++) if (_net.nodes[i].culDeSac) cul = i;
            int uTurns = 0;
            foreach (var l in g.lanes) if (l.isConnector && l.junction == cul) uTurns++;
            Assert.AreEqual(1, uTurns);
        }

        [Test]
        public void TightCurves_LimitSpeed()
        {
            var g = Graph();
            float slowest = float.MaxValue;
            foreach (var l in g.lanes) { if (!l.isConnector) continue; foreach (float v in l.maxSpeed) slowest = Mathf.Min(slowest, v); }
            Assert.Less(slowest, 8f);
            foreach (var l in g.lanes) if (!l.isConnector && l.speedLimit == 11f) { Assert.Greater(l.MaxSpeedAhead(0f, 5f), 0.5f); break; }
        }

        [Test]
        public void LaneGraph_IsDeterministic()
        {
            var a = LaneGraphBuilder.Build(RoadNetworkFactory.CreateDefault(7), ScriptableObject.CreateInstance<MapSettings>());
            Assert.AreEqual(a.ContentHash(), Graph().ContentHash());
        }

        // ---------------------------------------------------------------- following distance and speed

        [Test]
        public void Idm_AcceleratesOnFreeRoad_AndStopsBeforeAStandingCar()
        {
            Assert.Greater(TrafficMath.FollowAcceleration(0f, 14f, 1e9f, 0f), 1.5f);
            Assert.AreEqual(0f, TrafficMath.FollowAcceleration(14f, 14f, 1e9f, 0f), 0.05f);
            float v = 14f, pos = 0f, obstacle = 120f; float minGap = float.MaxValue;
            for (int i = 0; i < 4000; i++)
            {
                float a = TrafficMath.FollowAcceleration(v, 14f, obstacle - pos, 0f);
                v = Mathf.Max(0f, v + a * 0.02f); pos += v * 0.02f;
                minGap = Mathf.Min(minGap, obstacle - pos);
            }
            Assert.Greater(minGap, 0.5f, "never touches the obstacle");
            Assert.Less(v, 0.05f);
            Assert.Less(obstacle - pos, 6f, "stops reasonably close");
        }

        [Test]
        public void Idm_WithEightMetreStandstillGap_StopsAboutEightMetresBehindACar()
        {
            float v = 12f, pos = 0f, obstacle = 150f;
            for (int i = 0; i < 6000; i++)
            {
                float a = TrafficMath.FollowAcceleration(v, 14f, obstacle - pos, 0f, 2.2f, 2.8f, 8f, 1.4f);
                v = Mathf.Max(0f, v + a * 0.02f); pos += v * 0.02f;
            }
            float gap = obstacle - pos;
            Assert.Less(v, 0.05f);
            Assert.That(gap, Is.InRange(6f, 11f), "standstill gap about 8 m");
        }

        [Test]
        public void Idm_FollowsSlowerLeaderAtASafeGap()
        {
            float v = 14f, pos = 0f, lead = 60f; const float leadV = 6f; float minGap = float.MaxValue;
            for (int i = 0; i < 5000; i++)
            {
                lead += leadV * 0.02f;
                float a = TrafficMath.FollowAcceleration(v, 14f, lead - pos, leadV);
                v = Mathf.Max(0f, v + a * 0.02f); pos += v * 0.02f;
                if (i > 1000) minGap = Mathf.Min(minGap, lead - pos);
            }
            Assert.AreEqual(leadV, v, 0.4f);
            Assert.Greater(minGap, 2f);
        }

        [Test]
        public void YellowLight_RunIfCannotStop()
        {
            Assert.IsTrue(TrafficMath.ShouldRunYellow(14f, 5f));
            Assert.IsFalse(TrafficMath.ShouldRunYellow(8f, 40f));
        }

        // ---------------------------------------------------------------- traffic light cycle

        [Test]
        public void SignalCycle_NeverShowsGreenBothWays_AndYellowPrecedesRed()
        {
            var c = new SignalCycle(14f, 2.5f, 1.5f, 3f);
            Assert.AreEqual(2f * (14f + 2.5f + 1.5f), c.Period, 1e-4f);
            bool seenG0 = false, seenG1 = false, seenY0 = false;
            SignalColour prev0 = c.ColourFor(0, 0f);
            for (float t = 0f; t < c.Period * 2f; t += 0.1f)
            {
                var a = c.ColourFor(0, t); var b = c.ColourFor(1, t);
                Assert.IsFalse(a == SignalColour.Green && b != SignalColour.Red, "cross traffic not red while phase 0 is green");
                Assert.IsFalse(b == SignalColour.Green && a != SignalColour.Red);
                if (a == SignalColour.Green) seenG0 = true; if (b == SignalColour.Green) seenG1 = true; if (a == SignalColour.Yellow) seenY0 = true;
                if (prev0 == SignalColour.Green && a == SignalColour.Red) Assert.Fail("green went straight to red");
                prev0 = a;
            }
            Assert.IsTrue(seenG0 && seenG1 && seenY0);
        }

        [Test]
        public void SignalCycle_GreenShareIsFair()
        {
            var c = new SignalCycle(14f, 2.5f, 1.5f, 0f);
            int g0 = 0, g1 = 0;
            for (float t = 0f; t < c.Period; t += 0.05f) { if (c.ColourFor(0, t) == SignalColour.Green) g0++; if (c.ColourFor(1, t) == SignalColour.Green) g1++; }
            Assert.AreEqual(g0, g1, 3);
        }

        // ---------------------------------------------------------------- spawn selection

        [Test]
        public void SpawnSpot_RejectsInViewTooCloseTooFarAndOverlapping()
        {
            var p = TrafficSpawnPlanner.Params.Default;
            var others = new[] { new Vector2(0f, -150f) };
            Vector2 player = Vector2.zero, cam = new Vector2(0f, -8f), fwd = Vector2.up;
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(new Vector2(0f, 120f), player, cam, fwd, others, 1, p), "in front of the camera");
            Assert.IsTrue(TrafficSpawnPlanner.IsValidSpot(new Vector2(0f, -120f), player, cam, fwd, others, 0, p), "behind the camera is fine");
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(new Vector2(0f, -150f), player, cam, fwd, others, 1, p) , "overlaps another car (or too far)");
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(new Vector2(0f, -20f), player, cam, fwd, others, 0, p), "too close to the player");
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(new Vector2(-400f, 0f), player, cam, fwd, others, 0, p), "too far");
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(new Vector2(0f, -145f), player, cam, fwd, new[] { new Vector2(5f, -140f) }, 1, p), "within 14 m of another car");
        }

        [Test]
        public void SpawnPick_ReturnsRoadLaneSpotsThatPassTheChecks_Deterministically()
        {
            var g = Graph();
            var prm = TrafficSpawnPlanner.Params.Default;
            Vector2 player = new Vector2(0f, 0f), cam = new Vector2(0f, -8f), fwd = Vector2.up;
            var others = new Vector2[0];
            var rng1 = new System.Random(5); var rng2 = new System.Random(5);
            int found = 0;
            for (int i = 0; i < 30; i++)
            {
                bool a = TrafficSpawnPlanner.TryPick(g, rng1, player, cam, fwd, others, 0, prm, out int l1, out float s1);
                bool b = TrafficSpawnPlanner.TryPick(g, rng2, player, cam, fwd, others, 0, prm, out int l2, out float s2);
                Assert.AreEqual(a, b); if (!a) continue;
                Assert.AreEqual(l1, l2); Assert.AreEqual(s1, s2);
                Assert.IsFalse(g.lanes[l1].isConnector);
                var pt = g.lanes[l1].PointAt(s1);
                Assert.IsTrue(TrafficSpawnPlanner.IsValidSpot(pt, player, cam, fwd, others, 0, prm));
                found++;
            }
            Assert.Greater(found, 10);
        }

        [Test]
        public void SpawnPick_AvoidsExistingCars()
        {
            var g = Graph();
            var prm = TrafficSpawnPlanner.Params.Default;
            var rng = new System.Random(9);
            var others = new List<Vector2>();
            for (int i = 0; i < 25; i++)
            {
                if (!TrafficSpawnPlanner.TryPick(g, rng, Vector2.zero, new Vector2(0f, -8f), Vector2.up, others.ToArray(), others.Count, prm, out int l, out float s)) continue;
                var pt = g.lanes[l].PointAt(s);
                foreach (var o in others) Assert.GreaterOrEqual(Vector2.Distance(pt, o), prm.minCarGap);
                others.Add(pt);
            }
            Assert.Greater(others.Count, 5);
        }
    }
}
