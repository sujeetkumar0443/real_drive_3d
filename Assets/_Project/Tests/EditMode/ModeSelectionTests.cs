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
    public class ModeSelectionTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_mode_" + Guid.NewGuid().ToString("N")); GameModeService.ResetToDefault(); MainMenuFlow.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            GameModeService.ResetToDefault(); MainMenuFlow.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu;
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        Transform Host(float w = 1920f, float h = 1080f)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        /// <summary>Screen for a profile that has finished `completed` levels (level = completed + 1) and 12,450 coins.</summary>
        ModeSelectionScreen Make(FakeLoader loader, int completed, float w = 1920f, float h = 1080f)
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save);
            var e = profiles.Create("ALEX", 2, out _); profiles.Select(e.id);
            var data = new ProgressData { coins = 12450 };
            for (int i = 1; i <= completed; i++) data.levels.Add(new LevelRecord { id = "L" + i, stars = 1 });
            save.Save(ProfileService.ProgressKey(e.id), data);
            var s = ModeSelectionScreen.Build(Theme(), Host(w, h)); s.Bind(profiles, save, loader); s.fit.Apply();
            return s;
        }

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        [Test] public void GameMode_HasThreeModes_AndServiceSetsAndGets()
        {
            Assert.AreEqual(new[] { GameMode.TaxiMissions, GameMode.FreeRoam, GameMode.Challenges }, Enum.GetValues(typeof(GameMode)).Cast<GameMode>().ToArray());
            GameModeService.Set(GameMode.TaxiMissions); Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current);
            GameModeService.Set(GameMode.Challenges); Assert.AreEqual(GameMode.Challenges, GameModeService.Current);
            GameModeService.ResetToDefault(); Assert.AreEqual(GameMode.FreeRoam, GameModeService.Current);
        }

        [Test] public void Challenges_LockedBelowLevel10_UnlockedAtLevel10()
        {
            Assert.AreEqual(10, ModeSelectionFlow.ChallengesUnlockLevel);
            Assert.IsFalse(ModeSelectionFlow.IsUnlocked(GameMode.Challenges, 9)); Assert.IsTrue(ModeSelectionFlow.IsUnlocked(GameMode.Challenges, 10));
            Assert.IsTrue(ModeSelectionFlow.IsUnlocked(GameMode.TaxiMissions, 1)); Assert.IsTrue(ModeSelectionFlow.IsUnlocked(GameMode.FreeRoam, 1));
            var low = Make(new FakeLoader(), 3);   // level 4
            Assert.AreEqual(4, low.Level); Assert.IsTrue(low.ChallengesLocked); Assert.IsTrue(low.Card(GameMode.Challenges).Locked); Assert.AreEqual("LEVEL 10", low.Card(GameMode.Challenges).pillLabel.text);
            UnityEngine.Object.DestroyImmediate(low.transform.root.gameObject);
            var edge = Make(new FakeLoader(), 8); Assert.AreEqual(9, edge.Level); Assert.IsTrue(edge.ChallengesLocked);
            var open = Make(new FakeLoader(), 9);  // level 10
            Assert.AreEqual(10, open.Level); Assert.IsFalse(open.ChallengesLocked); Assert.IsFalse(open.Card(GameMode.Challenges).Locked); Assert.AreEqual("PLAY", open.Card(GameMode.Challenges).pillLabel.text);
        }

        [Test] public void TextsAndCoinsAreShown()
        {
            var s = Make(new FakeLoader(), 3);
            var all = s.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.text).ToList();
            foreach (var want in new[] { "SELECT MODE", "TAXI MISSIONS", "FREE ROAM", "CHALLENGES", "PICK UP PASSENGERS, DRIVE THEM TO THEIR STOP, EARN COINS AND STARS.", "EXPLORE THE OPEN CITY AT YOUR OWN PACE. NO TIMER, NO RULES.", "SPECIAL DRIVING TESTS WITH BIG REWARDS.", "LEVEL 10", "12,450" })
                Assert.Contains(want, all, want);
            Assert.AreEqual(2, all.Count(t => t == "PLAY"));
        }

        [Test] public void UnlockedCards_InvokeOnModeChosen_WithTheRightMode()
        {
            var l = new FakeLoader(); var s = Make(l, 3);
            s.Card(GameMode.TaxiMissions).button.Click();
            Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(ModeSelectionFlow.TargetFor(GameMode.TaxiMissions), LoadingFlow.Target);
            Assert.AreEqual(SceneNames.LevelSelection, LoadingFlow.Target, "TAXI MISSIONS opens Level Selection (flow step 9)");
            LoadingFlow.Target = SceneNames.MainMenu;
            s.Card(GameMode.FreeRoam).button.Click();
            Assert.AreEqual(GameMode.FreeRoam, GameModeService.Current); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target); Assert.AreEqual(2, l.Calls);
        }

        [Test] public void LockedChallenges_DoesNotInvokeOnModeChosen_AndShowsTheToast()
        {
            var l = new FakeLoader(); var s = Make(l, 3);
            GameModeService.Set(GameMode.FreeRoam);
            s.Card(GameMode.Challenges).button.Click();
            Assert.AreEqual(0, l.Calls); Assert.AreEqual(GameMode.FreeRoam, GameModeService.Current, "mode untouched");
            Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("REACH LEVEL 10 TO UNLOCK", s.toast.text.text);
        }

        [Test] public void UnlockedChallenges_ShowsComingSoon_AndLoadsNothing()
        {
            var l = new FakeLoader(); var s = Make(l, 9);
            s.Card(GameMode.Challenges).button.Click();
            Assert.AreEqual(0, l.Calls); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("COMING SOON", s.toast.text.text); Assert.AreNotEqual(GameMode.Challenges, GameModeService.Current);
            Assert.IsFalse(ModeSelectionFlow.OnModeChosen(GameMode.Challenges, l));
        }

        [Test] public void Back_AndAndroidBack_GoToMainMenu()
        {
            Assert.AreEqual(SceneNames.MainMenu, ModeSelectionFlow.BackTarget);
            var l = new FakeLoader(); var s = Make(l, 3);
            s.backButton.Click(); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            LoadingFlow.Target = ""; Assert.IsTrue(s.OnBack()); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void MainMenuStart_OpensModeSelection()
        {
            Assert.AreEqual(SceneNames.ModeSelection, MainMenuFlow.PlayTarget);
            var l = new FakeLoader(); Assert.IsTrue(MainMenuFlow.OnPlay(l));
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.ModeSelection, LoadingFlow.Target);
        }

        [Test] public void SceneExists_InBuildSettings_AfterMainMenu()
        {
            var names = EditorBuildSettings.scenes.Select(x => Path.GetFileNameWithoutExtension(x.path)).ToList();
            Assert.Greater(names.IndexOf(SceneNames.ModeSelection), names.IndexOf(SceneNames.MainMenu), "ModeSelection after MainMenu");
            Assert.GreaterOrEqual(names.IndexOf(SceneNames.MainMenu), 0);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/ModeSelectionScreen.prefab"));
        }

        [Test] public void AdSlot_BottomBanner_Exists_AndDoesNotOverlapCards_OnBothSizes()
        {
            Assert.AreEqual(new Vector2(970, 152), AdSlot.SizeFor(AdSlotType.BottomBanner));
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f) })
            {
                var s = Make(new FakeLoader(), 3, w, h);
                Assert.IsNotNull(s.bottomBanner); Assert.AreEqual(AdSlotType.BottomBanner, s.bottomBanner.type); Assert.AreEqual(new Vector2(970, 152), s.bottomBanner.Rect.sizeDelta);
                Assert.AreEqual(1, s.GetComponentsInChildren<AdSlot>(true).Length, "one ad slot");
                var banner = WorldRect(s.bottomBanner.Rect);
                foreach (var c in s.cards) Assert.IsFalse(banner.Overlaps(WorldRect((RectTransform)c.transform)), $"banner overlaps {c.mode} at {w}x{h}");
                var screen = new Rect(-w / 2f, -h / 2f, w, h);
                Assert.GreaterOrEqual(banner.yMin, screen.yMin - 0.01f, "banner stays on screen"); Assert.LessOrEqual(banner.yMax, screen.yMax + 0.01f);
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void AdSlot_BottomBanner_KeepsAtLeast90pxFromEveryButton_OnBothSizes()
        {
            Assert.AreEqual(new Vector2(475f, 926f), ModeSelectionScreen.BannerPosition);
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f) })
            {
                var s = Make(new FakeLoader(), 3, w, h);
                var banner = WorldRect(s.bottomBanner.Rect);
                var buttons = new System.Collections.Generic.List<RectTransform> { (RectTransform)s.backButton.transform };
                foreach (var c in s.cards) buttons.Add((RectTransform)c.transform);
                float gap = AdGap.Nearest(banner, buttons, s.fit.Scale);
                Assert.GreaterOrEqual(gap, AdSlot.MinButtonGap, $"gap {gap} between the banner and the nearest card / button at {w}x{h}");
                UnityEngine.Object.DestroyImmediate(s.transform.root.gameObject);
            }
        }

        [Test] public void Geometry_ThreeCardsCentred_OnTheReferenceLayout()
        {
            var s = Make(new FakeLoader(), 3);
            Assert.AreEqual(1f, s.fit.Scale, 0.001f);
            float left = float.MaxValue, right = float.MinValue;
            foreach (var c in s.cards)
            {
                var r = (RectTransform)c.transform; Assert.AreEqual(new Vector2(520, 640), r.sizeDelta); var wr = WorldRect(r);
                left = Mathf.Min(left, wr.xMin); right = Mathf.Max(right, wr.xMax);
            }
            var content = WorldRect(s.content);
            Assert.AreEqual(content.xMin + 120f, left, 0.5f); Assert.AreEqual(content.xMax - 120f, right, 0.5f);
            Assert.AreEqual(60f, WorldRect((RectTransform)s.cards[1].transform).xMin - WorldRect((RectTransform)s.cards[0].transform).xMax, 0.5f);
            Assert.AreEqual(190f, content.yMax - WorldRect((RectTransform)s.cards[0].transform).yMax, 0.5f);
            Assert.AreEqual(new Vector2(340, 86), s.cards[0].pill.rectTransform.sizeDelta);
        }

        [Test] public void Shimmer_OnlyOnTaxiPlay_AtMostOne_AndHonoursTheSwitch()
        {
            var s = Make(new FakeLoader(), 3);
            Assert.LessOrEqual(s.ShimmerCount, 1); Assert.AreEqual(Theme().shimmerEnabled ? 1 : 0, s.ShimmerCount);
            Assert.IsNull(s.Card(GameMode.FreeRoam).shimmer); Assert.IsNull(s.Card(GameMode.Challenges).shimmer);
            var open = Make(new FakeLoader(), 9); Assert.LessOrEqual(open.ShimmerCount, 1);
            var t = Theme(); bool was = t.shimmerEnabled;
            try { t.shimmerEnabled = false; var off = Make(new FakeLoader(), 3); Assert.AreEqual(0, off.ShimmerCount); }
            finally { t.shimmerEnabled = was; }
        }

        [Test] public void OneCanvas_NoLayoutGroups_UsesMenuHeroBackground()
        {
            var s = Make(new FakeLoader(), 3);
            Assert.AreEqual(0, s.GetComponentsInChildren<Canvas>(true).Length, "no extra canvas inside the screen");
            Assert.AreEqual(0, s.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true).Length);
            Assert.IsNotNull(s.Background); Assert.AreEqual(BackgroundId.MenuHero, s.Background.id);
        }

        [Test] public void CardPictures_CoverTheWindow_KeepTheirShape_AndBackUsesTheNewArt()
        {
            var s = Make(new FakeLoader(), 3); var art = ModeArt.Load();
            Assert.AreSame(art.taxi, s.Card(GameMode.TaxiMissions).icon.sprite); Assert.AreSame(art.freeRoam, s.Card(GameMode.FreeRoam).icon.sprite);
            foreach (var c in s.cards)
            {
                var pic = c.icon.rectTransform.sizeDelta; var window = ((RectTransform)c.icon.transform.parent).sizeDelta;
                Assert.IsNotNull(c.icon.transform.parent.GetComponent<UnityEngine.UI.Mask>(), c.mode + " rounded mask");
                Assert.AreEqual(c.icon.sprite.rect.width / c.icon.sprite.rect.height, pic.x / pic.y, 0.01f, c.mode + " not stretched");
                Assert.GreaterOrEqual(pic.x, window.x - 0.01f); Assert.GreaterOrEqual(pic.y, window.y - 0.01f);
                Assert.Greater(c.border.transform.GetSiblingIndex(), c.icon.transform.parent.GetSiblingIndex(), "border on top");
            }
            var back = s.backButton.GetComponent<UnityEngine.UI.Image>();
            Assert.AreSame(art.btnBack, back.sprite); Assert.GreaterOrEqual(back.rectTransform.sizeDelta.y - back.raycastPadding.y - back.raycastPadding.w, 96f - 0.01f);
        }

        [Test] public void CardFramesAndInsets_ComeFromPaintedArt_AndLockedLooksDifferent()
        {
            var art = ModeArt.Load(); Assert.IsNotNull(art);
            Assert.IsNotNull(art.card); Assert.IsNotNull(art.cardLocked); Assert.IsNotNull(art.inset); Assert.IsNotNull(art.insetLocked);
            var s = Make(new FakeLoader(), 3);
            Assert.AreSame(art.card, s.Card(GameMode.FreeRoam).frame.sprite); Assert.AreSame(art.cardLocked, s.Card(GameMode.Challenges).frame.sprite);
            Assert.AreSame(art.insetLocked, s.Card(GameMode.Challenges).inset.sprite);
            Assert.AreSame(art.challengesLocked, s.Card(GameMode.Challenges).icon.sprite, "darkened picture"); Assert.AreSame(art.borderLocked, s.Card(GameMode.Challenges).border.sprite);
            Assert.IsTrue(s.Card(GameMode.Challenges).lockIcon.gameObject.activeSelf); Assert.IsFalse(s.Card(GameMode.FreeRoam).lockIcon.gameObject.activeSelf);
            var open = Make(new FakeLoader(), 9);
            Assert.AreSame(art.challenges, open.Card(GameMode.Challenges).icon.sprite, "full colour when unlocked"); Assert.AreSame(art.card, open.Card(GameMode.Challenges).frame.sprite); Assert.IsFalse(open.Card(GameMode.Challenges).lockIcon.gameObject.activeSelf);
        }
    }
}
