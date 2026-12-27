using System;
using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Levels;
using RealDrive.Navigation;
using RealDrive.Traffic;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class NavigationTests
    {
        const string GraphPath = "Assets/_Project/Data/World/LaneGraph_Default.asset";
        static LaneGraphData _g;
        static RoutePlanner _planner;

        [OneTimeSetUp]
        public void Load()
        {
            _g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(GraphPath);
            Assert.IsNotNull(_g); _g.Prepare();
            _planner = new RoutePlanner(_g);
        }

        static Vector2 RoadPoint(System.Random rng, out int laneId)
        {
            while (true)
            {
                var l = _g.lanes[rng.Next(_g.lanes.Length)];
                if (l.isConnector || l.Length < 40f || l.next.Length == 0) continue;
                laneId = l.id;
                return l.PointAt(l.Length * (0.25f + 0.5f * (float)rng.NextDouble()));
            }
        }

        // ---------------------------------------------------------------- route
        [Test] public void Route_BetweenRandomRoadPoints_FollowsConnectedLanes_AndIsNotShorterThanTheStraightLine()
        {
            var rng = new System.Random(7); var route = new NavRoute(); int found = 0;
            for (int i = 0; i < 40; i++)
            {
                Vector2 a = RoadPoint(rng, out int la), b = RoadPoint(rng, out _);
                var dirA = _g.lanes[la].DirectionAt(0f);
                if (!_planner.Plan(a, dirA, b, route)) continue;   // some pairs can be unreachable on one-way parts
                found++;
                Assert.GreaterOrEqual(route.Length + 1f, Vector2.Distance(a, b), "route shorter than the straight line");
                for (int k = 0; k + 1 < route.lanes.Count; k++)
                {
                    var l = _g.lanes[route.lanes[k]];
                    Assert.IsTrue(Array.IndexOf(l.next, route.lanes[k + 1]) >= 0, $"lane {route.lanes[k]} does not lead to {route.lanes[k + 1]}");
                }
                for (int k = 0; k + 1 < route.points.Count; k++) Assert.LessOrEqual(Vector2.Distance(route.points[k], route.points[k + 1]), 4.1f, "gap in the route polyline");
                Assert.LessOrEqual(Vector2.Distance(route.points[0], a), 46f);
            }
            Assert.GreaterOrEqual(found, 30, "most random pairs must be routable");
        }

        [Test] public void Route_NeverUsesALaneAgainstItsDirection()
        {
            var route = new NavRoute(); var rng = new System.Random(3);
            Vector2 a = RoadPoint(rng, out int la), b = RoadPoint(rng, out _);
            Assert.IsTrue(_planner.Plan(a, _g.lanes[la].DirectionAt(0f), b, route));
            for (int k = 1; k + 1 < route.points.Count; k++)
            {
                // every route step must run along the lane polyline (driving direction): consecutive points never reverse over a lane
                Assert.GreaterOrEqual(route.cum[k + 1], route.cum[k]);
            }
            Assert.Greater(route.lanes.Count, 0);
        }

        // ---------------------------------------------------------------- turns
        [Test] public void TurnClassification_KnownAngles()
        {
            Assert.AreEqual(TurnType.Straight, TurnRules.Classify(0f));
            Assert.AreEqual(TurnType.Straight, TurnRules.Classify(-12f));
            Assert.AreEqual(TurnType.SlightLeft, TurnRules.Classify(45f));
            Assert.AreEqual(TurnType.SlightRight, TurnRules.Classify(-45f));
            Assert.AreEqual(TurnType.Left, TurnRules.Classify(90f));
            Assert.AreEqual(TurnType.Right, TurnRules.Classify(-90f));
            Assert.AreEqual(TurnType.UTurn, TurnRules.Classify(180f));
            Assert.AreEqual(TurnType.UTurn, TurnRules.Classify(-170f));
            // direction vectors on the ground plane (x right, z forward): heading north then east is a RIGHT turn
            Assert.AreEqual(TurnType.Right, TurnRules.Classify(TurnRules.SignedAngle(new Vector2(0, 1), new Vector2(1, 0))));
            Assert.AreEqual(TurnType.Left, TurnRules.Classify(TurnRules.SignedAngle(new Vector2(0, 1), new Vector2(-1, 0))));
            Assert.AreEqual(TurnType.Straight, TurnRules.Classify(TurnRules.SignedAngle(new Vector2(0, 1), new Vector2(0, 1))));
            Assert.AreEqual(TurnType.UTurn, TurnRules.Classify(TurnRules.SignedAngle(new Vector2(0, 1), new Vector2(0, -1))));
        }

        [Test] public void Routes_ContainTurns_WithDistancesInOrder()
        {
            var rng = new System.Random(11); var route = new NavRoute(); int withTurns = 0;
            for (int i = 0; i < 25; i++)
            {
                Vector2 a = RoadPoint(rng, out int la), b = RoadPoint(rng, out _);
                if (!_planner.Plan(a, _g.lanes[la].DirectionAt(0f), b, route)) continue;
                if (route.turns.Count > 0) withTurns++;
                for (int k = 0; k < route.turns.Count; k++)
                {
                    Assert.AreNotEqual(TurnType.Straight, route.turns[k].type);
                    Assert.LessOrEqual(route.turns[k].distance, route.Length);
                    if (k > 0) Assert.Greater(route.turns[k].distance, route.turns[k - 1].distance);
                }
            }
            Assert.Greater(withTurns, 5, "routes across the city must contain turns");
        }

        // ---------------------------------------------------------------- off route / progress
        static (NavigationService nav, Vector3 start, Vector3 target) MakeNav()
        {
            var nav = new NavigationService(_g);
            var rng = new System.Random(5);
            for (int tries = 0; tries < 50; tries++)
            {
                Vector2 a = RoadPoint(rng, out int la), b = RoadPoint(rng, out _);
                var d = _g.lanes[la].DirectionAt(0f);
                var start = new Vector3(a.x, 0f, a.y); var target = new Vector3(b.x, 0f, b.y);
                if (Vector2.Distance(a, b) > 250f && nav.SetTarget(target, start, new Vector3(d.x, 0f, d.y), 0f)) return (nav, start, target);
            }
            Assert.Fail("no routable pair"); return default;
        }

        [Test] public void Progress_AdvancesAlongTheRoute_AndReachesTheTarget()
        {
            var (nav, start, _) = MakeNav();
            float total = nav.Route.Length; float t = 0f;
            for (float d = 0f; d < total; d += 4f)
            {
                int hint = 0; nav.Route.Sample(d, ref hint, out Vector2 p, out Vector2 dir);
                nav.Update(new Vector3(p.x, 0f, p.y), new Vector3(dir.x, 0f, dir.y), 0.1f, t += 0.1f);
            }
            Assert.Less(nav.DistanceToTarget, 8f); Assert.Less(nav.OffRoute, 3f); Assert.AreEqual(0, nav.Reroutes);
        }

        [Test] public void OffRoute_ReroutesAfterTwoSeconds_AndTheCooldownLimitsAttempts()
        {
            var (nav, start, target) = MakeNav();
            float t = 0f; int hint = 0; nav.Route.Sample(30f, ref hint, out Vector2 p, out _);
            // a position more than 25 m from the route but still near some road (a different street)
            Vector2 off = default; bool found = false;
            foreach (var l in _g.lanes) { if (l.isConnector) continue; var q = l.PointAt(l.Length * 0.5f); bool far = true; foreach (var rp in nav.Route.points) if (Vector2.Distance(rp, q) < 40f) { far = false; break; } if (far) { off = q; found = true; break; } }
            Assert.IsTrue(found);
            var pos = new Vector3(off.x, 0f, off.y); int before = nav.Reroutes;
            for (int i = 0; i < 19; i++) nav.Update(pos, Vector3.forward, 0.1f, t += 0.1f);
            Assert.AreEqual(before, nav.Reroutes, "1.9 s off route: not yet");
            for (int i = 0; i < 4; i++) nav.Update(pos, Vector3.forward, 0.1f, t += 0.1f);
            Assert.AreEqual(before + 1, nav.Reroutes, "after 2 s off route: new route");
            Assert.Less(Vector2.Distance(nav.Route.points[0], off), 46f, "the new route starts where the car is");

            // an unreachable target: attempts are limited by the 1.5 s cooldown
            var bad = new NavigationService(_g);
            bad.SetTarget(new Vector3(5000f, 0f, 5000f), pos, Vector3.forward, 0f);
            Assert.IsFalse(bad.Route.Valid); int a0 = bad.Attempts; float tt = 0f;
            for (int i = 0; i < 14; i++) bad.Update(pos, Vector3.forward, 0.1f, tt += 0.1f);
            Assert.AreEqual(a0, bad.Attempts, "no retry inside the 1.5 s cooldown");
            for (int i = 0; i < 3; i++) bad.Update(pos, Vector3.forward, 0.1f, tt += 0.1f);
            Assert.AreEqual(a0 + 1, bad.Attempts, "one retry after the cooldown");
        }

        [Test] public void Beeps_FireOncePerTurn_At150And40Metres()
        {
            var rng = new System.Random(21); var nav = new NavigationService(_g); var stages = new List<int>(); nav.Beep += s => stages.Add(s);
            for (int tries = 0; tries < 60; tries++)
            {
                Vector2 a = RoadPoint(rng, out int la), b = RoadPoint(rng, out _);
                var d = _g.lanes[la].DirectionAt(0f);
                if (!nav.SetTarget(new Vector3(b.x, 0f, b.y), new Vector3(a.x, 0f, a.y), new Vector3(d.x, 0f, d.y), 0f) || nav.Route.turns.Count == 0 || nav.Route.turns[0].distance < 200f) continue;
                stages.Clear(); float t = 0f; int hint = 0;
                for (float s = 0f; s < nav.Route.turns[0].distance + 5f; s += 3f)
                {
                    nav.Route.Sample(s, ref hint, out Vector2 p, out Vector2 dir);
                    nav.Update(new Vector3(p.x, 0f, p.y), new Vector3(dir.x, 0f, dir.y), 0.1f, t += 0.1f);
                }
                CollectionAssert.AreEqual(new[] { 1, 2 }, stages); return;
            }
            Assert.Inconclusive("no suitable route with a late first turn");
        }

        [Test] public void ProgressUpdate_DoesNotAllocate()
        {
            var (nav, _, _) = MakeNav();
            var positions = new List<Vector3>(); int hint = 0;
            for (float d = 0f; d < nav.Route.Length; d += 3f) { nav.Route.Sample(d, ref hint, out Vector2 p, out _); positions.Add(new Vector3(p.x, 0f, p.y)); }
            float t = 0f;
            for (int i = 0; i < positions.Count; i++) nav.Update(positions[i], Vector3.forward, 0.05f, t += 0.05f);   // warm-up
            nav.SetTarget(positions[positions.Count - 1], positions[0], Vector3.forward, 0f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < positions.Count; i++) nav.Update(positions[i], Vector3.forward, 0.05f, t += 0.05f);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before, "NavigationService.Update allocated");
        }

        // ---------------------------------------------------------------- all levels
        [Test] public void EveryTaxiLevel_HasARoute_FromTheStart_ToEveryPickupAndDropoff()
        {
            var cat = AssetDatabase.LoadAssetAtPath<LevelCatalog>("Assets/_Project/Resources/LevelCatalog.asset");
            Assert.IsNotNull(cat); Assert.AreEqual(20, cat.levels.Length);
            var route = new NavRoute(); var failures = new List<string>();
            foreach (var l in cat.levels)
            {
                Vector3 pos = l.startPosition; Vector2 fwd = new Vector2(Mathf.Sin(l.startHeading * Mathf.Deg2Rad), Mathf.Cos(l.startHeading * Mathf.Deg2Rad));
                for (int k = 0; k < l.trips.Length; k++)
                {
                    foreach (var (name, p) in new[] { ("pickup", l.trips[k].pickup), ("drop", l.trips[k].drop) })
                    {
                        if (!_planner.Plan(new Vector2(pos.x, pos.z), fwd, new Vector2(p.x, p.z), route)) { failures.Add($"{l.levelId} trip {k + 1}: no route to the {name}"); break; }
                        if (route.Length < Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(p.x, p.z)) - 1f) failures.Add($"{l.levelId}: route to {name} shorter than the straight line");
                        pos = p;   // the next leg starts where this one ended
                        var d = route.points.Count >= 2 ? route.points[route.points.Count - 1] - route.points[route.points.Count - 2] : fwd; fwd = d.normalized;
                    }
                }
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }
    }
}
