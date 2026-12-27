using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using LevelResult = RealDrive.Results.LevelResult;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_62 Part B: replaying a finished level pays 50%, or the improvement when that is more; the screen and DOUBLE REWARD use the amount that was paid; nothing is paid twice.</summary>
    public class Prompt62Tests
    {
        const string Key = "progress_62";
        readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        string _dir;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_62_" + Guid.NewGuid().ToString("N")); Reset(); }
        [TearDown] public void TearDown()
        {
            foreach (var o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o); _made.Clear();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true); Reset();
        }
        static void Reset() { GameModeService.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null; LevelSession.BonusSeconds = 0; LevelSession.Resume = null; LevelResultSession.Clear(); Time.timeScale = 1f; }

        /// <summary>A new store reads the file again, like a new start of the app.</summary>
        ProgressStore Disk() => new ProgressStore(new SaveService(_dir), Key);
        static LevelDefinition Def(int level) => LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(level));
        static LevelResult Run(int level, int stars, float mood) => new LevelResult { levelNumber = level, passengersDelivered = 1, passengersTotal = 1, moodPercent = mood, timeSeconds = 60f, stars = stars, coinsEarned = StarRules.Coins(Def(level), stars, mood) };
        /// <summary>Finishes a run the way the game does (session, then one commit) and returns the coins that arrived in the file.</summary>
        int Pay(LevelResult r) { int before = Disk().Coins; LevelResultSession.Set(r); Assert.IsTrue(LevelResultFlow.Commit(Disk())); int paid = Disk().Coins - before; Assert.AreEqual(paid, LevelResultSession.Result.coinsEarned, "the session knows the paid amount"); return paid; }

        LevelCompleteScreen Screen(ProgressStore store, ISceneLoader loader, IRewardedAdService ads)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); ((RectTransform)host.transform).sizeDelta = new Vector2(1920f, 1080f);
            var s = LevelCompleteScreen.Build(AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset"), host.transform);
            s.Bind(LevelResultSession.Result, store, loader, ads, true); s.FinishAnimations(); return s;
        }

        [TestCase(170, 90)] [TestCase(930, 470)] [TestCase(450, 230)] [TestCase(150, 80)] [TestCase(149, 70)] [TestCase(140, 70)] [TestCase(50, 30)] [TestCase(40, 20)] [TestCase(10, 10)] [TestCase(1, 10)] [TestCase(0, 10)]
        public void ReplayCoins_Is50Percent_ToTheNearest10_AtLeast10(int full, int expected) => Assert.AreEqual(expected, ProgressStore.ReplayCoins(full));

        [Test] public void EveryLevel_FirstTimePaysInFull_TheSameRunAgainPays50Percent_EveryTime()
        {
            int first = 0;
            for (int n = 1; n <= 20; n++)
            {
                var run = Run(n, 3, 100f); int full = run.coinsEarned; first += full;
                Assert.AreEqual(full, Pay(run), "level " + n + " the first time is unchanged");
                for (int again = 0; again < 3; again++) Assert.AreEqual(ProgressStore.ReplayCoins(full), Pay(run), "level " + n + " replay");
            }
            Assert.AreEqual(11000, first, "all levels once with three stars");
        }

        [Test] public void Replay_CountsTheStarsAndMoodOfThatRun()
        {
            Pay(Run(20, 3, 100f)); var worse = Run(20, 1, 45f);
            Assert.AreEqual(230 + 4 * 24, worse.coinsEarned); Assert.AreEqual(160, Pay(worse), "50% of 326 = 163"); Assert.AreEqual(3, Disk().GetStars("level_20"), "the best stars stay");
            Assert.AreEqual(470, Pay(Run(20, 3, 100f)), "a worse run in between does not lower the best result: no new difference");
        }

        [Test] public void BetterReplay_PaysTheDifferenceOrThe50Percent_NeverBoth()
        {
            Assert.AreEqual(40, Pay(Run(1, 1, 5f)));
            Assert.AreEqual(130, Pay(Run(1, 3, 100f)), "170 - 40 = 130 is more than 90");
            Assert.AreEqual(90, Pay(Run(1, 3, 100f)), "the best is now 170");
            int nearly = Run(2, 3, 90f).coinsEarned, best = Run(2, 3, 100f).coinsEarned; Pay(Run(2, 3, 90f));
            Assert.Less(best - nearly, ProgressStore.ReplayCoins(best)); Assert.AreEqual(ProgressStore.ReplayCoins(best), Pay(Run(2, 3, 100f)), "a small improvement: the 50% is more");
        }

        [Test] public void OldSave_WithStarsButNoBestCoins_IsAReplay_AndLosesNothing()
        {
            var data = new ProgressData { coins = 500, highestUnlocked = 4 };
            data.levels.Add(new LevelRecord { id = "level_01", stars = 3 }); data.levels.Add(new LevelRecord { id = "level_02", stars = 1 }); data.levels.Add(new LevelRecord { id = "level_03", stars = 3 });
            new SaveService(_dir).Save(Key, data);
            Assert.AreEqual(90, Pay(Run(1, 3, 100f)), "not a first time");
            Assert.AreEqual(2 * Def(2).coinsPerStar, Pay(Run(2, 3, 0f)), "two more stars than before are more than the 50%");
            Pay(Run(3, 1, 0f)); Assert.AreEqual(ProgressStore.ReplayCoins(Run(3, 3, 0f).coinsEarned), Pay(Run(3, 3, 0f)), "a bad replay first does not make the old three stars pay again");
            Assert.AreEqual(3, Disk().GetStars("level_01")); Assert.AreEqual(4, Disk().HighestUnlocked); Assert.Greater(Disk().Coins, 500);
        }

        [Test] public void FailedLevel_PaysNothing_AndIsNotAFirstTime()
        {
            var s = MoodSettings.Load(); var def = Def(1); var job = new TaxiJob(def, s); float limit = def.trips[0].timeLimit + 1f;
            job.Tick(limit, new JobContext { position = new Vector3(9999f, 0f, 9999f), speedKmh = 40f }, false, limit); Assert.IsTrue(job.Ended); Assert.IsFalse(job.Succeeded);
            Assert.IsTrue(MissionOutcome.Finish(def, 1, job, s, Disk(), new FakeLoader()));
            Assert.AreEqual(0, LevelResultSession.Result.coinsEarned); LevelResultFlow.Commit(Disk()); Assert.AreEqual(0, Disk().Coins); Assert.AreEqual(0, Disk().GetStars("level_01"));
            Assert.AreEqual(0, Disk().PayLevel("level_01", 0, 500, 2, 40), "no star, no coins"); Assert.AreEqual(0, Disk().Coins);
            Assert.AreEqual(170, Pay(Run(1, 3, 100f)), "the first success after a failure is the first time");
        }

        [Test] public void RealMission_Twice_ScreenAndDoubleUseThePaidAmount()
        {
            var s = MoodSettings.Load(); var def = Def(1);
            for (int round = 0; round < 2; round++)
            {
                var job = new TaxiJob(def, s); while (!job.Ended) job.ForceCompleteTrip(); var loader = new FakeLoader(); int before = Disk().Coins;
                Assert.IsTrue(MissionOutcome.Finish(def, 1, job, s, Disk(), loader)); Assert.AreEqual(SceneNames.LevelComplete, loader.Loaded);
                int paid = Disk().Coins - before; Assert.AreEqual(round == 0 ? 170 : 90, paid);
                var ads = new EditorFakeRewardedAdService(); var screen = Screen(Disk(), new FakeLoader(), ads);
                Assert.AreEqual(before + paid, Disk().Coins, "opening the screen pays nothing more"); Assert.AreEqual("+" + paid, screen.coinsValue.text); Assert.AreEqual("DOUBLE REWARD +" + paid, screen.doubleButton.label.text);
                Assert.IsTrue(screen.RequestDouble()); ads.Tick(1.1f); screen.FinishAnimations();
                Assert.AreEqual(before + 2 * paid, Disk().Coins); Assert.AreEqual("+" + 2 * paid, screen.coinsValue.text);
                Assert.IsFalse(screen.RequestDouble()); Assert.AreEqual(0, LevelResultFlow.GrantDouble(Disk())); Assert.AreEqual(before + 2 * paid, Disk().Coins, "doubled once");
            }
        }

        [TestCase("retry")] [TestCase("home")] [TestCase("next")] [TestCase("back")] [TestCase("close")]
        public void LeavingTheScreen_NeverPaysAgain(string way)
        {
            Pay(Run(5, 3, 100f)); int paid = Pay(Run(5, 2, 70f)); int total = Disk().Coins; var loader = new FakeLoader(); var ads = new EditorFakeRewardedAdService(); var s = Screen(Disk(), loader, ads);
            for (int i = 0; i < 2; i++) { if (way == "retry") s.Retry(); else if (way == "home") s.Home(); else if (way == "next") s.Next(); else if (way == "back") s.OnBack(); }
            if (way == "close") LevelResultSession.Clear();   // a new start of the app has an empty session
            Assert.Greater(paid, 0); Assert.IsFalse(LevelResultSession.Has); Assert.IsFalse(LevelResultFlow.Commit(Disk())); Assert.AreEqual(0, LevelResultFlow.GrantDouble(Disk())); Assert.AreEqual(total, Disk().Coins);
        }

        [Test] public void EverythingOfOneRun_IsSavedInOneWrite()
        {
            var save = new CountingSave(); var store = new ProgressStore(save, Key); LevelResultSession.Set(Run(4, 2, 80f)); LevelResultFlow.Commit(store);
            Assert.AreEqual(1, save.Writes, "closing the app between two writes could lose or repeat a part"); Assert.AreEqual(5, store.HighestUnlocked); Assert.AreEqual(2, store.GetStars("level_04")); Assert.Greater(store.Coins, 0);
        }
        sealed class CountingSave : ISaveService
        {
            public int Writes; public bool Save<T>(string key, T data) where T : class { Writes++; return true; }
            public bool TryLoad<T>(string key, out T data) where T : class { data = null; return false; }
            public bool Exists(string key) => false; public bool Delete(string key) => false;
        }
    }
}