using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.EditorTools;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class Prompt44Tests
    {
        const float FastestAverage = 18f;   // m/s: upper bound for the average speed of a whole trip

        static List<LevelDefinition> Levels()
        {
            var cat = AssetDatabase.LoadAssetAtPath<LevelCatalog>("Assets/_Project/Resources/LevelCatalog.asset");
            return new List<LevelDefinition>(cat.levels);
        }

        /// <summary>The rule of levels 1-12: per trip limit = route / 8 m/s x margin (rounded up to 5 s); 3 stars need the total time within 70 % of the total limit.</summary>
        [Test] public void Levels1To20_AreOnTheRoad_LongEnough_AndTheTimeLimitIsReachable()
        {
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>("Assets/_Project/Data/World/LaneGraph_Default.asset"); g.Prepare();
            var settings = MoodSettings.Load();
            var levels = Levels(); Assert.AreEqual(20, levels.Count);
            var failures = new List<string>();
            for (int n = 1; n <= 20; n++)
            {
                var l = levels[n - 1];
                Assert.AreEqual(LevelInfoCatalog.IdFor(n), l.levelId);
                Assert.IsTrue(LevelRoadCheck.Locate(g, l.startPosition, 2.5f, out _, out _), l.levelId + " start is on a road");
                float route = 0f, limit = 0f;
                foreach (var t in l.trips)
                {
                    Assert.IsTrue(LevelRoadCheck.Locate(g, t.pickup, 3.5f, out _, out _), l.levelId + " pickup is on a road");
                    Assert.IsTrue(LevelRoadCheck.Locate(g, t.drop, 3.5f, out _, out _), l.levelId + " destination is on a road");
                    if (Vector2.Distance(new Vector2(t.pickup.x, t.pickup.z), new Vector2(t.drop.x, t.drop.z)) < 120f) failures.Add(l.levelId + ": pickup and destination closer than 120 m");
                    if (t.routeLength < 400f) failures.Add($"{l.levelId}: route only {t.routeLength:0} m");
                    float needed = t.routeLength / FastestAverage + settings.boardingSeconds + 2f * settings.stopSeconds;
                    if (t.timeLimit * settings.threeStarTimeFraction < 1.4f * needed) failures.Add($"{l.levelId}: limit {t.timeLimit:0} s leaves less than 1.4x for 3 stars ({needed:0} s needed)");
                    route += t.routeLength; limit += t.timeLimit;
                }
                Assert.AreEqual(limit, LevelInfoCatalog.From(Resources.Load<LevelCatalog>("LevelCatalog"))[n - 1].timeLimitSeconds, 1.01f, l.levelId + " menu time");
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        [Test] public void Levels13To20_GetHarder_AndPayMore()
        {
            var levels = Levels();
            float Speed(LevelDefinition l) { float r = 0f, t = 0f; foreach (var x in l.trips) { r += x.routeLength; t += x.timeLimit; } return r / t; }
            for (int i = 12; i < 20; i++)
            {
                Assert.Greater(Speed(levels[i]), Speed(levels[i - 1]), levels[i].levelId + " needs a higher average speed than the level before");
                Assert.AreEqual(levels[i - 1].coinsPerStar + 10, levels[i].coinsPerStar);
                Assert.AreEqual(levels[i - 1].moodBonus + 1, levels[i].moodBonus);
                Assert.AreEqual(levels[i - 1].levelId, levels[i].unlockRequiresLevelId);
                Assert.AreEqual(3, levels[i].TripCount);
                Assert.GreaterOrEqual(levels[i].trafficDensity, levels[11].trafficDensity);
            }
        }

        [Test] public void ReleaseGuard_ListsOnlyTheBlockersThatAreReferenced()
        {
            var a = new ReleaseGuard.Blocker("car a", "r", "Assets/X/a/");
            var b = new ReleaseGuard.Blocker("person b", "r", "Assets/Y/Pax_B.", "Assets/Z/b_");
            var c = new ReleaseGuard.Blocker("car c", "r", "Assets/X/c/");
            var found = ReleaseGuard.Referenced(new[] { "Assets/X/a/a.fbx", "Assets\\Z\\b_skin.png", "Assets/X/cc/c.fbx" }, new[] { a, b, c });
            CollectionAssert.AreEqual(new[] { a, b }, found);
            Assert.IsEmpty(ReleaseGuard.Referenced(new string[0], new[] { a }));
            StringAssert.Contains("car a", ReleaseGuard.Message(found));
            Assert.IsTrue(ReleaseGuard.IsReleaseDefine("FOO;RD_RELEASE")); Assert.IsFalse(ReleaseGuard.IsReleaseDefine("RD_RELEASE_X")); Assert.IsFalse(ReleaseGuard.IsReleaseDefine(""));
        }

        [Test] public void ReleaseGuard_FindsTheKnownBlockersOfThisProject()
        {
            var found = ReleaseGuard.Check();
            Assert.IsTrue(found.Exists(x => x.name == "car urban"), "the taxi is referenced by the car list");
            Assert.IsTrue(found.Exists(x => x.name == "female character F01"));
            Assert.AreEqual(33, found.FindAll(x => x.name.StartsWith("car ")).Count, "every car of the garage list");
        }

        [Test] public void FpsCounter_NeedsFiveQuickTaps()
        {
            var go = new GameObject("tap");
            try
            {
                var tap = go.AddComponent<FpsTapTarget>();
                for (int i = 0; i < 4; i++) Assert.IsFalse(tap.Tap(i * 0.2f));
                Assert.IsFalse(tap.Tap(5f), "a pause starts the count again");
                Assert.IsFalse(FpsCounter.Visible);
                for (int i = 1; i < 4; i++) Assert.IsFalse(tap.Tap(5f + i * 0.2f));
                Assert.IsTrue(tap.Tap(5.8f)); Assert.IsTrue(FpsCounter.Visible);
                for (int i = 0; i < 5; i++) tap.Tap(10f + i * 0.1f);
                Assert.IsFalse(FpsCounter.Visible);
            }
            finally { if (FpsCounter.Visible) FpsCounter.Toggle(); Object.DestroyImmediate(go); }
        }
    }
}
