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
using UnityEngine.UI;
using LevelResult = RealDrive.Results.LevelResult;
using FailReason = RealDrive.Results.FailReason;   // the mission job has its own FailReason in RealDrive.Levels

namespace RealDrive.Tests
{
    public class LevelFailedTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; int _slot;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_fail_" + Guid.NewGuid().ToString("N")); Reset(); }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            Reset();
        }
        static void Reset() { GameModeService.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null; LevelSession.BonusSeconds = 0; LevelResultSession.Clear(); Time.timeScale = 1f; }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        ProgressStore NewStore() => new ProgressStore(new SaveService(_dir), "progress_" + (++_slot));

        Transform Host(float w, float h)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        static LevelResult Lost(int level = 10, int coins = 80) => new LevelResult { levelNumber = level, passengersDelivered = 1, passengersTotal = 3, timeSeconds = 240f, moodPercent = 41f, coinsEarned = coins, stars = 2 /* must be ignored */ };

        LevelFailedScreen Make(FakeLoader loader, IRewardedAdService ads, out ProgressStore store, FailReason reason = FailReason.TimeUp, float w = 1920f, float h = 1080f, bool commit = true, LevelResult? res = null)
        {
            var r = res ?? Lost();
            LevelResultSession.Clear(); LevelResultSession.SetFailed(r, reason);
            store = NewStore();
            var s = LevelFailedScreen.Build(Theme(), Host(w, h)); s.Bind(r, reason, store, loader, ads, commit); s.fit.Apply();
            return s;
        }
        LevelFailedScreen Make(FakeLoader loader = null, IRewardedAdService ads = null, FailReason reason = FailReason.TimeUp) => Make(loader ?? new FakeLoader(), ads ?? new EditorFakeRewardedAdService(), out _, reason);

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        // ------------------------------------------------------------------ flow
        [Test] public void ShowFailed_StoresAFailedResultWithZeroStars_AndLoadsTheScene()
        {
            var loader = new FakeLoader(); Time.timeScale = 0f;
            Assert.IsTrue(LevelResultFlow.ShowFailed(Lost(), FailReason.Crashed, loader));
            Assert.AreEqual(SceneNames.LevelFailed, loader.Loaded); Assert.AreEqual("LevelFailed", SceneNames.LevelFailed);
            Assert.IsTrue(LevelResultSession.Has); Assert.IsTrue(LevelResultSession.Failed); Assert.AreEqual(FailReason.Crashed, LevelResultSession.Reason);
            Assert.AreEqual(0, LevelResultSession.Result.stars, "a lost level has no stars"); Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(LevelResultSession.Saved, "nothing is saved until the screen is shown");
            Assert.IsFalse(LevelResultFlow.ShowFailed(Lost(99), FailReason.TimeUp, new FakeLoader()), "invalid level");
        }

        [Test] public void FailedResult_DoesNotTouchStarsOrUnlocks_AndCoinsAreAddedOnce()
        {
            var store = NewStore(); var lp = new LevelProgressService(store);
            lp.SetResult(1, 3); lp.SetResult(2, 1);
            int stars2 = lp.StarsFor(2), unlocked = lp.HighestUnlocked, total = lp.TotalStars; int coins0 = store.Coins;
            var r = Lost(2, 80);
            LevelResultSession.SetFailed(r, FailReason.TimeUp);
            Assert.IsTrue(LevelResultFlow.Commit(store)); Assert.IsFalse(LevelResultFlow.Commit(store), "once");
            Assert.AreEqual(coins0 + 80, store.Coins); Assert.AreEqual(stars2, lp.StarsFor(2)); Assert.AreEqual(unlocked, lp.HighestUnlocked); Assert.AreEqual(total, lp.TotalStars);
            Assert.AreEqual(0, lp.StarsFor(3), "the next level did not change");
            // a level never played stays untouched
            var fresh = NewStore(); LevelResultSession.SetFailed(Lost(1, 40), FailReason.MoodZero); LevelResultFlow.Commit(fresh);
            Assert.AreEqual(0, new LevelProgressService(fresh).StarsFor(1)); Assert.AreEqual(1, new LevelProgressService(fresh).HighestUnlocked); Assert.AreEqual(40, fresh.Coins);
        }

        [Test] public void ShowingTheScreen_CommitsCoinsOnce_EvenWhenBoundAgain()
        {
            var s = Make(new FakeLoader(), new EditorFakeRewardedAdService(), out var store);
            Assert.AreEqual(80, store.Coins);
            s.Bind(Lost(), FailReason.TimeUp, store, new FakeLoader(), new EditorFakeRewardedAdService(), true);
            Assert.AreEqual(80, store.Coins, "re-binding does not pay again"); Assert.AreEqual(0, new LevelProgressService(store).StarsFor(10));
        }

        [Test] public void Headline_FollowsTheReason()
        {
            Assert.AreEqual("TIME IS UP!", LevelResultFlow.HeadlineFor(FailReason.TimeUp));
            Assert.AreEqual("PASSENGER GOT ANGRY!", LevelResultFlow.HeadlineFor(FailReason.MoodZero));
            Assert.AreEqual("TOO MANY CRASHES!", LevelResultFlow.HeadlineFor(FailReason.Crashed));
            foreach (var reason in new[] { FailReason.TimeUp, FailReason.MoodZero, FailReason.Crashed })
            {
                var s = Make(null, null, reason);
                Assert.AreEqual(LevelResultFlow.HeadlineFor(reason), s.headline.text);
                Assert.AreEqual("YOU DELIVERED 1 OF 3 PASSENGERS. TRY AGAIN!", s.subLine.text);
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void Texts_Banner_Rows_AndCoinCountUp()
        {
            var s = Make(); s.FinishAnimations();
            Assert.AreEqual("LEVEL FAILED", s.bannerText.text); Assert.AreEqual("1 / 3", s.passengersValue.text); Assert.AreEqual("4:00", s.timeValue.text); Assert.AreEqual("41%", s.moodValue.text); Assert.AreEqual("+80", s.coinsValue.text);
            Assert.AreEqual(Color.white, s.bannerText.color);
            var rows = s.GetComponentsInChildren<TextMeshProUGUI>(true).Where(t => t.name == "Label" && t.transform.parent.name.StartsWith("Row")).Select(t => t.text).ToArray();
            CollectionAssert.AreEqual(new[] { "PASSENGERS DELIVERED", "TIME", "PASSENGER MOOD", "COINS EARNED" }, rows);
        }

        [Test] public void Animation_StarsDropInWithin03s_AndCoinsCountUpOver06s_ThenTheComponentStops()
        {
            Assert.AreEqual(0f, LevelFailedScreen.DropProgress(0, 0f)); Assert.AreEqual(1f, LevelFailedScreen.DropProgress(0, 0.3f)); Assert.AreEqual(0f, LevelFailedScreen.DropProgress(2, 0.05f));
            Assert.AreEqual(0.3f, LevelFailedScreen.DropSeconds); Assert.AreEqual(0.6f, LevelFailedScreen.CountSeconds);
            Assert.AreEqual(0, LevelFailedScreen.CountValue(80, 0.2f), "coins wait for the stars"); Assert.AreEqual(80, LevelFailedScreen.CountValue(80, 0.9f)); Assert.Less(LevelFailedScreen.CountValue(80, 0.6f), 80);
            var s = Make();
            Assert.IsTrue(s.Animating); Assert.AreEqual(0, s.CoinsShown, "starts at +0");
            foreach (var st in s.stars) Assert.AreEqual(0f, st.color.a, 0.001f);
            s.Advance(0.1f); Assert.Greater(s.stars[0].color.a, 0f); Assert.Less(s.stars[0].color.a, 1f);
            Assert.IsTrue(s.Advance(0.3f)); Assert.IsFalse(s.Advance(1f)); Assert.IsFalse(s.Animating);
            foreach (var st in s.stars) Assert.AreEqual(1f, st.color.a, 0.001f);
            Assert.AreEqual("+80", s.coinsValue.text);
        }

        [Test] public void StarsAreThreeBigEmptyStars_NoGlow_NoSparkle_SameSizesAsComplete()
        {
            var s = Make(); s.FinishAnimations(); var art = LevelCompleteArt.Load();
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(art.starOff, s.stars[i].sprite); Assert.AreEqual(LevelCompleteScreen.StarSizeOf(i), s.stars[i].rectTransform.sizeDelta); Assert.AreEqual(LevelCompleteScreen.StarSizeOf(i), LevelFailedScreen.StarSizeOf(i));
                Assert.AreEqual(LevelCompleteScreen.StarAngle(i), s.stars[i].rectTransform.localEulerAngles.z > 180f ? s.stars[i].rectTransform.localEulerAngles.z - 360f : s.stars[i].rectTransform.localEulerAngles.z, 0.01f);
            }
            Assert.AreEqual(170f, LevelFailedScreen.SideStarSize.x); Assert.AreEqual(210f, LevelFailedScreen.CentreStarSize.x);
            Assert.AreEqual(0, s.GetComponentsInChildren<Image>(true).Count(i => i.name.StartsWith("Glow") || i.name.StartsWith("Sparkle")));
        }

        // ------------------------------------------------------------------ buttons
        [Test] public void Retry_LoadsTheGame_ForTheSameLevel()
        {
            var loader = new FakeLoader(); var s = Make(loader, new EditorFakeRewardedAdService(), out _);
            Assert.IsTrue(s.Retry());
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target); Assert.AreEqual(10, LevelSession.CurrentLevel); Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current); Assert.AreEqual(0, LevelSession.BonusSeconds);
            Assert.AreEqual(SceneNames.GameWorld, LevelResultFlow.GameTarget);
        }

        [Test] public void Home_AndAndroidBack_GoToTheMainMenu()
        {
            var loader = new FakeLoader(); var s = Make(loader, new EditorFakeRewardedAdService(), out _);
            Assert.IsTrue(s.Home()); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target); Assert.AreEqual(SceneNames.MainMenu, LevelResultFlow.HomeTarget);
            var loader2 = new FakeLoader(); var s2 = Make(loader2, new EditorFakeRewardedAdService(), out _); LoadingFlow.Target = "";
            Assert.IsTrue(s2.OnBack()); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target); Assert.AreEqual(1, loader2.Calls);
        }

        [Test] public void Continue_AfterTheAd_SetsBonusSecondsTo60Once_LoadsTheGame_AndHidesTheButton()
        {
            var loader = new FakeLoader(); var ads = new EditorFakeRewardedAdService(); int raised = 0, lvl = 0, bonus = 0;
            Action<int, int> hook = (l, b) => { raised++; lvl = l; bonus = b; };
            LevelResultFlow.ContinueGranted += hook;
            try
            {
                var s = Make(loader, ads, out _);
                Assert.IsTrue(s.ContinueVisible); Assert.AreEqual(0, LevelSession.BonusSeconds);
                Assert.IsTrue(s.RequestContinue()); Assert.IsTrue(s.AdPending); Assert.AreEqual(0, LevelSession.BonusSeconds, "no reward before the ad is watched");
                Assert.IsFalse(s.RequestContinue(), "one ad at a time");
                ads.Tick(0.5f); Assert.AreEqual(0, raised);
                ads.Tick(0.6f);
                Assert.AreEqual(1, raised); Assert.AreEqual(10, lvl); Assert.AreEqual(60, bonus); Assert.AreEqual(60, LevelSession.BonusSeconds); Assert.AreEqual(60, LevelResultFlow.ContinueBonusSeconds);
                Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target); Assert.AreEqual(10, LevelSession.CurrentLevel);
                Assert.IsFalse(s.ContinueVisible, "hidden after one use"); Assert.IsFalse(s.AdPending);
                Assert.IsFalse(s.RequestContinue(), "one use per failure"); Assert.IsFalse(LevelResultFlow.ContinueRequested(10, 60, loader)); Assert.AreEqual(1, raised);
                LevelSession.BonusSeconds = 0;   // the game would have consumed it
                Assert.IsFalse(LevelResultFlow.ContinueRequested(10, 60, loader)); Assert.AreEqual(0, LevelSession.BonusSeconds, "a second call does not set it again");
                s.Bind(Lost(), FailReason.TimeUp, NewStore(), loader, ads, false); Assert.IsFalse(s.ContinueVisible, "still hidden after a re-bind");
            }
            finally { LevelResultFlow.ContinueGranted -= hook; }
        }

        [Test] public void Continue_FailedAd_LeavesItUsable_AndOtherButtonsAreIgnoredWhileTheAdRuns()
        {
            var loader = new FakeLoader(); var s = Make(loader, new EditorFakeRewardedAdService(), out _);
            s.RequestContinue(); Assert.IsFalse(s.Home()); Assert.IsFalse(s.Retry()); Assert.AreEqual(0, loader.Calls);
            var s2 = Make(new FakeLoader(), new FailingAds(), out _);
            Assert.IsFalse(s2.RequestContinue()); Assert.IsFalse(s2.AdPending); Assert.IsTrue(s2.ContinueVisible); Assert.IsTrue(s2.continueButton.Interactable); Assert.AreEqual(0, LevelSession.BonusSeconds);
        }
        sealed class FailingAds : IRewardedAdService
        {
            public bool IsAvailable => true; public bool IsShowing => false; public void Tick(float dt) { }
            public bool Show(Action onRewarded, Action onFailed) { onFailed?.Invoke(); return false; }
        }

        [Test] public void Continue_IsShownForEveryReason_ButHiddenWithoutAnAdService()
        {
            foreach (var reason in new[] { FailReason.TimeUp, FailReason.MoodZero, FailReason.Crashed })
            {
                var s = Make(new FakeLoader(), new EditorFakeRewardedAdService(), out _, reason); Assert.IsTrue(s.ContinueVisible, reason.ToString());
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
            var none = Make(new FakeLoader(), new NoRewardedAdService(), out _); Assert.IsFalse(none.ContinueVisible);
            Assert.IsFalse(none.RequestContinue()); Assert.AreEqual(0, LevelSession.BonusSeconds);
            var nul = Make(new FakeLoader(), null, out _); Assert.IsFalse(nul.ContinueVisible);
        }

        [Test] public void Retry_AndPlay_ResetTheBonusSeconds()
        {
            LevelSession.BonusSeconds = 60; Assert.IsTrue(LevelResultFlow.OnRetry(4, new FakeLoader())); Assert.AreEqual(0, LevelSession.BonusSeconds);
            LevelSession.BonusSeconds = 60; Assert.IsTrue(LevelSelectionFlow.OnPlay(4, new FakeLoader())); Assert.AreEqual(0, LevelSession.BonusSeconds);
        }

        // ------------------------------------------------------------------ layout
        [Test] public void Layout_FollowsTheReferenceGeometry()
        {
            var s = Make();
            Assert.AreEqual(new Vector2(40f, 80f), LevelFailedScreen.PanelPosition); Assert.AreEqual(new Vector2(800f, 800f), s.panel.rectTransform.sizeDelta);
            Assert.AreEqual(new Vector2(160f, 46f), LevelFailedScreen.BannerPosition); Assert.AreEqual(new Vector2(560f, 100f), s.banner.rectTransform.sizeDelta);
            Assert.AreEqual(new Vector2(600f, 80f), s.continueButton.GetComponent<RectTransform>().sizeDelta);
            Assert.AreEqual(LevelFailedScreen.PanelPosition.y + LevelFailedScreen.PanelSize.y - 100f, LevelFailedScreen.ContinuePosition.y, "PanelBottom - 100");
            Assert.AreEqual(new Vector2(150f, 100f), s.homeButton.GetComponent<RectTransform>().sizeDelta); Assert.AreEqual(new Vector2(560f, 100f), s.retryButton.GetComponent<RectTransform>().sizeDelta);
            Assert.GreaterOrEqual(LevelFailedScreen.ButtonsTop, LevelFailedScreen.PanelPosition.y + LevelFailedScreen.PanelSize.y, "HOME / RETRY are below the panel");
            for (int i = 0; i < 4; i++) { Assert.AreEqual(54f, LevelFailedScreen.RowSize.y); if (i > 0) Assert.Greater(LevelFailedScreen.RowY(i) - LevelFailedScreen.RowY(i - 1), LevelFailedScreen.RowSize.y); }
            Assert.Less(LevelFailedScreen.RowY(3) + 54f, LevelFailedScreen.ContinuePosition.y, "rows end above the gold button");
            Assert.AreEqual(new Vector2(970f, 125f), LevelFailedScreen.AdPosition);
        }

        [Test] public void AdSlot_MediumRectangle_KeepsAtLeast100pxFromEveryButton_OnThreeSizes()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f), (2400f, 1080f) })
            {
                var s = Make(new FakeLoader(), new EditorFakeRewardedAdService(), out _, FailReason.TimeUp, w, h);
                Assert.AreEqual(AdSlotType.MediumRectangle, s.adSlot.type); Assert.AreEqual(new Vector2(900, 750), s.adSlot.Rect.sizeDelta); Assert.AreEqual(1, s.GetComponentsInChildren<AdSlot>(true).Length, "one ad only");
                var ad = WorldRect(s.adSlot.Rect);
                var buttons = new List<RectTransform> { (RectTransform)s.homeButton.transform, (RectTransform)s.retryButton.transform, (RectTransform)s.continueButton.transform };
                float gap = AdGap.Nearest(ad, buttons, s.fit.Scale);
                Assert.GreaterOrEqual(gap, AdSlot.MinButtonGapMedium, $"gap {gap} between the ad and the nearest button at {w}x{h}");
                var screen = new Rect(-w / 2f, -h / 2f, w, h); Assert.IsTrue(screen.Contains(new Vector2(ad.xMin, ad.yMin)) && screen.Contains(new Vector2(ad.xMax, ad.yMax)), "on screen");
                // everything stays on screen
                foreach (var b in buttons) { var r = WorldRect(b); Assert.IsTrue(screen.Contains(new Vector2(r.xMin, r.yMin)) && screen.Contains(new Vector2(r.xMax, r.yMax)), b.name + " on screen at " + w + "x" + h); }
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void Shimmer_OnlyRetryAndContinue_AtMostTwo_AndHonoursTheSwitch()
        {
            var s = Make();
            Assert.LessOrEqual(s.ShimmerCount, 2); Assert.AreEqual(Theme().shimmerEnabled ? 2 : 0, s.ShimmerCount);
            if (Theme().shimmerEnabled) { Assert.IsNotNull(s.retryButton.shimmer); Assert.IsNotNull(s.continueButton.shimmer); }
            Assert.IsNull(s.homeButton.shimmer);
            var t = Theme(); bool was = t.shimmerEnabled;
            try { t.shimmerEnabled = false; var off = Make(); Assert.AreEqual(0, off.ShimmerCount); }
            finally { t.shimmerEnabled = was; }
        }

        [Test] public void OneCanvas_NoLayoutGroups_UsesLevelFailedBackground_NoTextRaycasts()
        {
            var s = Make();
            Assert.AreEqual(0, s.GetComponentsInChildren<Canvas>(true).Length); Assert.AreEqual(0, s.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true).Length);
            Assert.IsNotNull(s.Background); Assert.AreEqual(BackgroundId.LevelFailed, s.Background.id); Assert.AreEqual(UIBackground.DefaultOverlayAlpha, s.Background.overlayAlpha, 0.001f);
            foreach (var t in s.GetComponentsInChildren<TextMeshProUGUI>(true)) Assert.IsFalse(t.raycastTarget, t.name);
            foreach (var st in s.stars) Assert.IsFalse(st.raycastTarget);
        }

        [Test] public void RedBanner_IsPainted_AndTheScreenReusesTheCompleteArt()
        {
            var art = LevelCompleteArt.Load(); Assert.IsNotNull(art); Assert.IsNotNull(art.bannerRed); Assert.AreEqual(art.banner.rect.size, art.bannerRed.rect.size);
            var s = Make(); Assert.AreEqual(art.bannerRed, s.banner.sprite);
            var tex = UiKitPaint_Red(); Assert.Greater(tex.r, tex.g * 2f, "banner is red");
        }
        static Color UiKitPaint_Red()
        {
            var sp = LevelCompleteArt.Load().bannerRed; var tex = sp.texture; var path = AssetDatabase.GetAssetPath(tex);
            var t2 = new Texture2D(2, 2); t2.LoadImage(File.ReadAllBytes(path)); var c = t2.GetPixel(t2.width / 2, t2.height * 3 / 10); UnityEngine.Object.DestroyImmediate(t2); return c;
        }

        // ------------------------------------------------------------------ project wiring
        [Test] public void Scene_PrefabAreInBuildSettings_AfterLevelComplete()
        {
            var names = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => Path.GetFileNameWithoutExtension(x.path)).ToList();
            Assert.GreaterOrEqual(names.IndexOf(SceneNames.LevelFailed), 0); Assert.Greater(names.IndexOf(SceneNames.LevelFailed), names.IndexOf(SceneNames.LevelComplete)); Assert.GreaterOrEqual(names.IndexOf(SceneNames.GameWorld), 0);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/LevelFailedScreen.prefab"));
            Assert.IsNotNull(BackgroundLibrary.Get(BackgroundId.LevelFailed), "the LevelFailed background picture exists");
        }

        [Test] public void DebugKeyF9_OpensLevelFailed_AndNavigationDebugMovedToF4()
        {
            Assert.AreNotEqual(DriveCommands.NavDebug, DriveCommands.ShowLevelFailed); Assert.AreEqual(1 << 28, (int)DriveCommands.ShowLevelFailed);
            var src = File.ReadAllText("Assets/_Project/Scripts/Core/Input/InputService.cs");
            StringAssert.Contains("\"ShowLevelFailed\", \"<Keyboard>/f9\"", src); StringAssert.Contains("\"NavDebug\", \"<Keyboard>/f4\"", src);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(src, "<Keyboard>/f9").Count, "F9 has one action");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(src, "<Keyboard>/f4\"").Count, "F4 has one action");
            var lm = File.ReadAllText("Assets/_Project/Scripts/Gameplay/LevelManager.cs");
            StringAssert.Contains("DriveCommands.ShowLevelFailed", lm); StringAssert.Contains("LevelResultFlow.ShowFailed", lm);
            Assert.Less(lm.IndexOf("if (!Debug.isDebugBuild || _input == null) return;"), lm.IndexOf("DriveCommands.ShowLevelFailed"), "the F9 handler sits behind the development-build check");
        }

        [Test] public void SampleFailedResult_IsAFailureForEveryLevel()
        {
            for (int l = 1; l <= LevelResultFlow.LastLevel; l++)
            {
                var r = LevelResultFlow.SampleFailedResult(l); Assert.AreEqual(l, r.levelNumber); Assert.Less(r.passengersDelivered, r.passengersTotal + 1); Assert.AreEqual(0, r.stars); Assert.Greater(r.coinsEarned, 0);
                Assert.AreEqual(0, StarRating.For(new LevelResult { levelNumber = l, passengersDelivered = 0, passengersTotal = r.passengersTotal, moodPercent = 100f, timeSeconds = 1f }));
            }
        }
    }
}
