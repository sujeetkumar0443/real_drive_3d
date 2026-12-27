using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Traffic;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class LevelTests
    {
        readonly List<Object> _made = new List<Object>();
        string _dir;
        MoodSettings _s;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_level_tests_" + System.Guid.NewGuid().ToString("N"));
            _s = ScriptableObject.CreateInstance<MoodSettings>(); _made.Add(_s);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        LevelDefinition Def(int trips, string id = "t1", string requires = "")
        {
            var d = ScriptableObject.CreateInstance<LevelDefinition>(); _made.Add(d);
            d.levelId = id; d.unlockRequiresLevelId = requires; d.coinsPerStar = 50; d.moodBonus = 10;
            d.trips = new TripDefinition[trips];
            for (int i = 0; i < trips; i++)
                d.trips[i] = new TripDefinition { pickup = new Vector3(0f, 0f, 100f + i * 1000f), drop = new Vector3(0f, 0f, 600f + i * 1000f), timeLimit = 100f, routeLength = 600f };
            return d;
        }

        static JobContext At(Vector3 p, float speed = 0f) => new JobContext { position = p, speedKmh = speed };
        static void Run(TaxiJob j, float seconds, JobContext c, float t0 = 0f, float dt = 0.1f) { for (float t = 0f; t < seconds && !j.Ended; t += dt) j.Tick(dt, c, false, t0 + t); }

        // ---------------------------------------------------------------- mood
        [Test] public void Mood_CrashDrops_ScaleWithStrength_AndOneCrashCountsOnce()
        {
            var m = new PassengerMood(_s);
            m.OnImpact(0.01f, 0f); Assert.AreEqual(100f, m.Value, "too weak to count");
            m.OnImpact(0.2f, 1f); Assert.AreEqual(97f, m.Value, 0.01f, "light = 3%");
            m.OnImpact(0.9f, 1.4f); Assert.AreEqual(97f, m.Value, 0.01f, "same crash (within 1 s)");
            m.OnImpact(0.4f, 3f); Assert.AreEqual(89f, m.Value, 0.01f, "medium = 8%");
            m.OnImpact(0.9f, 5f); Assert.AreEqual(74f, m.Value, 0.01f, "hard = 15%");
            Assert.AreEqual(3, m.Crashes);
            m.OnImpact(0.9f, 5.5f); m.OnImpact(0.9f, 6.2f); m.OnImpact(0.9f, 6.9f); Assert.AreEqual(74f, m.Value, 0.01f, "a long scrape stays one crash");
        }

        [Test] public void Mood_Pedestrian_OffRoad_AndHardBraking()
        {
            var m = new PassengerMood(_s);
            m.OnPedestrianHit(); Assert.AreEqual(90f, m.Value, 0.01f);
            float t = 0f;
            for (int i = 0; i < 21; i++) { m.Tick(0.1f, 10f, true, t); t += 0.1f; }   // 2.1 s off road
            Assert.AreEqual(88f, m.Value, 0.01f, "1% per second off road");
            for (int i = 0; i < 20; i++) { m.Tick(0.1f, 10f, false, t); t += 0.1f; }
            Assert.AreEqual(88f, m.Value, 0.01f, "nothing on the road");

            var b = new PassengerMood(_s);
            b.Tick(0.1f, 20f, false, 0f);               // 72 km/h
            b.Tick(0.1f, 20f - 0.8f, false, 0.1f);      // 8 m/s2: not hard enough
            Assert.AreEqual(100f, b.Value, 0.01f);
            b.Tick(0.1f, 20f - 0.8f - 1.0f, false, 0.2f); // 10 m/s2 above 40 km/h
            Assert.AreEqual(98f, b.Value, 0.01f, "hard braking = 2%");
            b.Tick(0.1f, 20f - 0.8f - 2.0f, false, 0.3f); Assert.AreEqual(98f, b.Value, 0.01f, "2 s cooldown");
            b.Tick(0.1f, 14f, false, 2.5f); b.Tick(0.1f, 12.5f, false, 2.6f); Assert.AreEqual(96f, b.Value, 0.01f, "next event after the cooldown");

            var slow = new PassengerMood(_s);
            slow.Tick(0.1f, 8f, false, 0f); slow.Tick(0.1f, 0f, false, 0.1f);   // 29 -> 0 km/h hard stop, but below 40 km/h
            Assert.AreEqual(100f, slow.Value, 0.01f, "no penalty below 40 km/h");
        }

        [Test] public void Mood_NeverRises_FloorsAtZero_AndReportsDrops()
        {
            var m = new PassengerMood(_s); int drops = 0; float last = 0f;
            m.Dropped += (a, c) => { drops++; last = a; };
            m.DropBy(8f); Assert.AreEqual(1, drops); Assert.AreEqual(8f, last, 0.01f);
            m.Tick(1f, 0f, false, 0f); Assert.AreEqual(92f, m.Value, 0.01f, "does not recover");
            m.DropBy(500f); Assert.AreEqual(0f, m.Value); Assert.IsTrue(m.Depleted); Assert.AreEqual(92f, last, 0.01f, "reports only what was really lost");
            m.DropBy(5f); Assert.AreEqual(0f, m.Value); Assert.AreEqual(2, drops, "no drops below 0");
            m.Reset(); Assert.AreEqual(100f, m.Value);
        }

        // ---------------------------------------------------------------- stars / coins / progress
        [Test] public void Stars_Thresholds_AndMultiPassengerAverage()
        {
            LevelResult R(bool ok, float mood, float time) => new LevelResult { success = ok, averageMood = mood, totalTime = time, totalLimit = 100f };
            Assert.AreEqual(0, StarRules.Calculate(_s, R(false, 90f, 10f)));
            Assert.AreEqual(1, StarRules.Calculate(_s, R(true, 20f, 50f)));
            Assert.AreEqual(1, StarRules.Calculate(_s, R(true, 49.9f, 50f)));
            Assert.AreEqual(2, StarRules.Calculate(_s, R(true, 50f, 95f)));
            Assert.AreEqual(2, StarRules.Calculate(_s, R(true, 95f, 71f)), "good mood but slower than 70% of the limit");
            Assert.AreEqual(3, StarRules.Calculate(_s, R(true, 80f, 70f)));
            Assert.AreEqual(2, StarRules.Calculate(_s, R(true, 79f, 40f)));
            // average over passengers: 100, 70, 40 -> 70 -> two stars even though the first was perfect
            float avg = (100f + 70f + 40f) / 3f; Assert.AreEqual(70f, avg, 0.001f);
            Assert.AreEqual(2, StarRules.Calculate(_s, R(true, avg, 60f)));
        }

        [Test] public void Coins_BaseTimesStars_PlusMoodBonus()
        {
            var d = Def(1);
            Assert.AreEqual(0, StarRules.Coins(d, 0, 90f));
            Assert.AreEqual(50 * 3 + 9 * 10, StarRules.Coins(d, 3, 99f));
            Assert.AreEqual(50 * 1 + 2 * 10, StarRules.Coins(d, 1, 25f));
        }

        [Test] public void UnlockChain_AndCoinsNotFarmed_AndSaveLoadRoundTrip()
        {
            var save = new SaveService(_dir); var p = new ProgressStore(save);
            var l1 = Def(1, "l1"); var l2 = Def(1, "l2", "l1"); var l3 = Def(1, "l3", "l2");
            Assert.IsTrue(p.IsUnlocked(l1)); Assert.IsFalse(p.IsUnlocked(l2)); Assert.IsFalse(p.IsUnlocked(l3));
            var res = new LevelResult { success = true, averageMood = 60f, totalTime = 80f, totalLimit = 100f };
            int paid = p.Record(l1, _s, res, out int stars, out int full);
            Assert.AreEqual(2, stars); Assert.AreEqual(100 + 60, full); Assert.AreEqual(160, paid);
            Assert.IsTrue(p.IsUnlocked(l2)); Assert.IsFalse(p.IsUnlocked(l3));
            Assert.AreEqual(0, p.Record(l1, _s, res, out _, out _), "the same result again pays nothing");
            var better = new LevelResult { success = true, averageMood = 90f, totalTime = 50f, totalLimit = 100f };
            Assert.AreEqual(150 + 90 - 160, p.Record(l1, _s, better, out int s2, out _), "a replay pays only the improvement"); Assert.AreEqual(3, s2);
            var fail = new LevelResult { success = false, averageMood = 0f, totalTime = 100f, totalLimit = 100f };
            Assert.AreEqual(0, p.Record(l2, _s, fail, out int s3, out _)); Assert.AreEqual(0, s3); Assert.IsFalse(p.IsUnlocked(l3), "a failed level does not unlock");

            var again = new ProgressStore(new SaveService(_dir));   // a new process reading the same file
            Assert.AreEqual(p.Coins, again.Coins); Assert.AreEqual(3, again.GetStars("l1")); Assert.AreEqual(50f, again.GetBestTime("l1"), 0.001f);
            Assert.IsTrue(again.IsUnlocked(l2));
            again.Reset(); Assert.AreEqual(0, new ProgressStore(new SaveService(_dir)).Coins);
        }

        // ---------------------------------------------------------------- flow
        [Test] public void Pickup_NeedsAStopInsideTheZone_ThenBoards_ThenRides()
        {
            var d = Def(1); var j = new TaxiJob(d, _s); var pu = d.trips[0].pickup;
            Run(j, 3f, At(pu, 20f)); Assert.AreEqual(JobPhase.ToPickup, j.Phase, "driving through the zone does not pick up");
            Run(j, 3f, At(pu + new Vector3(30f, 0f, 0f), 0f)); Assert.AreEqual(JobPhase.ToPickup, j.Phase, "stopped outside the zone");
            Run(j, 0.8f, At(pu, 2f)); Assert.AreEqual(JobPhase.ToPickup, j.Phase, "needs a full second");
            Run(j, 0.5f, At(pu, 2f)); Assert.AreEqual(JobPhase.Boarding, j.Phase);
            Run(j, 2.0f, At(pu, 0f), 10f); Assert.AreEqual(JobPhase.Boarding, j.Phase, "boarding takes 2.5 s (PROMPT_36; was 1.5 s)");
            Run(j, 0.8f, At(pu, 0f), 12f); Assert.AreEqual(JobPhase.Riding, j.Phase);
            Assert.IsTrue(j.TryGetTarget(out var tgt, out bool isPickup)); Assert.IsFalse(isPickup); Assert.AreEqual(d.trips[0].drop, tgt);
        }

        [Test] public void Dropoff_CompletesTheTrip_AndMultiPassengerLevelsContinue()
        {
            var d = Def(2); var j = new TaxiJob(d, _s);
            Run(j, 5f, At(d.trips[0].pickup, 0f)); Run(j, 3f, At(d.trips[0].pickup, 0f), 5f);
            Assert.AreEqual(JobPhase.Riding, j.Phase);
            j.Mood.DropBy(20f);
            Run(j, 3f, At(d.trips[0].drop, 10f)); Assert.AreEqual(JobPhase.Riding, j.Phase, "must stop at the drop-off");
            Run(j, 1.5f, At(d.trips[0].drop, 1f)); Assert.AreEqual(JobPhase.ToPickup, j.Phase); Assert.AreEqual(1, j.TripIndex);
            Assert.IsFalse(j.Ended); Assert.AreEqual(80f, j.AverageMood, 0.01f);
            Run(j, 5f, At(d.trips[1].pickup, 0f)); Run(j, 3f, At(d.trips[1].pickup, 0f), 5f);
            Assert.AreEqual(100f, j.Mood.Value, 0.01f, "mood resets for the new passenger");
            Run(j, 1.5f, At(d.trips[1].drop, 0f));
            Assert.AreEqual(JobPhase.Finished, j.Phase); Assert.IsTrue(j.Succeeded); Assert.AreEqual(90f, j.AverageMood, 0.01f, "(80 + 100) / 2");
        }

        [Test] public void TimeOut_Fails_AndMoodZero_Fails_AndMoodIsInactiveBeforeBoarding()
        {
            var d = Def(1); var j = new TaxiJob(d, _s);
            j.Mood.OnImpact(0.9f, 0f); Assert.AreEqual(85f, j.Mood.Value, 0.01f);   // (direct call; the manager only forwards impacts while riding)
            Run(j, 99f, At(Vector3.zero, 0f)); Assert.AreEqual(JobPhase.ToPickup, j.Phase);
            Run(j, 2f, At(Vector3.zero, 0f), 99f); Assert.AreEqual(JobPhase.Failed, j.Phase); Assert.AreEqual(FailReason.TimeOut, j.Failure);

            var j2 = new TaxiJob(d, _s);
            Run(j2, 5f, At(d.trips[0].pickup, 0f)); Run(j2, 3f, At(d.trips[0].pickup, 0f), 5f); Assert.AreEqual(JobPhase.Riding, j2.Phase);
            j2.Mood.DropBy(100f); j2.Tick(0.1f, At(Vector3.zero, 30f), false, 20f);
            Assert.AreEqual(JobPhase.Failed, j2.Phase); Assert.AreEqual(FailReason.MoodZero, j2.Failure);

            var j3 = new TaxiJob(d, _s);
            Run(j3, 5f, At(d.trips[0].pickup, 0f)); Run(j3, 3f, At(d.trips[0].pickup, 0f), 5f);
            for (int i = 0; i < 1200 && !j3.Ended; i++) j3.Tick(0.1f, At(new Vector3(500f, 0f, 0f), 30f), true, 20f + i * 0.1f);   // off road at speed
            Assert.IsTrue(j3.Ended); Assert.Less(j3.Mood.Value, 100f);
        }

        [Test] public void TripLimit_IsPerTrip_AndResetsAfterADropoff()
        {
            var d = Def(2); var j = new TaxiJob(d, _s);
            Run(j, 60f, At(d.trips[0].pickup, 0f)); Run(j, 3f, At(d.trips[0].pickup, 0f), 60f);
            Run(j, 1.5f, At(d.trips[0].drop, 0f), 70f);
            Assert.AreEqual(1, j.TripIndex); Assert.AreEqual(100f, j.TripTimeLeft, 1f, "the new trip has its full time");
            Assert.AreEqual(200f, j.TotalLimit, 0.01f);
        }

        [Test] public void F6_CompletesTheTripWithFullMood()
        {
            var d = Def(2); var j = new TaxiJob(d, _s);
            j.ForceCompleteTrip(); Assert.AreEqual(1, j.TripIndex); j.ForceCompleteTrip();
            Assert.IsTrue(j.Succeeded); Assert.AreEqual(100f, j.AverageMood, 0.01f);
        }

        // ---------------------------------------------------------------- the 20 built levels on the road graph
        static List<LevelDefinition> BuiltLevels()
        {
            var list = new List<LevelDefinition>();
            var cat = AssetDatabase.LoadAssetAtPath<LevelCatalog>("Assets/_Project/Resources/LevelCatalog.asset");
            if (cat != null) foreach (var l in cat.levels) if (l != null) list.Add(l);
            return list;
        }

        [Test] public void BuiltLevels_AreTwenty_WithTheTripPlan_AndAnUnlockChain()
        {
            var levels = BuiltLevels();
            Assert.AreEqual(20, levels.Count, "build them with Real Drive > Levels > Build levels");
            for (int i = 0; i < 20; i++)
            {
                int expect = i < 6 ? 1 : i < 9 ? 2 : 3;
                Assert.AreEqual(expect, levels[i].TripCount, levels[i].levelId);
                foreach (var t in levels[i].trips) { Assert.Greater(t.timeLimit, 30f); Assert.GreaterOrEqual(t.timeLimit, t.routeLength / 8f, "limit is route / 8 m/s plus margin"); }
                if (i == 0) Assert.IsTrue(string.IsNullOrEmpty(levels[0].unlockRequiresLevelId)); else Assert.AreEqual(levels[i - 1].levelId, levels[i].unlockRequiresLevelId);
            }
            Assert.GreaterOrEqual(levels[6].startHour, 17f); Assert.GreaterOrEqual(levels[9].startHour, 21f);
            Assert.Less(levels[0].trafficDensity, levels[11].trafficDensity);
        }

        [Test] public void BuiltLevels_StartPickupAndDrop_LieOnTheRoadGraph_AreConnected_AndFarApart()
        {
            var levels = BuiltLevels();
            Assert.AreEqual(20, levels.Count);
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>("Assets/_Project/Data/World/LaneGraph_Default.asset");
            Assert.IsNotNull(g); g.Prepare();
            var failures = new List<string>();
            foreach (var l in levels)
            {
                if (!LevelRoadCheck.Locate(g, l.startPosition, 2.5f, out int prev, out float d0)) { failures.Add($"{l.levelId}: start is {d0:0.0} m from the nearest road lane"); continue; }
                for (int k = 0; k < l.trips.Length; k++)
                {
                    var t = l.trips[k];
                    float flat = Vector2.Distance(new Vector2(t.pickup.x, t.pickup.z), new Vector2(t.drop.x, t.drop.z));
                    if (flat < 250f) failures.Add($"{l.levelId} trip {k + 1}: pickup and drop only {flat:0} m apart");
                    foreach (var (name, p) in new[] { ("pickup", t.pickup), ("drop", t.drop) })
                    {
                        if (!LevelRoadCheck.Locate(g, p, 3.5f, out int lane, out float d)) { failures.Add($"{l.levelId} trip {k + 1}: {name} is {d:0.0} m from the nearest road lane"); continue; }
                        if (!LevelRoadCheck.Locate(g, p, 3.5f, out int any, out _, true) || g.lanes[any].isConnector) failures.Add($"{l.levelId} trip {k + 1}: {name} is inside a junction");
                        if (g.lanes[lane].next.Length == 0) failures.Add($"{l.levelId} trip {k + 1}: {name} is on a dead-end lane");
                        if (!LevelRoadCheck.Connected(g, prev, lane)) failures.Add($"{l.levelId} trip {k + 1}: {name} (lane {lane}) is not reachable from lane {prev}");
                        prev = lane;
                    }
                }
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }
    }
}
