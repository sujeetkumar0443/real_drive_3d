using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class LevelSelectionTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_lvl_" + Guid.NewGuid().ToString("N")); GameModeService.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            GameModeService.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null;
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        int _slot;
        ProgressStore NewStore() => new ProgressStore(new SaveService(_dir), "progress_" + (++_slot));

        Transform Host(float w, float h)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        /// <summary>Screen for a profile whose current level is `current` (levels below get the stars from `starsFor`, default 3).</summary>
        LevelSelectionScreen Make(FakeLoader loader, int current, Func<int, int> starsFor = null, float w = 1920f, float h = 1080f)
        {
            var store = NewStore(); var lp = new LevelProgressService(store);
            for (int i = 1; i < current; i++) lp.SetResult(i, starsFor != null ? starsFor(i) : 3);
            var s = LevelSelectionScreen.Build(Theme(), Host(w, h)); s.Bind(lp, 12450, loader); s.fit.Apply();
            return s;
        }

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        // ------------------------------------------------------------------ data
        [Test] public void Catalog_Has20UniqueLevels_WithValidData()
        {
            Assert.AreEqual(20, LevelInfoCatalog.Count);
            var names = new HashSet<string>(); var ids = new HashSet<string>();
            for (int n = 1; n <= 20; n++)
            {
                var l = LevelInfoCatalog.Get(n);
                Assert.AreEqual(n, l.number); Assert.IsFalse(string.IsNullOrWhiteSpace(l.name), "name " + n);
                Assert.IsTrue(l.passengerCount >= 1 && l.passengerCount <= 3, "passengers " + n); Assert.Greater(l.timeLimitSeconds, 0, "time " + n);
                Assert.IsTrue(names.Add(l.name), "duplicate name " + l.name); Assert.IsTrue(ids.Add(l.Id), "duplicate id " + l.Id);
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => LevelInfoCatalog.Get(0)); Assert.Throws<ArgumentOutOfRangeException>(() => LevelInfoCatalog.Get(21));
            Assert.AreEqual("4:00", new LevelInfo(9, "X", 3, 240).TimeText); Assert.AreEqual("1:05", new LevelInfo(1, "X", 1, 65).TimeText);
        }

        [Test] public void Catalog_Levels1To20_MatchTheMissionAssets()
        {
            for (int n = 1; n <= 20; n++)
            {
                var def = AssetDatabase.LoadAssetAtPath<LevelDefinition>($"Assets/_Project/Data/Levels/Level_{n:00}.asset"); Assert.IsNotNull(def, "asset " + n);
                var info = LevelInfoCatalog.From(Resources.Load<LevelCatalog>("LevelCatalog"))[n - 1];   // the first city; MegaCityTests checks the other one
                Assert.AreEqual(def.title.ToUpperInvariant(), info.name); Assert.AreEqual(def.levelId, info.Id); Assert.AreEqual(def.TripCount, info.passengerCount, "passengers " + n);
                Assert.AreEqual(Mathf.RoundToInt(def.trips.Sum(t => t.timeLimit)), info.timeLimitSeconds, 1.01f, "time " + n);
            }
        }

        [Test] public void Progress_NewProfile_Level1Unlocked_NoStars()
        {
            var p = new LevelProgressService(NewStore());
            Assert.AreEqual(1, p.HighestUnlocked); Assert.AreEqual(0, p.TotalStars); Assert.AreEqual(60, LevelProgressService.MaxStars);
            for (int n = 1; n <= 20; n++) Assert.AreEqual(0, p.StarsFor(n));
        }

        [Test] public void Progress_KeepsBestStars_UnlocksNext_AndCountsTotal()
        {
            var p = new LevelProgressService(NewStore());
            p.SetResult(1, 2); Assert.AreEqual(2, p.StarsFor(1)); Assert.AreEqual(2, p.HighestUnlocked);
            p.SetResult(1, 1); Assert.AreEqual(2, p.StarsFor(1), "a worse replay keeps the best");
            p.SetResult(1, 3); Assert.AreEqual(3, p.StarsFor(1));
            p.SetResult(2, 0); Assert.AreEqual(0, p.StarsFor(2)); Assert.AreEqual(2, p.HighestUnlocked, "0 stars unlock nothing");
            p.SetResult(2, 1); p.SetResult(3, 3); Assert.AreEqual(4, p.HighestUnlocked); Assert.AreEqual(7, p.TotalStars);
            p.SetResult(1, 3); Assert.AreEqual(4, p.HighestUnlocked, "replaying an old level never lowers the unlock");
            p.SetResult(0, 3); p.SetResult(21, 3); p.SetResult(4, 99); Assert.AreEqual(3, p.StarsFor(4), "invalid levels ignored, stars clamped");
            p.SetResult(20, 3); Assert.AreEqual(20, p.HighestUnlocked, "never above level 20");
        }

        [Test] public void Progress_IsSavedPerProfile_AndResetClearsIt()
        {
            var save = new SaveService(_dir);
            var a = new LevelProgressService(new ProgressStore(save, "progress")); var b = new LevelProgressService(new ProgressStore(save, "progress_2"));
            a.SetResult(1, 3); a.SetResult(2, 2);
            Assert.AreEqual(3, new LevelProgressService(new ProgressStore(save, "progress")).HighestUnlocked, "survives a restart");
            Assert.AreEqual(5, new LevelProgressService(new ProgressStore(save, "progress")).TotalStars);
            Assert.AreEqual(1, b.HighestUnlocked); Assert.AreEqual(0, b.TotalStars, "other profile untouched");
            var store = new ProgressStore(save, "progress"); store.Reset();   // F7
            var again = new LevelProgressService(new ProgressStore(save, "progress")); Assert.AreEqual(1, again.HighestUnlocked); Assert.AreEqual(0, again.TotalStars);
        }

        [Test] public void Progress_StarsFromTheRealGame_ShowUpAndUnlock()
        {
            var store = NewStore(); store.Record(AssetDatabase.LoadAssetAtPath<LevelDefinition>("Assets/_Project/Data/Levels/Level_01.asset"), ScriptableObject.CreateInstance<MoodSettings>(), new LevelResult { success = true, averageMood = 90f, totalTime = 10f, totalLimit = 80f }, out int stars, out _);
            var p = new LevelProgressService(store); Assert.AreEqual(stars, p.StarsFor(1)); Assert.AreEqual(2, p.HighestUnlocked);
        }

        [Test] public void LevelState_Classification()
        {
            var p = new LevelProgressService(NewStore());
            for (int i = 1; i <= 8; i++) p.SetResult(i, 2);   // highest = 9
            for (int n = 1; n <= 8; n++) Assert.AreEqual(LevelState.Completed, p.StateOf(n), "level " + n);
            Assert.AreEqual(LevelState.Current, p.StateOf(9));
            for (int n = 10; n <= 20; n++) Assert.AreEqual(LevelState.Locked, p.StateOf(n), "level " + n);
        }

        // ------------------------------------------------------------------ flow
        [Test] public void ModeSelection_TaxiOpensLevelSelection_FreeRoamStillOpensTheGame()
        {
            var l = new FakeLoader();
            Assert.AreEqual(SceneNames.LevelSelection, ModeSelectionFlow.TargetFor(GameMode.TaxiMissions)); Assert.AreEqual(SceneNames.GameWorld, ModeSelectionFlow.TargetFor(GameMode.FreeRoam));
            Assert.IsTrue(ModeSelectionFlow.OnModeChosen(GameMode.TaxiMissions, l)); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.LevelSelection, LoadingFlow.Target);
            Assert.IsTrue(ModeSelectionFlow.OnModeChosen(GameMode.FreeRoam, l)); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target); Assert.AreEqual(0, LevelSession.CurrentLevel);
        }

        [Test] public void Back_AndAndroidBack_GoToModeSelection()
        {
            Assert.AreEqual(SceneNames.ModeSelection, LevelSelectionFlow.BackTarget);
            var l = new FakeLoader(); var s = Make(l, 9);
            s.backButton.Click(); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.ModeSelection, LoadingFlow.Target);
            LoadingFlow.Target = ""; Assert.IsTrue(s.OnBack()); Assert.AreEqual(SceneNames.ModeSelection, LoadingFlow.Target);
        }

        [Test] public void Play_StoresTheLevel_AndLoadsWorldTest()
        {
            var l = new FakeLoader(); var s = Make(l, 9);
            Assert.AreEqual(9, s.SelectedLevel); Assert.IsTrue(s.Select(7)); Assert.AreEqual(7, s.SelectedLevel);
            s.playButton.Click();
            Assert.AreEqual(7, LevelSession.CurrentLevel); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target); Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current);
        }

        [Test] public void SceneAndPrefab_ExistInBuildSettings_AfterModeSelection()
        {
            var names = EditorBuildSettings.scenes.Select(x => Path.GetFileNameWithoutExtension(x.path)).ToList();
            Assert.Greater(names.IndexOf(SceneNames.LevelSelection), names.IndexOf(SceneNames.ModeSelection)); Assert.GreaterOrEqual(names.IndexOf(SceneNames.ModeSelection), 0);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/LevelSelectionScreen.prefab"));
        }

        // ------------------------------------------------------------------ screen
        [Test] public void StartsOnThePageOfTheCurrentLevel_WithItSelected()
        {
            var a = Make(new FakeLoader(), 1); Assert.AreEqual(0, a.Page); Assert.AreEqual(1, a.SelectedLevel);
            var b = Make(new FakeLoader(), 9); Assert.AreEqual(0, b.Page); Assert.AreEqual(9, b.SelectedLevel);
            var c = Make(new FakeLoader(), 10); Assert.AreEqual(0, c.Page);
            var d = Make(new FakeLoader(), 11); Assert.AreEqual(1, d.Page); Assert.AreEqual(11, d.SelectedLevel); Assert.AreEqual(11, d.badges[0].Level);
            var e = Make(new FakeLoader(), 14); Assert.AreEqual(1, e.Page); Assert.AreEqual(14, e.BadgeFor(14).Level); Assert.AreEqual(LevelState.Current, e.BadgeFor(14).State);
        }

        [Test] public void BadgeStates_AndLooks()
        {
            var s = Make(new FakeLoader(), 9, n => n % 3 == 0 ? 2 : 3);
            var art = SlantArt.Load(); Assert.IsNotNull(art.hexDone); Assert.IsNotNull(art.hexCurrent); Assert.IsNotNull(art.hexLocked); Assert.IsNotNull(art.hexSelect);
            var done = s.BadgeFor(8); var cur = s.BadgeFor(9); var locked = s.BadgeFor(10);
            Assert.AreEqual(LevelState.Completed, done.State); Assert.AreSame(art.hexDone, done.face.sprite); Assert.IsTrue(done.number.gameObject.activeSelf); Assert.AreEqual("8", done.number.text); Assert.IsFalse(done.lockIcon.gameObject.activeSelf);
            Assert.AreEqual(LevelState.Current, cur.State); Assert.AreSame(art.hexCurrent, cur.face.sprite); Assert.IsTrue(cur.taxi.gameObject.activeSelf); Assert.IsTrue(cur.rings.All(x => x.gameObject.activeSelf)); Assert.IsFalse(done.rings.Any(x => x.gameObject.activeSelf));
            Assert.AreEqual(LevelBadgeView.NormalSize.x * LevelBadgeView.CurrentScale, cur.Rect.sizeDelta.x, 0.01f); Assert.AreEqual(LevelBadgeView.NormalSize, done.Rect.sizeDelta);
            Assert.AreEqual(LevelState.Locked, locked.State); Assert.AreSame(art.hexLocked, locked.face.sprite); Assert.IsTrue(locked.lockIcon.gameObject.activeSelf); Assert.IsFalse(locked.number.gameObject.activeSelf); Assert.IsFalse(locked.taxi.gameObject.activeSelf);
            Assert.IsFalse(done.taxi.gameObject.activeSelf);
            Assert.AreEqual(1, s.badges.Count(b => b.taxi.gameObject.activeSelf), "one taxi");
            Assert.IsTrue(cur.selectRing.gameObject.activeSelf, "default selection = current"); Assert.IsFalse(done.selectRing.gameObject.activeSelf);
            Assert.AreEqual(2, Gold(s.BadgeFor(6).stars), "level 6 has 2 gold stars");
        }

        [Test] public void TappingCompletedSelects_TappingLockedIsRejected()
        {
            var s = Make(new FakeLoader(), 9);
            s.BadgeFor(5).button.Click(); Assert.AreEqual(5, s.SelectedLevel); Assert.IsTrue(s.BadgeFor(5).selectRing.gameObject.activeSelf); Assert.IsFalse(s.BadgeFor(9).selectRing.gameObject.activeSelf);
            StringAssert.Contains("LEVEL 5", s.levelText.text); Assert.IsFalse(s.toast.IsShowing);
            s.BadgeFor(10).button.Click();
            Assert.AreEqual(5, s.SelectedLevel, "selection unchanged"); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("COMPLETE THE PREVIOUS LEVEL", s.toast.text.text);
            Assert.IsFalse(s.Select(15)); Assert.AreEqual(5, s.SelectedLevel); Assert.IsFalse(s.Select(0)); Assert.IsFalse(s.Select(21));
            s.BadgeFor(9).button.Click(); Assert.AreEqual(9, s.SelectedLevel);
        }

        [Test] public void InfoPanel_ShowsTheSelectedLevel_AndPlayIsEnabled()
        {
            var s = Make(new FakeLoader(), 9, n => n == 8 ? 2 : 3);
            var texts = s.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.text).ToList();
            foreach (var want in new[] { "SELECT LEVEL", "LEVEL 9", "BEST", "PLAY", "12,450", "23/60" }) Assert.Contains(want, texts, want);
            Assert.AreEqual("DUSK DOUBLES", s.nameText.text); Assert.AreEqual("2", s.passengersText.text); Assert.AreEqual(SceneNames.UseMegaCity ? "8:45" : "5:55", s.timeText.text);
            Assert.AreEqual("23/60", s.starsText.text);
            Assert.IsTrue(s.playButton.Interactable);
            s.Select(8); Assert.AreEqual("LEVEL 8", s.levelText.text); Assert.AreEqual(2, Gold(s.bestStars), "best stars of level 8");
            var one = Make(new FakeLoader(), 1); Assert.AreEqual("MORNING FARE", one.nameText.text); Assert.AreEqual("1", one.passengersText.text); Assert.AreEqual(SceneNames.UseMegaCity ? "1:20" : "1:40", one.timeText.text); Assert.AreEqual("0/60", one.starsText.text);
        }

        static int Gold(UnityEngine.UI.Image[] stars) => stars.Count(x => x.sprite == SlantArt.Load().starGold);
        static int Empty(UnityEngine.UI.Image[] stars) => stars.Count(x => x.sprite == SlantArt.Load().starEmpty);

        [Test] public void Stars_NeverPlayed_NoGoldAnywhere()
        {
            var s = Make(new FakeLoader(), 1);
            Assert.IsNotNull(SlantArt.Load().starEmpty); Assert.AreNotSame(SlantArt.Load().starGold, SlantArt.Load().starEmpty);
            Assert.AreEqual(3, Empty(s.bestStars), "BEST row"); Assert.AreEqual(3, Empty(s.BadgeFor(1).stars), "under level 1");
            Assert.AreEqual(0, s.badges.Sum(b => Gold(b.stars))); Assert.AreEqual("0/60", s.starsText.text);
        }

        [Test] public void Stars_OneTwoThree_ShowExactlyTheEarnedGold([Values(1, 2, 3)] int earned)
        {
            var s = Make(new FakeLoader(), 2, n => earned);
            s.Select(1);
            foreach (var row in new[] { s.bestStars, s.BadgeFor(1).stars }) { Assert.AreEqual(earned, Gold(row)); Assert.AreEqual(3 - earned, Empty(row)); }
            s.Select(2); Assert.AreEqual(3, Empty(s.bestStars), "the current level is not played yet: the row is cleared again");
        }

        [Test] public void Stars_CounterEqualsTheSumOfTheStarsShown()
        {
            var s = Make(new FakeLoader(), 14, n => 1 + n % 3);
            int shown = 0;
            for (int page = 0; page < LevelSelectionFlow.PageCount; page++)
            {
                s.ShowPage(page);
                shown += s.badges.Where(b => b.stars[0].transform.parent.gameObject.activeSelf).Sum(b => Gold(b.stars));
            }
            Assert.Greater(shown, 0); Assert.AreEqual(shown + "/60", s.starsText.text);
        }

        [Test] public void NewArt_IsUsed_AndPlayIsGreyWhenDisabled()
        {
            var s = Make(new FakeLoader(), 1); var art = SlantArt.Load();
            foreach (var b in new[] { s.backButton, s.prevButton, s.nextButton }) Assert.AreSame(art.glass, b.GetComponent<UnityEngine.UI.Image>().sprite, b.name);
            Assert.AreSame(art.iconBack, s.prevButton.transform.Find("Arrow").GetComponent<UnityEngine.UI.Image>().sprite); Assert.AreSame(art.iconNext, s.nextButton.transform.Find("Arrow").GetComponent<UnityEngine.UI.Image>().sprite);
            Assert.AreSame(art.glassDark, s.panel.sprite); Assert.AreEqual(UnityEngine.UI.Image.Type.Sliced, s.panel.type); Assert.IsTrue(s.panel.fillCenter); Assert.Greater(art.glassDark.border.x, 0f);
            var play = s.playButton.GetComponent<UnityEngine.UI.Image>();
            Assert.AreSame(art.gold, play.sprite); Assert.AreEqual("PLAY", s.playButton.label.text);
            s.playButton.Interactable = false; Assert.AreSame(art.goldDisabled, play.sprite); Assert.AreEqual(UnityEngine.UI.Image.Type.Sliced, play.type, "keeps its slanted shape");
        }

        [Test] public void Pages_ArrowsSwitchPages_AndHideAtTheEnds()
        {
            var s = Make(new FakeLoader(), 14);
            Assert.AreEqual(1, s.Page); Assert.IsTrue(s.PrevVisible); Assert.IsFalse(s.NextVisible);
            Assert.AreEqual(11, s.badges[0].Level); Assert.AreEqual(20, s.badges[9].Level);
            s.prevButton.Click(); Assert.AreEqual(0, s.Page); Assert.AreEqual(1, s.badges[0].Level); Assert.AreEqual(10, s.badges[9].Level);
            Assert.IsFalse(s.PrevVisible); Assert.IsTrue(s.NextVisible); Assert.IsFalse(s.ChangePage(-1), "no page before the first");
            Assert.AreEqual(14, s.SelectedLevel, "selection survives a page change"); StringAssert.Contains("LEVEL 14", s.levelText.text);
            s.nextButton.Click(); Assert.AreEqual(1, s.Page); Assert.IsFalse(s.ChangePage(1));
            Assert.AreEqual(0f, s.pageGroup.alpha, 0.001f, "fade-in starts at 0"); Assert.AreNotEqual(0f, s.pageRoot.anchoredPosition.x, "slide starts offset");
            Assert.LessOrEqual(LevelSelectionScreen.PageSeconds, 0.25f);
        }

        [Test] public void Road_IsOneGraphic_BuiltForThePage_AndLitUpToTheCurrentBadge()
        {
            var s = Make(new FakeLoader(), 9);
            Assert.AreEqual(1, s.GetComponentsInChildren<LevelRoadGraphic>(true).Length);
            Assert.AreEqual(8f, s.road.CompletedUpTo, "lit up to badge index 8 (level 9)");
            s.road.Rebuild(UnityEngine.UI.CanvasUpdate.PreRender); Assert.Greater(s.road.VertexCount, 100);
            var fresh = Make(new FakeLoader(), 1); Assert.AreEqual(0f, fresh.road.CompletedUpTo, "new profile: nothing lit");
            var p2 = Make(new FakeLoader(), 14); Assert.AreEqual(3f, p2.road.CompletedUpTo);
            p2.ShowPage(0); Assert.AreEqual(9f, p2.road.CompletedUpTo, "page 1 is fully behind the current level");
            Assert.AreEqual(162.5f, LevelSelectionFlow.RoadX(0), 0.01f); Assert.AreEqual(1735f, LevelSelectionFlow.RoadX(9), 0.01f);
            for (int i = 1; i < 10; i++) Assert.Greater(LevelSelectionFlow.RoadX(i), LevelSelectionFlow.RoadX(i - 1) + 140f, "the badges go from left to right");
            for (int i = 0; i < 10; i++) Assert.That(LevelSelectionFlow.BadgeCenter(i).y, Is.InRange(270f - 0.01f, 510f + 0.01f));
        }

        [Test] public void Geometry_ArrowsTitleAndPanelOnTheReferenceLayout()
        {
            var s = Make(new FakeLoader(), 9);   // PROMPT_73: the pixels of layout_03 x 1.25
            Assert.AreEqual(1f, s.fit.Scale, 0.001f);
            var content = WorldRect(s.content);
            Assert.AreEqual(new Vector2(115f, 82.5f), ((RectTransform)s.backButton.transform).sizeDelta);
            foreach (var b in new[] { s.prevButton, s.nextButton }) Assert.AreEqual(new Vector2(87.5f, 120f), ((RectTransform)b.transform).sizeDelta, b.name);
            var prev = WorldRect((RectTransform)s.prevButton.transform); var next = WorldRect((RectTransform)s.nextButton.transform); var back = WorldRect((RectTransform)s.backButton.transform);
            Assert.AreEqual(42.5f, prev.xMin - content.xMin, 0.5f); Assert.AreEqual(625f, content.yMax - prev.yMax, 0.5f);
            Assert.AreEqual(42.5f, content.xMax - next.xMax, 0.5f); Assert.AreEqual(587.5f, content.yMax - next.yMax, 0.5f); Assert.AreEqual(65f, back.xMin - content.xMin, 0.5f); Assert.AreEqual(37.5f, content.yMax - back.yMax, 0.5f);
            foreach (var b in s.badges) { Assert.IsFalse(prev.Overlaps(WorldRect(b.Rect)), "PREV / " + b.Level); Assert.IsFalse(next.Overlaps(WorldRect(b.Rect)), "NEXT / " + b.Level); }
            var panel = WorldRect(s.panel.rectTransform);
            Assert.AreEqual(335f, panel.xMin - content.xMin, 0.5f); Assert.AreEqual(1250f, panel.width, 0.5f); Assert.AreEqual(195f, panel.height, 0.5f); Assert.GreaterOrEqual(panel.yMin - WorldRect(s.bottomBanner.Rect).yMax, AdSlot.MinButtonGap - 0.5f);
            Assert.AreEqual(new Vector2(387.5f, 125f), ((RectTransform)s.playButton.transform).sizeDelta);
            StringAssert.Contains("SELECT LEVEL", s.titleText.text);
        }

        [Test] public void BadgeHitAreas_AtLeast100px_OnBothSizes()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f) })
            {
                var s = Make(new FakeLoader(), 9, null, w, h);
                foreach (var b in s.badges)
                {
                    Assert.IsTrue(b.face.raycastTarget, "badge " + b.Level + " takes raycasts");
                    var r = WorldRect(b.Rect); float scale = s.fit.Scale;
                    Assert.GreaterOrEqual(r.width / scale, 100f - 0.5f, "badge " + b.Level + " width at " + w); Assert.GreaterOrEqual(r.height / scale, 100f - 0.5f);
                }
                foreach (var btn in new[] { s.prevButton, s.nextButton, s.playButton, s.backButton })
                {
                    var r = WorldRect((RectTransform)btn.transform); var pad = btn.GetComponent<UnityEngine.UI.Image>().raycastPadding;   // negative = larger hit area
                    Assert.GreaterOrEqual(r.width / s.fit.Scale - pad.x - pad.z, 96f - 0.5f, btn.name + " touch width"); Assert.GreaterOrEqual(r.height / s.fit.Scale - pad.y - pad.w, 96f - 0.5f, btn.name + " touch height");
                }
                var rect0 = WorldRect(s.badges[0].Rect); var rect1 = WorldRect(s.badges[1].Rect); Assert.IsFalse(rect0.Overlaps(rect1), "neighbouring hit areas do not overlap");
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void AdSlot_BottomBanner_DoesNotOverlapThePanelOrBadges_OnBothSizes()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f), (2400f, 1080f) })
            {
                var s = Make(new FakeLoader(), 9, null, w, h);
                Assert.IsNotNull(s.bottomBanner); Assert.AreEqual(AdSlotType.BottomBanner, s.bottomBanner.type); Assert.AreEqual(new Vector2(970, 152), s.bottomBanner.Rect.sizeDelta); Assert.AreEqual(1, s.GetComponentsInChildren<AdSlot>(true).Length);
                var banner = WorldRect(s.bottomBanner.Rect);
                Assert.IsFalse(banner.Overlaps(WorldRect(s.panel.rectTransform)), $"banner overlaps the info panel at {w}x{h}");
                foreach (var b in s.badges) Assert.IsFalse(banner.Overlaps(WorldRect(b.Rect)), $"banner overlaps badge {b.Level} at {w}x{h}");
                var screen = new Rect(-w / 2f, -h / 2f, w, h);
                Assert.GreaterOrEqual(banner.yMin, screen.yMin - 0.01f); Assert.LessOrEqual(banner.yMax, screen.yMax + 0.01f);
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void AdSlot_BottomBanner_KeepsAtLeast90pxFromEveryButtonAndThePanel_OnBothSizes()
        {
            Assert.AreEqual(new Vector2(475f, 926f), LevelSelectionScreen.BannerPosition);
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f) })
                foreach (var current in new[] { 1, 9, 14 })
                {
                    var s = Make(new FakeLoader(), current, null, w, h);
                    var banner = WorldRect(s.bottomBanner.Rect);
                    var targets = new List<RectTransform> { s.panel.rectTransform, (RectTransform)s.playButton.transform, (RectTransform)s.backButton.transform, (RectTransform)s.prevButton.transform, (RectTransform)s.nextButton.transform };
                    foreach (var b in s.badges) targets.Add(b.Rect);
                    float gap = AdGap.Nearest(banner, targets, s.fit.Scale);
                    Assert.GreaterOrEqual(gap, AdSlot.MinButtonGap, $"gap {gap} between the banner and the nearest button / panel at {w}x{h}, level {current}");
                    UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
                }
        }

        [Test] public void InfoPanel_StaysClearOfTheRoadBadgesAndStars_OnEveryPageAndLevel()
        {
            foreach (var current in new[] { 1, 7, 11, 17 })   // current badge on the lowest road points (index 0 and 6)
            {
                var s = Make(new FakeLoader(), current);
                var panel = WorldRect(s.panel.rectTransform);
                foreach (var b in s.badges) Assert.IsFalse(panel.Overlaps(WorldRect(b.Rect)), $"badge {b.Level} (current {current})");
                float lowest = float.MaxValue; foreach (var b in s.badges) if (b.stars[0].transform.parent.gameObject.activeSelf) foreach (var st in b.stars) lowest = Mathf.Min(lowest, WorldRect(st.rectTransform).yMin);
                Assert.Greater(lowest - panel.yMax, 5f, "the lowest star keeps clear of the panel top (current " + current + ")");
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void InfoPanel_DoesNotOverlapBadgesOrStars()
        {
            var s = Make(new FakeLoader(), 9);
            var panel = WorldRect(s.panel.rectTransform);
            foreach (var b in s.badges)
            {
                Assert.IsFalse(panel.Overlaps(WorldRect(b.Rect)), "badge " + b.Level);
                if (b.stars[0].transform.parent.gameObject.activeSelf) foreach (var st in b.stars) Assert.IsFalse(panel.Overlaps(WorldRect(st.rectTransform)), "stars of " + b.Level);
            }
        }

        [Test] public void Shimmer_OnlyOnPlay_AtMostOne_AndHonoursTheSwitch()
        {
            var s = Make(new FakeLoader(), 9);
            Assert.LessOrEqual(s.ShimmerCount, 1); Assert.AreEqual(Theme().shimmerEnabled ? 1 : 0, s.ShimmerCount);
            if (Theme().shimmerEnabled) Assert.IsNotNull(s.playButton.shimmer);
            var t = Theme(); bool was = t.shimmerEnabled;
            try { t.shimmerEnabled = false; var off = Make(new FakeLoader(), 9); Assert.AreEqual(0, off.ShimmerCount); }
            finally { t.shimmerEnabled = was; }
        }

        [Test] public void OneCanvas_NoLayoutGroups_UsesLevelSelectBackground_WithALighterOverlay()
        {
            var s = Make(new FakeLoader(), 9);
            Assert.AreEqual(0, s.GetComponentsInChildren<Canvas>(true).Length, "no extra canvas inside the screen");
            Assert.AreEqual(0, s.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true).Length);
            Assert.IsNotNull(s.Background); Assert.AreEqual(BackgroundId.LevelSelect, s.Background.id);
            Assert.AreEqual(0f, s.Background.overlayAlpha, "PROMPT_73: no flat overlay, only the shade at the top and bottom edge"); Assert.IsTrue(s.GetComponentsInChildren<UnityEngine.UI.Image>(true).Any(x => x.sprite == SlantArt.Load().levelShade));
        }

        [Test] public void Taxi_BobsOnlyOnTheCurrentBadge()
        {
            var s = Make(new FakeLoader(), 9);
            Assert.IsNotNull(s.BadgeFor(9).bob); Assert.IsTrue(s.BadgeFor(9).taxi.gameObject.activeSelf); Assert.IsFalse(s.BadgeFor(8).taxi.gameObject.activeSelf);
            Assert.AreSame(SlantArt.Load().cabSign, s.BadgeFor(9).taxi.sprite, "TAXI sign");
        }
    }
}
