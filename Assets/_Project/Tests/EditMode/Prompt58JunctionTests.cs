using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_58 step 6: who goes first at a junction, cars among themselves and with the player. The real city, stepped without play mode.</summary>
    public sealed class Prompt58JunctionTests
    {
        LaneGraphData _g;

        [OneTimeSetUp] public void Open()
        {
            EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); WorldRules.Active = Object.FindAnyObjectByType<CityWorld>();
            _g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityTraffic58.GraphPath); _g.Prepare();
        }
        [OneTimeTearDown] public void Close() { WorldRules.Active = null; CityLevel.Set(1f); EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }

        TrafficManager Manager() { MegaCityTraffic58.Simulate(new Vector2(-885f, 120f), Vector2.up, 0.04f, 0f, 0f, out var tm); return tm; }
        IEnumerable<Lane> Ways() => _g.lanes.Where(l => l.isConnector && l.junction >= 0 && _g.junctions[l.junction].degree >= 3);

        [Test] public void SignalCycle_InGreenAgreesWithTheColour_AndAdvancingEndsTheGreen()
        {
            var c = new SignalCycle(14f, 2.5f, 1.5f, 3f, 9f);
            for (float t = 0f; t < 90f; t += 0.37f) for (int phase = 0; phase < 2; phase++)
            {
                bool green = c.InGreen(phase, t, out float since, out float left); Assert.AreEqual(c.ColourFor(phase, t) == SignalColour.Green, green, $"phase {phase} at {t}");
                if (!green) continue; Assert.AreEqual(phase == 0 ? 14f : 9f, since + left, 0.01f);
                if (left > 0.1f) { var a = c.Advanced(left); Assert.AreEqual(SignalColour.Yellow, a.ColourFor(phase, t + 0.01f), "the green ends through its normal yellow"); Assert.AreEqual(SignalColour.Red, a.ColourFor(1 - phase, t + 0.01f)); Assert.AreEqual(SignalColour.Green, a.ColourFor(1 - phase, t + 4.1f)); }
            }
        }

        [Test] public void Book_ACrossingWayIsFree_OnlyWhenTheHolderIsPastTheMeeting()
        {
            var a = Ways().First(l => l.crosses != null && l.crosses.Length > 0); int b = a.crosses[0]; bool past = false; var book = new JunctionBook(_g) { Cleared = (h, held, mine) => { Assert.AreEqual(1, h); Assert.AreEqual(a.id, held); Assert.AreEqual(b, mine); return past; } };
            Assert.IsTrue(book.TryReserve(a.junction, 1, a.id)); Assert.IsFalse(book.TryReserve(a.junction, 2, b)); past = true; Assert.IsTrue(book.TryReserve(a.junction, 2, b));
        }

        [Test] public void PlayerInsideAJunction_HoldsTheWaysThatCrossHis_AndNoOthers()
        {
            var tm = Manager();
            try
            {
                int tested = 0;
                foreach (var way in Ways().Where(l => l.crosses != null && l.crosses.Length > 0 && l.Length > 8f))
                {
                    float s = way.Length * 0.5f; tm.FindPlayerWays(way.PointAt(s), way.HeightAt(s), way.DirectionAt(s), 0f); if (tm.PlayerJunction != way.junction) continue;      // (two junctions close together)
                    foreach (int c in way.crosses) Assert.IsTrue(tm.PlayerHolds(way.junction, c), $"way {c} crosses {way.id}"); tested++;
                    tm.FindPlayerWays(way.PointAt(s), way.HeightAt(s) + 8f, way.DirectionAt(s), 0f); Assert.IsFalse(way.crosses.Any(c => tm.PlayerHolds(way.junction, c)), "on the flyover above he holds nothing");
                    tm.FindPlayerWays(way.PointAt(s), way.HeightAt(s), way.DirectionAt(s), 60f); Assert.IsFalse(way.crosses.Any(c => tm.PlayerHolds(way.junction, c)), "parked in the middle he does not stop the city for ever");
                }
                Assert.Greater(tested, 60);
            }
            finally { MegaCityTraffic58.EndSimulation(tm); }
        }

        [Test] public void PlayerWaitingWithoutLights_GetsHisTurn_ForEightSeconds()
        {
            var tm = Manager();
            try
            {
                int tested = 0;
                foreach (var road in _g.lanes.Where(l => !l.isConnector && l.junction >= 0 && _g.junctions[l.junction].degree >= 3 && !_g.junctions[l.junction].signalised && l.Length > 20f))
                {
                    var crossing = road.next.SelectMany(n => _g.lanes[n].crosses ?? new int[0]).Where(c => _g.lanes[c].from != road.id).Distinct().ToArray(); if (crossing.Length == 0) continue;
                    float s = road.Length - 4f; void At(float stood) => tm.FindPlayerWays(road.PointAt(s), road.HeightAt(s), road.DirectionAt(s), stood);
                    At(5f); if (tm.PlayerJunction != road.junction) continue; foreach (int c in crossing) Assert.IsTrue(tm.PlayerHolds(road.junction, c), $"way {c} waits for the player on road {road.id}"); tested++;
                    At(12f); Assert.AreEqual(-1, tm.PlayerJunction, "his turn is over after eight seconds");
                }
                Assert.Greater(tested, 30);
            }
            finally { MegaCityTraffic58.EndSimulation(tm); }
        }

        [Test] public void QueueAtTheRampJunction_KeepsMoving()
        {
            float longest = 0f, sum = 0f; int cars = 0, node = -1; float next = 0f; var stand = new Dictionary<int, float>(); TrafficManager sim = null;
            var probe = MegaCityTraffic58.Simulate(new Vector2(-855f, 90f), new Vector2(-1f, 1f), 120f, 0.8f, 0f, out var tm, t =>
            {
                if (sim == null) { sim = TrafficManager.Instance; var js = sim.Graph.junctions; node = Enumerable.Range(0, js.Length).Where(i => js[i].degree >= 3 && !js[i].signalised).OrderBy(i => (js[i].position - new Vector2(-885f, 120f)).sqrMagnitude).First(); }
                if (t < next) return; next = t + 0.2f;
                for (int i = 0; i < sim.PoolSize; i++)
                {
                    var c = sim.PoolCar(i); bool here = c != null && c.gameObject.activeInHierarchy && c.lane >= 0 && !sim.Graph.lanes[c.lane].isConnector && sim.Graph.lanes[c.lane].junction == node; stand.TryGetValue(i, out float s);
                    if (here) { stand[i] = s = s + (c.v < 0.5f ? 0.2f : 0f); longest = Mathf.Max(longest, s); } else if (stand.Remove(i)) { sum += s; cars++; }
                }
            });
            try { Assert.Greater(cars, 10); Assert.Less(longest, 60f, "nobody stands there for ever (97 s before)"); Assert.Less(sum / cars, 12f, "mean standing time (18.6 s before)"); Assert.AreEqual(0, probe.OverlapMovingMoving, string.Join("\n", probe.Events)); }
            finally { MegaCityTraffic58.EndSimulation(tm); }
        }

        [Test] public void OnlyTheShortLevels1And3_HaveLessTrafficThanUsual()
        {
            foreach (var l in LevelCatalog.Load().levels) Assert.AreEqual(l.levelId == "level_01" || l.levelId == "level_03" ? 0.6f : 1f, l.trafficShare, 0.001f, l.levelId);
        }
    }
}
