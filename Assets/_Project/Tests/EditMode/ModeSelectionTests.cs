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
            foreach (var want in new[] { "SELECT MODE", "TAXI MISSIONS", "FREE ROAM", "CHALLENGES", "PICK UP PASSENGERS. EARN COINS AND STARS.", "NO TIMER. NO RULES.", "BIG REWARDS", "LEVEL 10", "12,450" })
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
            Assert.AreEqual(SceneNames.Garage, MainMenuFlow.PlayTarget);
            var l = new FakeLoader(); Assert.IsTrue(MainMenuFlow.OnPlay(l));
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Garage, LoadingFlow.Target);
            Assert.IsTrue(ModeSelectionFlow.OnBack(l)); Assert.AreEqual(SceneNames.Garage, LoadingFlow.Target, "back to the Garage on the START way");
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
            var s = Make(new FakeLoader(), 3);   // PROMPT_73: layout_02 x 1.25; the cards are less tall, for the 90 units to the banner
            Assert.AreEqual(1f, s.fit.Scale, 0.001f);
            var content = WorldRect(s.content); Rect R(GameMode m) => WorldRect((RectTransform)s.Card(m).transform); Rect taxi = R(GameMode.TaxiMissions), free = R(GameMode.FreeRoam), tests = R(GameMode.Challenges);
            Assert.AreEqual(content.xMin + 65f, taxi.xMin, 0.5f); Assert.AreEqual(content.xMax - 65f, free.xMax, 0.5f); Assert.AreEqual(free.xMin, tests.xMin, 0.5f); Assert.AreEqual(free.size, tests.size);
            Assert.AreEqual(160f, content.yMax - taxi.yMax, 0.5f); Assert.AreEqual(taxi.yMax, free.yMax, 0.5f); Assert.AreEqual(taxi.yMin, tests.yMin, 0.5f, "both columns end together"); Assert.AreEqual(17.5f, free.yMin - tests.yMax, 0.5f);
            Assert.AreEqual(1047.5f, taxi.width, 0.5f); Assert.AreEqual(757.5f, free.width, 0.5f); Assert.Less(taxi.xMax - free.xMin, ModeSelectionScreen.CardSlant * 1.25f, "the slanted edges do not touch");
            Assert.AreEqual(new Vector2(250f, 107.5f), s.cards[0].pill.rectTransform.sizeDelta);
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
                var size = c.icon.rectTransform.sizeDelta; float aspect = c.icon.sprite.rect.width / c.icon.sprite.rect.height;
                foreach (float zoom in new[] { 1.03f, 1.08f })
                {
                    var crop = SlantPicture.Crop(size, aspect, c.icon.focus, zoom); Assert.AreEqual(size.x / size.y, crop.width * aspect / crop.height, 0.01f, c.mode + " not stretched");
                    Assert.GreaterOrEqual(crop.xMin, -1e-4f, c.mode + " covers"); Assert.GreaterOrEqual(crop.yMin, -1e-4f); Assert.LessOrEqual(crop.xMax, 1.0001f); Assert.LessOrEqual(crop.yMax, 1.0001f);
                }
                Assert.AreEqual(size + Vector2.one * 7.5f, c.frame.rectTransform.sizeDelta, "the rim stays visible on all sides"); Assert.Greater(c.icon.slant, 0f);
            }
            var back = s.backButton.GetComponent<UnityEngine.UI.Image>();
            Assert.AreSame(SlantArt.Load().glass, back.sprite); Assert.GreaterOrEqual(back.rectTransform.sizeDelta.y - back.raycastPadding.y - back.raycastPadding.w, 96f - 0.01f);
        }

        [Test] public void CardFramesAndInsets_ComeFromPaintedArt_AndLockedLooksDifferent()
        {
            var art = ModeArt.Load(); Assert.IsNotNull(art); var kit = SlantArt.Load(); Assert.IsNotNull(kit);
            Assert.IsNotNull(kit.cardEdge); Assert.IsNotNull(kit.steelEdge); Assert.IsNotNull(kit.gold); Assert.IsNotNull(kit.glass);
            var s = Make(new FakeLoader(), 3);
            Assert.AreSame(kit.cardEdge, s.Card(GameMode.FreeRoam).frame.sprite); Assert.AreSame(kit.steelEdge, s.Card(GameMode.Challenges).frame.sprite);
            Assert.AreSame(kit.glass, s.Card(GameMode.Challenges).pill.sprite); Assert.AreSame(kit.gold, s.Card(GameMode.FreeRoam).pill.sprite);
            Assert.AreSame(art.challengesLocked, s.Card(GameMode.Challenges).icon.sprite, "darkened picture");
            Assert.IsTrue(s.Card(GameMode.Challenges).lockIcon.gameObject.activeSelf); Assert.IsFalse(s.Card(GameMode.FreeRoam).lockIcon.gameObject.activeSelf);
            var open = Make(new FakeLoader(), 9);
            Assert.AreSame(art.challenges, open.Card(GameMode.Challenges).icon.sprite, "full colour when unlocked"); Assert.AreSame(kit.cardEdge, open.Card(GameMode.Challenges).frame.sprite); Assert.IsFalse(open.Card(GameMode.Challenges).lockIcon.gameObject.activeSelf);
        }
    }
}
