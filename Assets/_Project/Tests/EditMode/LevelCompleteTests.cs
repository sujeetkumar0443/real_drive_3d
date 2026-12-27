using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using LevelResult = RealDrive.Results.LevelResult;

namespace RealDrive.Tests
{
    public class LevelCompleteTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; int _slot;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_done_" + Guid.NewGuid().ToString("N")); Reset(); }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            Reset();
        }
        static void Reset() { GameModeService.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null; LevelResultSession.Clear(); Time.timeScale = 1f; }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        ProgressStore NewStore() => new ProgressStore(new SaveService(_dir), "progress_" + (++_slot));

        Transform Host(float w, float h)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        /// <summary>A finished result (stars from the rule, 150 coins per star).</summary>
        static LevelResult R(int level, int delivered, int total, float time, float mood, int coins = -1)
        {
            var r = new LevelResult { levelNumber = level, passengersDelivered = delivered, passengersTotal = total, timeSeconds = time, moodPercent = mood };
            r.stars = StarRating.For(r); r.coinsEarned = coins >= 0 ? coins : r.stars * 150;
            return r;
        }
        static LevelResult Three() => R(10, 3, 3, 161f, 92f);    // 2:41, 92%, level 10 limit 14:40 (was 3:55 before PROMPT_34) -> 3 stars, +450
        static LevelResult One() => R(10, 3, 3, 950f, 40f);      // slow (over the 14:40 limit of level 10 since PROMPT_34; it was 250 s against 3:55) and unhappy -> 1 star, +150

        LevelCompleteScreen Make(FakeLoader loader, LevelResult r, IRewardedAdService ads, out ProgressStore store, float w = 1920f, float h = 1080f, bool commit = true)
        {
            LevelResultSession.Clear(); LevelResultSession.Set(r);
            store = NewStore();
            var s = LevelCompleteScreen.Build(Theme(), Host(w, h)); s.Bind(r, store, loader, ads, commit); s.fit.Apply();
            return s;
        }
        LevelCompleteScreen Make(FakeLoader loader, LevelResult r, IRewardedAdService ads = null) => Make(loader, r, ads ?? new EditorFakeRewardedAdService(), out _);

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        // ------------------------------------------------------------------ StarRating
        [Test] public void StarRating_ThreeStars_Boundaries()
        {
            Assert.AreEqual(3, StarRating.Calculate(3, 3, 85f, 70f, 100f), "mood exactly 85 and time exactly 70% of the limit");
            Assert.AreEqual(3, StarRating.Calculate(3, 3, 100f, 1f, 100f));
            Assert.AreEqual(2, StarRating.Calculate(3, 3, 84.9f, 60f, 100f), "mood just below 85");
            Assert.AreEqual(2, StarRating.Calculate(3, 3, 95f, 70.5f, 100f), "time just over 70%");
        }

        [Test] public void StarRating_TwoStars_Boundaries()
        {
            Assert.AreEqual(2, StarRating.Calculate(2, 2, 60f, 150f, 100f), "mood exactly 60 is enough even when slow");
            Assert.AreEqual(2, StarRating.Calculate(2, 2, 10f, 100f, 100f), "time exactly at the limit is enough even when unhappy");
            Assert.AreEqual(1, StarRating.Calculate(2, 2, 59.9f, 100.5f, 100f), "mood just below 60 AND just over the limit");
            Assert.AreEqual(2, StarRating.Calculate(2, 2, 70f, 100f, 100f));
        }

        [Test] public void StarRating_OneStar_AllDeliveredOnly_AndZeroWhenFailed()
        {
            Assert.AreEqual(1, StarRating.Calculate(1, 1, 0f, 999f, 100f));
            Assert.AreEqual(0, StarRating.Calculate(2, 3, 100f, 1f, 100f), "a passenger was not delivered: failed");
            Assert.AreEqual(0, StarRating.Calculate(0, 3, 100f, 1f, 100f));
            Assert.AreEqual(0, StarRating.Calculate(0, 0, 100f, 1f, 100f), "no passengers is no result");
        }

        [Test] public void StarRating_For_UsesTheTimeLimitFromLevelInfo()
        {
            float limit = LevelInfoCatalog.Get(10).timeLimitSeconds;   // 845 (PROMPT_35 mission rebalance)
            Assert.AreEqual(3, StarRating.For(new LevelResult { levelNumber = 10, passengersDelivered = 3, passengersTotal = 3, moodPercent = 90f, timeSeconds = limit * 0.7f }));
            Assert.AreEqual(2, StarRating.For(new LevelResult { levelNumber = 10, passengersDelivered = 3, passengersTotal = 3, moodPercent = 90f, timeSeconds = limit * 0.71f }));
            Assert.AreEqual(1, StarRating.For(new LevelResult { levelNumber = 10, passengersDelivered = 3, passengersTotal = 3, moodPercent = 30f, timeSeconds = limit + 1f }));
            float other = LevelInfoCatalog.Get(2).timeLimitSeconds;     // a different level has a different limit
            Assert.AreNotEqual(limit, other);
            Assert.AreEqual(3, StarRating.For(new LevelResult { levelNumber = 2, passengersDelivered = 1, passengersTotal = 1, moodPercent = 90f, timeSeconds = other * 0.7f }));
        }

        // ------------------------------------------------------------------ LevelResultFlow
        [Test] public void ShowComplete_FixesStars_StoresTheResult_AndLoadsTheScene()
        {
            var loader = new FakeLoader(); Time.timeScale = 0f;
            var r = Three(); r.stars = 0;    // a caller cannot cheat: the rule decides
            Assert.IsTrue(LevelResultFlow.ShowComplete(r, loader));
            Assert.AreEqual(SceneNames.LevelComplete, loader.Loaded); Assert.IsTrue(LevelResultSession.Has); Assert.AreEqual(3, LevelResultSession.Result.stars); Assert.AreEqual(1f, Time.timeScale, "a paused game is resumed for the menu");
            Assert.IsFalse(LevelResultSession.Saved, "nothing is saved until the screen is shown");
        }

        [Test] public void ShowComplete_FailedOrInvalid_DoesNothing()
        {
            var loader = new FakeLoader();
            Assert.IsFalse(LevelResultFlow.ShowComplete(R(5, 0, 1, 10f, 100f), loader), "0 stars is the Level Failed screen, later");
            Assert.IsFalse(LevelResultFlow.ShowComplete(new LevelResult { levelNumber = 99, passengersDelivered = 1, passengersTotal = 1 }, loader));
            Assert.AreEqual(0, loader.Calls); Assert.IsFalse(LevelResultSession.Has);
            Assert.IsFalse(LevelResultFlow.ShowComplete(Three(), null), "no loader, nothing opened");
        }

        [Test] public void SampleResult_IsAValidThreeStarResult_ForEveryLevel()
        {
            for (int n = 1; n <= 20; n++)
            {
                var r = LevelResultFlow.SampleResult(n);
                Assert.AreEqual(n, r.levelNumber); Assert.AreEqual(3, r.stars, "level " + n); Assert.AreEqual(450, r.coinsEarned); Assert.IsTrue(r.AllDelivered);
                Assert.AreEqual(LevelInfoCatalog.Get(n).passengerCount, r.passengersTotal);
            }
            Assert.AreEqual(1, LevelResultFlow.SampleResult(0).levelNumber); Assert.AreEqual(20, LevelResultFlow.SampleResult(50).levelNumber);
        }

        [Test] public void Commit_SavesStarsAndCoinsOnce_AndUnlocksTheNextLevel()
        {
            var store = NewStore(); LevelResultSession.Set(Three());
            Assert.IsTrue(LevelResultFlow.Commit(store));
            var progress = new LevelProgressService(store);
            Assert.AreEqual(3, progress.StarsFor(10)); Assert.AreEqual(450, store.Coins); Assert.AreEqual(11, progress.HighestUnlocked, "the next level is unlocked");
            Assert.IsFalse(LevelResultFlow.Commit(store), "second commit of the same result"); Assert.AreEqual(450, store.Coins, "coins are paid once");
            LevelResultSession.Clear(); Assert.IsFalse(LevelResultFlow.Commit(store), "no result, nothing to save");
        }

        [Test] public void Commit_KeepsTheBestStars_AndAWorseReplayPays50Percent()
        {
            var store = NewStore();
            LevelResultSession.Set(Three()); LevelResultFlow.Commit(store);
            LevelResultSession.Set(One()); LevelResultFlow.Commit(store);   // a worse replay
            Assert.AreEqual(3, new LevelProgressService(store).StarsFor(10), "the best stars stay"); Assert.AreEqual(450 + 80, store.Coins, "PROMPT_62: 50% of 150 = 75, rounded to 80 (it was the full 150)");
        }

        [Test] public void Screen_Bind_CommitsOnce_EvenWhenBoundTwice()
        {
            var r = Three(); var s = Make(new FakeLoader(), r, new NoRewardedAdService(), out var store);
            Assert.AreEqual(450, store.Coins); Assert.AreEqual(3, new LevelProgressService(store).StarsFor(10));
            s.Bind(r, store, new FakeLoader(), new NoRewardedAdService(), true);
            Assert.AreEqual(450, store.Coins, "binding the screen again does not pay again");
        }

        [Test] public void Screen_Bind_WithoutCommit_SavesNothing()
        {
            var s = Make(new FakeLoader(), Three(), null, out var store, 1920f, 1080f, false);
            Assert.AreEqual(0, store.Coins); Assert.AreEqual(0, new LevelProgressService(store).StarsFor(10)); Assert.IsFalse(LevelResultSession.Saved);
        }

        [Test] public void Buttons_HomeGoesToMainMenu_ThroughLoading()
        {
            var loader = new FakeLoader(); var s = Make(loader, Three());
            s.homeButton.Click();
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target); Assert.IsFalse(LevelResultSession.Has, "the result is dropped");
        }

        [Test] public void Buttons_RetryStartsTheSameLevel()
        {
            var loader = new FakeLoader(); var s = Make(loader, Three());
            s.retryButton.Click();
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target);
            Assert.AreEqual(10, LevelSession.CurrentLevel); Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current); Assert.IsNull(LevelSession.Selected);
        }

        [Test] public void Buttons_NextStartsTheNextLevel()
        {
            var loader = new FakeLoader(); var s = Make(loader, Three());
            s.nextButton.Click();
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target); Assert.AreEqual(11, LevelSession.CurrentLevel);
        }

        [Test] public void Buttons_NextAfterLevel20_GoesToLevelSelection()
        {
            var loader = new FakeLoader(); var s = Make(loader, R(20, 3, 3, 200f, 95f));
            s.nextButton.Click();
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.LevelSelection, LoadingFlow.Target); Assert.AreEqual(0, LevelSession.CurrentLevel, "no level is started");
            Assert.AreEqual(SceneNames.LevelSelection, LevelResultFlow.NextTarget(20)); Assert.AreEqual(SceneNames.GameWorld, LevelResultFlow.NextTarget(19));
        }

        [Test] public void Buttons_Level19Next_Starts20()
        {
            var loader = new FakeLoader(); var s = Make(loader, R(19, 3, 3, 200f, 95f));
            s.nextButton.Click(); Assert.AreEqual(20, LevelSession.CurrentLevel); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target);
        }

        [Test] public void AndroidBack_IsHome_AndAlwaysConsumed()
        {
            var loader = new FakeLoader(); var s = Make(loader, Three());
            Assert.IsTrue(s.OnBack()); Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        // ------------------------------------------------------------------ double reward
        [Test] public void FakeAd_GrantsAfterOneSecond_Once()
        {
            var ads = new EditorFakeRewardedAdService(); int rewarded = 0, failed = 0;
            Assert.IsTrue(ads.IsAvailable, "available in the editor"); Assert.AreEqual(1f, ads.Delay);
            Assert.IsTrue(ads.Show(() => rewarded++, () => failed++)); Assert.IsTrue(ads.IsShowing);
            Assert.IsFalse(ads.Show(() => rewarded++, () => failed++), "one ad at a time");
            ads.Tick(0.9f); Assert.AreEqual(0, rewarded); ads.Tick(0.2f); Assert.AreEqual(1, rewarded); Assert.IsFalse(ads.IsShowing);
            ads.Tick(5f); Assert.AreEqual(1, rewarded, "granted once"); Assert.AreEqual(0, failed);
        }

        [Test] public void AdServices_FakeOnlyInTheEditor_NoneInAnyApk()
        {
            Assert.IsTrue(EditorFakeRewardedAdService.AllowedHere(true)); Assert.IsFalse(EditorFakeRewardedAdService.AllowedHere(false), "PROMPT_65: also not in a development build");
            Assert.IsInstanceOf<EditorFakeRewardedAdService>(RewardedAds.Create(true));
            Assert.IsInstanceOf<NoRewardedAdService>(RewardedAds.Create(false));
            var none = new NoRewardedAdService(); int failed = 0, rewarded = 0;
            Assert.IsFalse(none.IsAvailable); Assert.IsFalse(none.Show(() => rewarded++, () => failed++)); Assert.AreEqual(1, failed); Assert.AreEqual(0, rewarded);
        }

        [Test] public void DoubleReward_IsHidden_WithNoRewardedAdService()
        {
            var s = Make(new FakeLoader(), Three(), new NoRewardedAdService());
            Assert.IsFalse(s.DoubleVisible);
            Assert.IsFalse(s.RequestDouble(), "nothing starts without an ad provider");
            var withAd = Make(new FakeLoader(), Three(), new EditorFakeRewardedAdService()); Assert.IsTrue(withAd.DoubleVisible);
            var nothingToDouble = Make(new FakeLoader(), R(4, 1, 1, 200f, 50f, 0)); Assert.IsFalse(nothingToDouble.DoubleVisible, "0 coins: nothing to double");
        }

        [Test] public void DoubleReward_AddsTheCoinsOnceAndOnlyOnce()
        {
            var ads = new EditorFakeRewardedAdService(); var s = Make(new FakeLoader(), Three(), ads, out var store);
            Assert.AreEqual(450, store.Coins); StringAssert.Contains("+450", s.doubleButton.label.text);
            Assert.IsTrue(s.RequestDouble()); Assert.IsTrue(s.AdPending); Assert.IsFalse(s.doubleButton.Interactable, "button off while the ad runs"); Assert.AreEqual(450, store.Coins, "nothing is paid before the reward");
            Assert.IsFalse(s.RequestDouble(), "a second tap while the ad runs");
            ads.Tick(1.1f);
            Assert.AreEqual(900, store.Coins, "coinsEarned is paid a second time"); Assert.IsFalse(s.AdPending);
            Assert.AreEqual("DOUBLED!", s.doubleButton.label.text); Assert.IsFalse(s.doubleButton.Interactable);
            Assert.IsFalse(s.RequestDouble(), "only one use per result"); ads.Tick(5f); Assert.AreEqual(900, store.Coins);
            Assert.AreEqual(0, LevelResultFlow.GrantDouble(store), "also refused through the flow"); Assert.AreEqual(900, store.Coins);
            Assert.AreEqual(900, s.CoinsTarget, "the shown coins count up to the doubled value");
            s.FinishAnimations(); Assert.AreEqual("+900", s.coinsValue.text);
        }

        [Test] public void DoubleReward_StaysUsed_WhenTheScreenIsBoundAgain()
        {
            var ads = new EditorFakeRewardedAdService(); var s = Make(new FakeLoader(), Three(), ads, out var store);
            s.RequestDouble(); ads.Tick(1.1f);
            s.Bind(Three(), store, new FakeLoader(), ads, true);
            Assert.AreEqual("DOUBLED!", s.doubleButton.label.text); Assert.IsFalse(s.doubleButton.Interactable); Assert.AreEqual(900, store.Coins);
        }

        [Test] public void DoubleReward_AdFailure_LeavesItUsable()
        {
            var ads = new FailingAds(); var s = Make(new FakeLoader(), Three(), ads, out var store);
            Assert.IsFalse(s.RequestDouble()); Assert.IsFalse(s.AdPending); Assert.IsTrue(s.doubleButton.Interactable); Assert.AreEqual(450, store.Coins); StringAssert.Contains("DOUBLE REWARD", s.doubleButton.label.text);
        }

        sealed class FailingAds : IRewardedAdService
        {
            public bool IsAvailable => true; public bool IsShowing => false;
            public bool Show(Action onRewarded, Action onFailed) { onFailed?.Invoke(); return false; }
            public void Tick(float dt) { }
        }

        [Test] public void Buttons_AreIgnoredWhileTheAdRuns()
        {
            var loader = new FakeLoader(); var ads = new EditorFakeRewardedAdService(); var s = Make(loader, Three(), ads);
            s.RequestDouble(); s.homeButton.Click(); s.nextButton.Click(); s.retryButton.Click();
            Assert.AreEqual(0, loader.Calls, "no scene change in the middle of an ad");
        }

        // ------------------------------------------------------------------ texts and animation
        [Test] public void Rows_ShowThePassengersTimeMoodAndCoins()
        {
            var s = Make(new FakeLoader(), Three()); s.FinishAnimations();
            Assert.AreEqual("3 / 3", s.passengersValue.text); Assert.AreEqual("2:41", s.timeValue.text); Assert.AreEqual("92%", s.moodValue.text); Assert.AreEqual("+450", s.coinsValue.text);
            StringAssert.Contains("LEVEL COMPLETE", s.bannerText.text);
            Assert.IsNotNull(s.coinIcon.sprite, "coin icon next to the value"); Assert.AreEqual(IconLibrary.Get(IconId.Coin), s.coinIcon.sprite);
            Assert.AreEqual(IconLibrary.Get(IconId.VideoCoins), s.doubleButton.icon.sprite, "the DOUBLE REWARD icon");
            var one = Make(new FakeLoader(), R(1, 1, 1, 65f, 40.4f, 150)); one.FinishAnimations(); Assert.AreEqual("1 / 1", one.passengersValue.text); Assert.AreEqual("1:05", one.timeValue.text); Assert.AreEqual("40%", one.moodValue.text);
        }

        [Test] public void StarPop_ScalesZeroToOvershootToOne()
        {
            Assert.AreEqual(0f, LevelCompleteScreen.StarPop(0f)); Assert.AreEqual(0f, LevelCompleteScreen.StarPop(-1f));
            Assert.AreEqual(1.15f, LevelCompleteScreen.StarPop(0.7f), 0.001f, "peak at 70%"); Assert.AreEqual(1f, LevelCompleteScreen.StarPop(1f)); Assert.AreEqual(1f, LevelCompleteScreen.StarPop(3f));
            float prev = 0f; for (float p = 0.05f; p <= 0.7f; p += 0.05f) { float v = LevelCompleteScreen.StarPop(p); Assert.GreaterOrEqual(v, prev); prev = v; }
            Assert.AreEqual(0.3f, LevelCompleteScreen.StarPopSeconds); Assert.AreEqual(0.8f, LevelCompleteScreen.CountSeconds);
        }

        [Test] public void CountValue_CountsUpOver08Seconds()
        {
            Assert.AreEqual(0, LevelCompleteScreen.CountValue(0, 450, 0f)); Assert.AreEqual(450, LevelCompleteScreen.CountValue(0, 450, 0.8f)); Assert.AreEqual(450, LevelCompleteScreen.CountValue(0, 450, 5f));
            Assert.AreEqual(450, LevelCompleteScreen.CountValue(450, 900, 0f)); Assert.AreEqual(900, LevelCompleteScreen.CountValue(450, 900, 0.8f));
            Assert.Greater(LevelCompleteScreen.CountValue(0, 450, 0.4f), 225, "ease out"); Assert.Less(LevelCompleteScreen.CountValue(0, 450, 0.4f), 450);
        }

        [Test] public void Stars_PopInOneAfterAnother_OnlyTheEarnedOnes()
        {
            var s = Make(new FakeLoader(), R(10, 3, 3, 200f, 70f, 300));   // mood 70 -> 2 stars
            Assert.AreEqual(2, s.Result.stars);
            Assert.AreEqual(0f, s.stars[0].rectTransform.localScale.x, "starts hidden"); Assert.AreEqual(0f, s.stars[1].rectTransform.localScale.x);
            Assert.AreEqual(1f, s.stars[2].rectTransform.localScale.x, "the unearned star is just there");
            s.Advance(LevelCompleteScreen.StarStart + 0.7f * LevelCompleteScreen.StarPopSeconds);
            Assert.AreEqual(1.15f, s.stars[0].rectTransform.localScale.x, 0.01f, "star 1 at the peak of its pop"); Assert.AreEqual(0f, s.stars[1].rectTransform.localScale.x, "star 2 has not started");
            s.Advance(LevelCompleteScreen.StarPopSeconds);
            Assert.Greater(s.stars[1].rectTransform.localScale.x, 0f, "star 2 pops after star 1");
            Assert.Less(s.stars[0].rectTransform.localScale.x, 1.15f);
            s.FinishAnimations();
            Assert.AreEqual(1f, s.stars[0].rectTransform.localScale.x); Assert.AreEqual(1f, s.stars[1].rectTransform.localScale.x); Assert.AreEqual(1f, s.stars[2].rectTransform.localScale.x);
            Assert.IsFalse(s.sparkles.Any(x => x.gameObject.activeSelf), "sparkles are over");
        }

        [Test] public void Stars_EarnedAreGoldWithGlow_UnearnedAreDark()
        {
            var art = LevelCompleteArt.Load();
            var s3 = Make(new FakeLoader(), Three());
            for (int i = 0; i < 3; i++) { Assert.AreEqual(art.starOn, s3.stars[i].sprite); Assert.IsTrue(s3.starGlows[i].gameObject.activeSelf); }
            var s1 = Make(new FakeLoader(), One());
            Assert.AreEqual(art.starOn, s1.stars[0].sprite); Assert.AreEqual(art.starOff, s1.stars[1].sprite); Assert.AreEqual(art.starOff, s1.stars[2].sprite);
            Assert.IsTrue(s1.starGlows[0].gameObject.activeSelf); Assert.IsFalse(s1.starGlows[1].gameObject.activeSelf); Assert.IsFalse(s1.starGlows[2].gameObject.activeSelf);
            Assert.AreNotEqual(art.starOn, art.starOff);
        }

        [Test] public void Sparkle_PlaysShortlyAfterEachStarPop()
        {
            var s = Make(new FakeLoader(), Three());
            Assert.IsFalse(s.sparkles[0].gameObject.activeSelf);
            s.Advance(LevelCompleteScreen.StarStart + LevelCompleteScreen.StarPopSeconds * 0.5f + 0.1f);
            Assert.IsTrue(s.sparkles[0].gameObject.activeSelf, "sparkle on star 1"); Assert.IsFalse(s.sparkles[1].gameObject.activeSelf);
            s.Advance(LevelCompleteScreen.SparkleSeconds); Assert.IsFalse(s.sparkles[0].gameObject.activeSelf, "short: over after 0.4 s");
        }

        [Test] public void Coins_CountUpAfterTheStars_AndEndOnTheExactValue()
        {
            var s = Make(new FakeLoader(), Three());
            Assert.AreEqual(0, s.CoinsShown, "starts at 0");
            s.Advance(LevelCompleteScreen.StarStart + 3 * LevelCompleteScreen.StarPopSeconds + 0.4f);   // 0.4 s into the count
            Assert.Greater(s.CoinsShown, 0); Assert.Less(s.CoinsShown, 450);
            int mid = s.CoinsShown; s.Advance(0.2f); Assert.GreaterOrEqual(s.CoinsShown, mid, "never goes backwards");
            Assert.IsTrue(s.Animating); s.Advance(1f);
            Assert.AreEqual(450, s.CoinsShown); Assert.AreEqual("+450", s.coinsValue.text); Assert.IsFalse(s.Animating);
        }

        [Test] public void Advance_AfterTheEnd_ReportsNothingMoreToDo()
        {
            var s = Make(new FakeLoader(), Three()); s.FinishAnimations();
            Assert.IsFalse(s.Advance(0.016f), "the component can switch itself off");
        }

        // ------------------------------------------------------------------ layout
        [Test] public void Geometry_OnTheReferenceLayout()
        {
            var s = Make(new FakeLoader(), Three());
            Assert.AreEqual(1f, s.fit.Scale, 0.001f);
            var c = WorldRect(s.content);
            var panel = WorldRect(s.panel.rectTransform); Assert.AreEqual(40f, panel.xMin - c.xMin, 0.5f); Assert.AreEqual(80f, c.yMax - panel.yMax, 0.5f); Assert.AreEqual(800f, panel.width, 0.5f); Assert.AreEqual(780f, panel.height, 0.5f);
            var ban = WorldRect(s.banner.rectTransform); Assert.AreEqual(160f, ban.xMin - c.xMin, 0.5f); Assert.AreEqual(46f, c.yMax - ban.yMax, 0.5f); Assert.AreEqual(560f, ban.width, 0.5f); Assert.AreEqual(100f, ban.height, 0.5f);
            Assert.Greater(ban.yMax, panel.yMax, "banner starts above the panel"); Assert.Less(ban.yMin, panel.yMax, "and reaches into it: it overlaps the top edge");
            Assert.AreEqual(new Vector2(170, 170), s.stars[0].rectTransform.sizeDelta); Assert.AreEqual(new Vector2(210, 210), s.stars[1].rectTransform.sizeDelta); Assert.AreEqual(new Vector2(170, 170), s.stars[2].rectTransform.sizeDelta);
            Assert.AreEqual(8f, s.stars[0].rectTransform.localEulerAngles.z, 0.01f); Assert.AreEqual(352f, s.stars[2].rectTransform.localEulerAngles.z, 0.01f); Assert.AreEqual(0f, s.stars[1].rectTransform.localEulerAngles.z, 0.01f);
            Assert.Greater(WorldRect(s.stars[0].rectTransform).center.y, WorldRect(s.stars[1].rectTransform).center.y - 1000f);
            Assert.Less(c.yMax - WorldRect(s.stars[1].rectTransform).center.y, c.yMax - WorldRect(s.stars[0].rectTransform).center.y, "the centre star sits higher");
            for (int i = 0; i < 4; i++) { var row = WorldRect((RectTransform)s.coinsValue.transform.parent.parent.Find("Row" + i)); Assert.AreEqual(660f, row.width, 0.5f); Assert.AreEqual(56f, row.height, 0.5f); Assert.AreEqual(410f + 66f * i, c.yMax - row.yMax, 0.5f); }
            Assert.AreEqual(new Vector2(150, 100), ((RectTransform)s.homeButton.transform).sizeDelta); Assert.AreEqual(new Vector2(150, 100), ((RectTransform)s.retryButton.transform).sizeDelta); Assert.AreEqual(new Vector2(370, 100), ((RectTransform)s.nextButton.transform).sizeDelta);
            Assert.AreEqual(ButtonVariant.Green, s.nextButton.Variant); Assert.AreEqual(ButtonVariant.Yellow, s.doubleButton.Variant);
            var ad = WorldRect(s.adSlot.Rect); Assert.AreEqual(970f, ad.xMin - c.xMin, 0.5f); Assert.AreEqual(125f, c.yMax - ad.yMax, 0.5f);
        }

        [Test] public void Buttons_AreInTheRightPlaces_AndAtLeast100pxHighOrWide()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f) })
            {
                var loader = new FakeLoader(); var s = Make(loader, Three(), new EditorFakeRewardedAdService(), out _, w, h);
                var panel = WorldRect(s.panel.rectTransform);
                foreach (var b in new[] { s.homeButton, s.retryButton, s.nextButton })
                {
                    var r = WorldRect((RectTransform)b.transform);
                    Assert.Less(r.yMax, panel.yMin + 0.5f, "buttons are under the panel"); Assert.GreaterOrEqual(r.height / s.fit.Scale, 100f - 0.5f); Assert.GreaterOrEqual(r.yMin, -h / 2f - 0.01f, "on screen");
                }
                Assert.IsFalse(WorldRect((RectTransform)s.homeButton.transform).Overlaps(WorldRect((RectTransform)s.retryButton.transform))); Assert.IsFalse(WorldRect((RectTransform)s.retryButton.transform).Overlaps(WorldRect((RectTransform)s.nextButton.transform)));
                var dbl = WorldRect((RectTransform)s.doubleButton.transform); Assert.IsTrue(panel.Contains(new Vector2(dbl.xMin, dbl.yMin)) && panel.Contains(new Vector2(dbl.xMax, dbl.yMax)), "DOUBLE REWARD sits inside the panel");
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void AdSlot_MediumRectangle_900x750_KeepsAtLeast100pxFromEveryButton_OnBothSizes()
        {
            Assert.AreEqual(new Vector2(900, 750), AdSlot.SizeFor(AdSlotType.MediumRectangle)); Assert.AreEqual(100f, AdSlot.MinButtonGapMedium); Assert.AreEqual(90f, AdSlot.MinButtonGap);
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f), (2400f, 1080f) })
            {
                var s = Make(new FakeLoader(), Three(), new EditorFakeRewardedAdService(), out _, w, h);
                Assert.IsNotNull(s.adSlot); Assert.AreEqual(AdSlotType.MediumRectangle, s.adSlot.type); Assert.AreEqual(new Vector2(900, 750), s.adSlot.Rect.sizeDelta); Assert.AreEqual(1, s.GetComponentsInChildren<AdSlot>(true).Length, "one ad only");
                var ad = WorldRect(s.adSlot.Rect);
                var buttons = new List<RectTransform> { (RectTransform)s.homeButton.transform, (RectTransform)s.retryButton.transform, (RectTransform)s.nextButton.transform, (RectTransform)s.doubleButton.transform };
                float gap = AdGap.Nearest(ad, buttons, s.fit.Scale);
                Assert.GreaterOrEqual(gap, AdSlot.MinButtonGapMedium, $"gap {gap} between the ad and the nearest button at {w}x{h}");
                Assert.IsFalse(ad.Overlaps(WorldRect(s.panel.rectTransform)), "the ad does not cover the panel");
                var screen = new Rect(-w / 2f, -h / 2f, w, h); Assert.IsTrue(screen.Contains(new Vector2(ad.xMin, ad.yMin)) && screen.Contains(new Vector2(ad.xMax, ad.yMax)), "on screen");
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void Shimmer_OnlyNextAndDoubleReward_AtMostTwo_AndHonoursTheSwitch()
        {
            var s = Make(new FakeLoader(), Three());
            Assert.LessOrEqual(s.ShimmerCount, 2); Assert.AreEqual(Theme().shimmerEnabled ? 2 : 0, s.ShimmerCount);
            if (Theme().shimmerEnabled) { Assert.IsNotNull(s.nextButton.shimmer); Assert.IsNotNull(s.doubleButton.shimmer); }
            Assert.IsNull(s.homeButton.shimmer); Assert.IsNull(s.retryButton.shimmer);
            var t = Theme(); bool was = t.shimmerEnabled;
            try { t.shimmerEnabled = false; var off = Make(new FakeLoader(), Three()); Assert.AreEqual(0, off.ShimmerCount); }
            finally { t.shimmerEnabled = was; }
        }

        [Test] public void OneCanvas_NoLayoutGroups_UsesLevelCompleteBackground_WithTheDefaultOverlay()
        {
            var s = Make(new FakeLoader(), Three());
            Assert.AreEqual(0, s.GetComponentsInChildren<Canvas>(true).Length, "no extra canvas inside the screen"); Assert.AreEqual(0, s.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true).Length);
            Assert.IsNotNull(s.Background); Assert.AreEqual(BackgroundId.LevelComplete, s.Background.id); Assert.AreEqual(UIBackground.DefaultOverlayAlpha, s.Background.overlayAlpha, 0.001f);
        }

        [Test] public void NoTextRaycasts_AndOnlyTheButtonsTakeClicks()
        {
            var s = Make(new FakeLoader(), Three());
            foreach (var t in s.GetComponentsInChildren<TextMeshProUGUI>(true)) Assert.IsFalse(t.raycastTarget, t.name);
            foreach (var st in s.stars) Assert.IsFalse(st.raycastTarget); foreach (var sp in s.sparkles) Assert.IsFalse(sp.raycastTarget);
        }

        // ------------------------------------------------------------------ project wiring
        [Test] public void Scene_PrefabAndArt_ExistAndAreInBuildSettings()
        {
            Assert.AreEqual("LevelComplete", SceneNames.LevelComplete);
            var names = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => Path.GetFileNameWithoutExtension(x.path)).ToList();
            Assert.GreaterOrEqual(names.IndexOf(SceneNames.LevelComplete), 0, "LevelComplete is in the build settings");
            Assert.Greater(names.IndexOf(SceneNames.LevelComplete), names.IndexOf(SceneNames.LevelSelection)); Assert.GreaterOrEqual(names.IndexOf(SceneNames.GameWorld), 0);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/LevelCompleteScreen.prefab"));
            var art = LevelCompleteArt.Load(); Assert.IsNotNull(art); Assert.IsNotNull(art.starOn); Assert.IsNotNull(art.starOff); Assert.IsNotNull(art.banner); Assert.IsNotNull(art.row);
            Assert.IsNotNull(BackgroundLibrary.Get(BackgroundId.LevelComplete), "the LevelComplete background picture exists");
        }

        [Test] public void DebugKeyF8_OpensLevelComplete_AndMoodDropMovedOffF8()
        {
            Assert.AreNotEqual(DriveCommands.MoodDrop, DriveCommands.ShowLevelComplete);
            Assert.AreEqual(1 << 27, (int)DriveCommands.ShowLevelComplete);
            var src = File.ReadAllText("Assets/_Project/Scripts/Core/Input/InputService.cs");
            StringAssert.Contains("\"ShowLevelComplete\", \"<Keyboard>/f8\"", src); StringAssert.Contains("\"MoodDrop\", \"<Keyboard>/f10\"", src);
            var lm = File.ReadAllText("Assets/_Project/Scripts/Gameplay/LevelManager.cs");
            StringAssert.Contains("DriveCommands.ShowLevelComplete", lm); StringAssert.Contains("LevelResultFlow.ShowComplete", lm);
            Assert.Less(lm.IndexOf("if (!Debug.isDebugBuild || _input == null) return;"), lm.IndexOf("DriveCommands.ShowLevelComplete"), "the F8 handler sits behind the development-build check");
        }
    }
}
