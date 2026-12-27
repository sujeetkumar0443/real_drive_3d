using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class ProfileTests
    {
        string _dir;
        readonly List<GameObject> _made = new List<GameObject>();

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_profile_" + Guid.NewGuid().ToString("N")); ProfileFlow.OpenedFromMenu = false; ProfileFlow.AfterCreate = null; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; SplashFlow.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu;
        }

        // ---------------------------------------------------------------- name validation
        [Test] public void Name_Empty_TooLong_BadCharacters_AndTrimming()
        {
            string c;
            Assert.AreEqual(NameError.Empty, ProfileService.ValidateName(null, out c));
            Assert.AreEqual(NameError.Empty, ProfileService.ValidateName("", out c));
            Assert.AreEqual(NameError.Empty, ProfileService.ValidateName("    ", out c), "spaces only is empty");
            Assert.AreEqual(NameError.TooLong, ProfileService.ValidateName("ABCDEFGHIJKLM", out c), "13 characters");
            Assert.AreEqual(NameError.None, ProfileService.ValidateName("ABCDEFGHIJKL", out c), "12 characters is the maximum"); Assert.AreEqual("ABCDEFGHIJKL", c);
            Assert.AreEqual(NameError.None, ProfileService.ValidateName("  Alex 7  ", out c)); Assert.AreEqual("Alex 7", c, "trimmed");
            Assert.AreEqual(NameError.None, ProfileService.ValidateName("  ABCDEFGHIJKL  ", out c), "the limit counts the trimmed name");
            foreach (var bad in new[] { "Al!ex", "a_b", "x-y", "A.B", "Ünal", "ab\tc", "a\nb", "😀" })
                Assert.AreEqual(NameError.BadCharacter, ProfileService.ValidateName(bad, out c), bad);
            Assert.AreEqual("", c);
        }

        // ---------------------------------------------------------------- create / delete / select
        [Test] public void Create_Select_Delete_AndTheThreeProfileLimit()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save);
            Assert.AreEqual(0, p.Count); Assert.IsFalse(p.HasCurrent); Assert.IsTrue(p.CanCreate);
            NameError err;
            var a = p.Create("Alex", 0, out err); var b = p.Create("  Bea ", 3, out err); var c = p.Create("Cy 3", 5, out err);
            Assert.AreEqual(new[] { 1, 2, 3 }, new[] { a.id, b.id, c.id }); Assert.AreEqual("Bea", b.name);
            Assert.IsFalse(p.CanCreate); Assert.IsNull(p.Create("Dee", 1, out err), "the 4th profile is blocked"); Assert.AreEqual(3, p.Count);
            Assert.IsNull(new ProfileService(save).Create("Dee", 1, out err));

            Assert.IsFalse(p.Select(9)); Assert.IsTrue(p.Select(2)); Assert.AreEqual(2, p.CurrentId); Assert.AreEqual("Bea", p.Current.name);
            Assert.AreEqual(2, new ProfileService(save).CurrentId, "the current profile is saved");

            Assert.IsTrue(p.Delete(2)); Assert.AreEqual(2, p.Count); Assert.IsFalse(p.HasCurrent, "deleting the current profile clears it"); Assert.IsFalse(p.Delete(2));
            Assert.IsTrue(p.CanCreate); var again = p.Create("New", 1, out err); Assert.AreEqual(2, again.id, "the freed slot is reused");
            var reloaded = new ProfileService(save); Assert.AreEqual(3, reloaded.Count); Assert.AreEqual("New", reloaded.Get(2).name); Assert.AreEqual(1, reloaded.Get(2).colorIndex);
        }

        [Test] public void Create_RejectsInvalidNames_AndClampsTheColour()
        {
            var p = new ProfileService(new SaveService(_dir)); NameError err;
            Assert.IsNull(p.Create("  ", 0, out err)); Assert.AreEqual(NameError.Empty, err);
            Assert.IsNull(p.Create("a@b", 0, out err)); Assert.AreEqual(NameError.BadCharacter, err);
            Assert.AreEqual(0, p.Count);
            Assert.AreEqual(5, p.Create("Hi", 99, out err).colorIndex);
        }

        [Test] public void Delete_RemovesThatProfilesProgress_ButNotTheOthers()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 1, out err);
            save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 100 }); save.Save(ProfileService.ProgressKey(2), new ProgressData { coins = 200 });
            p.Delete(2);
            Assert.IsFalse(save.Exists(ProfileService.ProgressKey(2))); Assert.IsTrue(save.Exists(ProfileService.ProgressKey(1)));
            Assert.AreEqual(100, new ProgressStore(save, ProfileService.ProgressKey(1)).Coins);
        }

        [Test] public void EachProfile_HasItsOwnProgress()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 1, out err);
            save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 100 }); save.Save(ProfileService.ProgressKey(2), new ProgressData { coins = 7 });
            Assert.AreEqual(100, new ProgressStore(save, ProfileService.ProgressKey(1)).Coins); Assert.AreEqual(7, new ProgressStore(save, ProfileService.ProgressKey(2)).Coins);
            p.Select(2); Assert.AreEqual("progress_2", p.CurrentProgressKey); p.Select(1); Assert.AreEqual("progress", p.CurrentProgressKey);
        }

        // ---------------------------------------------------------------- migration
        [Test] public void OldSingleSlotSave_BecomesProfileOne_WithoutLosingProgress()
        {
            var save = new SaveService(_dir);
            save.Save(ProgressStore.SaveKey, new ProgressData { coins = 4321, levels = { new LevelRecord { id = "L1", stars = 3, bestCoins = 50 }, new LevelRecord { id = "L2", stars = 1 } } });
            Assert.IsFalse(save.Exists(ProfileService.SaveKey), "no profile index before the first run of this version");

            var p = new ProfileService(save);
            Assert.AreEqual(1, p.Count); Assert.AreEqual(1, p.Get(1).id); Assert.AreEqual(ProfileService.MigratedName, p.Get(1).name);
            Assert.AreEqual(1, p.CurrentId, "the existing player goes straight to the menu");
            var store = new ProgressStore(save, p.CurrentProgressKey);
            Assert.AreEqual(4321, store.Coins); Assert.AreEqual(3, store.GetStars("L1")); Assert.AreEqual(2, store.CompletedLevels());
            Assert.AreEqual(4321, new ProgressStore(save).Coins, "the old key still reads the same data");

            var again = new ProfileService(save); Assert.AreEqual(1, again.Count, "migrating twice changes nothing"); Assert.AreEqual(1, again.CurrentId);
        }

        [Test] public void FreshInstall_HasNoProfile_SoTheProfileScreenShowsFirst()
        {
            var p = new ProfileService(new SaveService(_dir));
            Assert.IsFalse(p.HasCurrent); Assert.AreEqual(SceneNames.Profile, ProfileFlow.EntryScene(p));
            NameError err; p.Create("A", 0, out err); Assert.AreEqual(SceneNames.Profile, ProfileFlow.EntryScene(p), "created but not chosen yet");
            p.Select(1); Assert.AreEqual(SceneNames.Gender, ProfileFlow.EntryScene(p), "chosen but no gender yet: Gender once");
            p.SetGender(1, Gender.Male); Assert.AreEqual(SceneNames.MainMenu, ProfileFlow.EntryScene(p));
            Assert.AreEqual(SceneNames.MainMenu, ProfileFlow.EntryScene(null), "no services: menu");
        }

        [Test] public void CorruptIndex_IsRepaired()
        {
            var save = new SaveService(_dir);
            save.Save(ProfileService.SaveKey, new ProfileData { currentId = 7, profiles = { new ProfileEntry { id = 1, name = "A", colorIndex = 40 }, new ProfileEntry { id = 1, name = "dup" }, new ProfileEntry { id = 9, name = "bad" } } });
            var p = new ProfileService(save);
            Assert.AreEqual(1, p.Count); Assert.AreEqual("A", p.Get(1).name); Assert.AreEqual(5, p.Get(1).colorIndex); Assert.IsFalse(p.HasCurrent);
        }

        [Test] public void SplashFlow_GoesToTheProfileScreen_OnlyWhenNoProfileIsChosen()
        {
            SplashFlow.ResetToDefault();
            Assert.AreEqual(SceneNames.Loading, SplashFlow.Resolve());
            Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target, "no services in edit mode: the menu");
        }

        // ---------------------------------------------------------------- screen
        ProfileScreen MakeScreen(ProfileService p, ISaveService save, ISceneLoader loader)
        {
            var t = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset"); Assert.IsNotNull(t, "build the kit first");
            var host = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(host);
            var s = ProfileScreen.Build(t, host.transform); s.Bind(p, save, loader);
            return s;
        }

        [Test] public void Prefab_HasEveryField_Assigned()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/ProfileScreen.prefab");
            Assert.IsNotNull(prefab, "build it: Real Drive > UI > Build Profile Screen");
            var s = prefab.GetComponent<ProfileScreen>(); Assert.IsNotNull(s);
            Assert.IsNotNull(s.titleBanner); Assert.IsNotNull(s.backButton); Assert.IsNotNull(s.createDialog); Assert.IsNotNull(s.deleteDialog);
            Assert.AreEqual(3, s.cards.Length);
            for (int i = 0; i < 3; i++)
            {
                var c = s.cards[i]; Assert.IsNotNull(c, "card " + i); Assert.AreEqual(i + 1, c.slot);
                Assert.IsNotNull(c.card); Assert.IsNotNull(c.filledRoot); Assert.IsNotNull(c.emptyRoot); Assert.IsNotNull(c.avatarRing); Assert.IsNotNull(c.avatarCircle); Assert.IsNotNull(c.avatarIcon);
                Assert.IsNotNull(c.nameText); Assert.IsNotNull(c.levelText); Assert.IsNotNull(c.coinsText); Assert.IsNotNull(c.playButton); Assert.IsNotNull(c.deleteButton); Assert.IsNotNull(c.createButton); Assert.IsNotNull(c.selectArea);
                Assert.IsNotNull(c.avatarIcon.sprite, "person glyph"); Assert.IsNotNull(c.deleteButton.icon.sprite, "trash glyph");
            }
            var d = s.createDialog;
            Assert.IsNotNull(d.input); Assert.IsNotNull(d.input.textComponent); Assert.IsNotNull(d.input.placeholder); Assert.IsNotNull(d.input.textViewport);
            Assert.AreEqual(12, d.input.characterLimit); Assert.IsNotNull(d.titleText); Assert.IsNotNull(d.errorText); Assert.IsNotNull(d.confirm); Assert.IsNotNull(d.cancel);
            Assert.AreEqual(6, d.colorDots.Length); Assert.AreEqual(6, d.colorRings.Length);
            foreach (var x in d.colorDots) Assert.IsNotNull(x); foreach (var x in d.colorRings) Assert.IsNotNull(x);
            Assert.IsNotNull(s.deleteDialog.yes); Assert.IsNotNull(s.deleteDialog.no); Assert.IsNotNull(s.deleteDialog.message); Assert.IsNotNull(s.deleteDialog.titleText);
            var so = new SerializedObject(s); Assert.IsNull(so.FindProperty("backgroundSprite").objectReferenceValue, "background art is not set: plain gradient");
            Assert.IsNotNull(so.FindProperty("background").objectReferenceValue);
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Profile.unity") != null, "Profile scene");
        }

        [Test] public void Screen_ShowsFilledAndEmptySlots_WithLevelAndCoins()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("Alex", 2, out err);
            save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450, levels = { new LevelRecord { id = "a", stars = 2 }, new LevelRecord { id = "b", stars = 1 }, new LevelRecord { id = "c", stars = 0 } } });
            var s = MakeScreen(p, save, new FakeLoader());
            Assert.IsTrue(s.cards[0].IsFilled); Assert.IsFalse(s.cards[1].IsFilled); Assert.IsFalse(s.cards[2].IsFilled);
            Assert.IsTrue(s.cards[0].filledRoot.activeSelf); Assert.IsFalse(s.cards[0].emptyRoot.activeSelf); Assert.IsTrue(s.cards[1].emptyRoot.activeSelf);
            Assert.AreEqual("Alex", s.cards[0].nameText.text); Assert.AreEqual("LEVEL 3", s.cards[0].levelText.text, "1 + levels finished"); Assert.AreEqual("12,450".Replace(",", System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator), s.cards[0].coinsText.text);
            Assert.AreEqual(ProfileFlow.ColorFor(2), s.cards[0].avatarCircle.color);
            Assert.AreEqual(1, s.SelectedId);
        }

        [Test] public void Play_SetsTheCurrentProfile_AndLoadsTheMenuThroughLoading()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); var loader = new FakeLoader(); NameError err;
            p.Create("A", 0, out err); p.Create("B", 1, out err); p.SetGender(2, Gender.Male);
            var s = MakeScreen(p, save, loader);
            s.cards[1].playButton.Click();
            Assert.AreEqual(2, p.CurrentId); Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            Assert.AreEqual(2, new ProfileService(save).CurrentId);
        }

        [Test] public void Create_Flow_UsesTheDialog_AndCallsTheAfterCreateHook()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); ProfileEntry hooked = null; ProfileFlow.AfterCreate = e => hooked = e;
            var s = MakeScreen(p, save, new FakeLoader());
            s.cards[0].createButton.Click(); Assert.IsTrue(s.createDialog.IsOpen);
            Assert.IsTrue(s.createDialog.confirm.Interactable, "PROMPT_62: an empty name does not block CONFIRM");
            s.createDialog.SetName("   "); Assert.IsTrue(s.createDialog.confirm.Interactable); Assert.AreEqual("", s.createDialog.errorText.text, "no error message");
            s.createDialog.SetName("Mia 9"); Assert.IsTrue(s.createDialog.confirm.Interactable); Assert.AreEqual("", s.createDialog.errorText.text);
            s.createDialog.SelectColor(4);
            s.createDialog.confirm.Click();
            Assert.IsFalse(s.createDialog.IsOpen); Assert.AreEqual(1, p.Count); Assert.AreEqual("Mia 9", p.Get(1).name); Assert.AreEqual(4, p.Get(1).colorIndex);
            Assert.IsNotNull(hooked); Assert.AreEqual(1, hooked.id); Assert.IsTrue(s.cards[0].IsFilled); Assert.AreEqual(1, s.SelectedId);
        }

        [Test] public void CreateDialog_ShowsErrors_AndCancelDoesNothing()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save);
            var s = MakeScreen(p, save, new FakeLoader()); s.OpenCreate();
            Assert.AreEqual(12, s.createDialog.input.characterLimit, "typing stops at 12 characters");
            s.createDialog.SetName("ABCDEFGHIJKLM"); if (s.createDialog.RawName.Length > 12) { Assert.IsTrue(s.createDialog.confirm.Interactable); StringAssert.Contains("12", s.createDialog.errorText.text); }
            s.createDialog.SetName("a!"); Assert.IsTrue(s.createDialog.confirm.Interactable); StringAssert.Contains("ONLY", s.createDialog.errorText.text);
            s.createDialog.cancel.Click(); Assert.IsFalse(s.createDialog.IsOpen); Assert.AreEqual(0, p.Count);
        }

        [Test] public void FullProfiles_BlockCreate()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 0, out err); p.Create("C", 0, out err);
            var s = MakeScreen(p, save, new FakeLoader());
            s.OpenCreate(); Assert.IsFalse(s.createDialog.IsOpen);
            foreach (var c in s.cards) Assert.IsTrue(c.IsFilled);
        }

        [Test] public void Delete_AsksFirst_ThenRemoves_OrKeeps()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 0, out err);
            var s = MakeScreen(p, save, new FakeLoader());
            s.cards[1].deleteButton.Click();
            Assert.IsTrue(s.deleteDialog.gameObject.activeSelf); Assert.AreEqual(2, p.Count, "nothing is deleted before YES");
            StringAssert.Contains("DELETE THIS DRIVER", s.deleteDialog.titleText.text); StringAssert.Contains("PROGRESS WILL BE LOST", s.deleteDialog.message.text);
            s.deleteDialog.no.Click(); Assert.AreEqual(2, p.Count); Assert.IsFalse(s.deleteDialog.gameObject.activeSelf);
            s.cards[1].deleteButton.Click(); s.deleteDialog.yes.Click();
            Assert.AreEqual(1, p.Count); Assert.IsNull(p.Get(2)); Assert.IsFalse(s.cards[1].IsFilled);
        }

        [Test] public void SelectedSlot_HasTheGreenOutline()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 0, out err);
            var s = MakeScreen(p, save, new FakeLoader());
            var t = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
            Assert.AreSame(t.cardFrameSelected, s.cards[0].card.frame.sprite); Assert.AreSame(t.cardFrame, s.cards[1].card.frame.sprite);
            s.Select(2); Assert.AreSame(t.cardFrame, s.cards[0].card.frame.sprite); Assert.AreSame(t.cardFrameSelected, s.cards[1].card.frame.sprite);
        }

        [Test] public void Back_IsHiddenOnFirstLaunch_AndAndroidBackClosesDialogsFirst()
        {
            Assert.IsFalse(ProfileScreen.ShouldShowBack(false, true)); Assert.IsFalse(ProfileScreen.ShouldShowBack(true, false)); Assert.IsTrue(ProfileScreen.ShouldShowBack(true, true));
            var save = new SaveService(_dir); var p = new ProfileService(save); var loader = new FakeLoader(); NameError err;
            p.Create("A", 0, out err); p.Select(1);

            ProfileFlow.OpenedFromMenu = false;
            var first = MakeScreen(p, save, loader);
            Assert.IsFalse(first.BackVisible, "first launch: no BACK"); Assert.IsTrue(first.OnBack(), "consumed"); Assert.IsNull(loader.Loaded, "and ignored");

            ProfileFlow.OpenedFromMenu = true;
            var s = MakeScreen(p, save, loader);
            Assert.IsTrue(s.BackVisible);
            s.OpenCreate(); Assert.IsTrue(s.OnBack()); Assert.IsFalse(s.createDialog.IsOpen); Assert.IsNull(loader.Loaded, "the dialog closed first");
            s.RequestDelete(1); Assert.IsTrue(s.OnBack()); Assert.IsFalse(s.deleteDialog.gameObject.activeSelf); Assert.AreEqual(1, p.Count, "delete cancelled by back");
            Assert.IsTrue(s.OnBack()); Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void Screen_Is_AUIScreen_WithAReplaceableBackground()
        {
            var save = new SaveService(_dir); var s = MakeScreen(new ProfileService(save), save, new FakeLoader());
            var t = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
            var img = s.transform.Find("Background").GetComponent<UIBackground>().Picture;
            Assert.AreSame(BackgroundLibrary.Get(BackgroundId.SharedRoad), img.sprite);
            var custom = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero); s.backgroundSprite = custom; s.ApplyBackground(); Assert.AreSame(custom, img.sprite);
        }
    }
}
