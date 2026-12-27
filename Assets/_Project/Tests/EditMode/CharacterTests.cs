using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class CharacterTests
    {
        string _dir;
        readonly List<GameObject> _made = new List<GameObject>();

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_char_" + Guid.NewGuid().ToString("N")); ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; UIShimmer.ResetForTests(); }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; LoadingFlow.Target = SceneNames.MainMenu; UIShimmer.ResetForTests();
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        static CharacterLibrary Lib() => AssetDatabase.LoadAssetAtPath<CharacterLibrary>("Assets/_Project/Resources/CharacterLibrary.asset");

        GenderScreen MakeGender(ProfileService p, ISceneLoader loader)
        {
            var host = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(host);
            var s = GenderScreen.Build(Theme(), host.transform); s.Bind(p, loader); return s;
        }

        ProfileService NewProfile(out SaveService save)
        {
            save = new SaveService(_dir); var p = new ProfileService(save); NameError err; p.Create("A", 0, out err); p.Select(1); return p;
        }

        // ---------------------------------------------------------------- library
        [Test] public void Library_HasTenMaleAndTenFemaleEntries_WithNamesPrefabsAndPortraits()
        {
            var lib = Lib(); Assert.IsNotNull(lib, "build it: Real Drive > Characters > Build Character Library");
            Assert.AreEqual(10, lib.male.Length); Assert.AreEqual(10, lib.female.Length);
            Assert.AreEqual(10, lib.Count(Gender.Male)); Assert.AreEqual(10, lib.Count(Gender.Female));
            for (int i = 0; i < 10; i++)
                foreach (var g in new[] { Gender.Male, Gender.Female })
                {
                    var e = lib.Get(g, i); Assert.IsNotNull(e, g + " " + i);
                    Assert.AreEqual("DRIVER " + (i + 1), e.displayName); Assert.IsNotNull(e.prefab, g + " prefab " + i); Assert.IsNotNull(e.portrait, g + " portrait " + i);
                }
            Assert.AreEqual(lib.Get(Gender.Male, 9), lib.Get(Gender.Male, -1), "Get wraps"); Assert.AreEqual(lib.Get(Gender.Female, 0), lib.Get(Gender.Female, 10));
        }

        [Test] public void EveryPrefab_HasAnAnimatorWithAValidHumanoidAvatar_AndNoMissingMaterialOrShader()
        {
            var lib = Lib(); Assert.IsNotNull(lib);
            foreach (var g in new[] { Gender.Male, Gender.Female })
                for (int i = 0; i < lib.Count(g); i++)
                {
                    var e = lib.Get(g, i); string who = g + " " + i;
                    var anim = e.prefab.GetComponent<Animator>(); Assert.IsNotNull(anim, who + " Animator");
                    Assert.IsNotNull(anim.avatar, who + " avatar"); Assert.IsTrue(anim.avatar.isValid, who + " avatar valid"); Assert.IsTrue(anim.avatar.isHuman, who + " humanoid");
                    var renderers = e.prefab.GetComponentsInChildren<Renderer>(true); Assert.IsNotEmpty(renderers, who + " renderers");
                    var mats = new HashSet<Material>();
                    foreach (var r in renderers)
                        foreach (var m in r.sharedMaterials)
                        {
                            Assert.IsNotNull(m, who + " missing material"); Assert.IsNotNull(m.shader, who + " null shader");
                            Assert.AreEqual("Universal Render Pipeline/Lit", m.shader.name, who + " must be URP, not Standard/pink");
                            Assert.IsNotNull(m.GetTexture("_BaseMap"), who + " base texture"); mats.Add(m);
                        }
                    Assert.AreEqual(1, mats.Count, who + ": one material per character");
                }
        }

        [Test] public void Wrap_GoesNineToZero_AndZeroToNine()
        {
            Assert.AreEqual(0, CharacterLibrary.Wrap(10, 10)); Assert.AreEqual(9, CharacterLibrary.Wrap(-1, 10)); Assert.AreEqual(3, CharacterLibrary.Wrap(3, 10)); Assert.AreEqual(0, CharacterLibrary.Wrap(5, 0));
        }

        // ---------------------------------------------------------------- profile
        [Test] public void LookIndex_SavesAndLoads_PerProfile_AndIsClamped()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 1, out err);
            Assert.IsTrue(p.SetLook(1, Gender.Male, 4)); Assert.IsTrue(p.SetLook(2, Gender.Female, 7)); Assert.IsFalse(p.SetLook(3, Gender.Male, 1));
            var again = new ProfileService(save);
            Assert.AreEqual(4, again.Get(1).characterIndex); Assert.AreEqual(Gender.Male, again.Get(1).gender);
            Assert.AreEqual(7, again.Get(2).characterIndex); Assert.AreEqual(Gender.Female, again.Get(2).gender);
            again.Select(2); Assert.AreEqual(Gender.Female, again.CurrentLook.gender); Assert.AreEqual(7, again.CurrentLook.index);
            again.SetLook(2, Gender.Female, 99); Assert.AreEqual(9, again.Current.characterIndex, "clamped");
            Assert.AreEqual(Gender.Unset, new ProfileService(new SaveService(Path.Combine(_dir, "empty"))).CurrentLook.gender, "no driver chosen");
        }

        [Test] public void OldSave_WithoutALookIndex_LoadsWithZero()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "profiles.json"), "{\"currentId\":1,\"profiles\":[{\"id\":1,\"name\":\"Old\",\"colorIndex\":2,\"_gender\":2}]}");
            var p = new ProfileService(new SaveService(_dir));
            Assert.AreEqual(Gender.Female, p.Current.gender); Assert.AreEqual(0, p.Current.characterIndex);
            Assert.AreEqual(0, p.CurrentLook.index);
        }

        // ---------------------------------------------------------------- screen
        [Test] public void Arrows_BrowseAndWrap_AndShowTheCounterAndTheLibraryPortrait()
        {
            SaveService save; var p = NewProfile(out save); var s = MakeGender(p, new FakeLoader()); var lib = Lib();
            var m = s.cards[0]; var f = s.cards[1];
            Assert.AreEqual(0, m.lookIndex); Assert.AreEqual("1 / 10", m.counter.text);
            Assert.AreSame(lib.Get(Gender.Male, 0).portrait, m.libraryPortrait.sprite); Assert.IsTrue(m.libraryPortrait.gameObject.activeSelf); Assert.IsFalse(m.skin.gameObject.activeSelf, "placeholder hidden");
            m.prevButton.Click(); Assert.AreEqual(9, m.lookIndex, "0 -> 9"); Assert.AreEqual("10 / 10", m.counter.text); Assert.AreSame(lib.Get(Gender.Male, 9).portrait, m.libraryPortrait.sprite);
            m.nextButton.Click(); Assert.AreEqual(0, m.lookIndex, "9 -> 0"); Assert.AreEqual("1 / 10", m.counter.text);
            for (int i = 0; i < 2; i++) f.nextButton.Click();
            Assert.AreEqual(2, f.lookIndex); Assert.AreEqual("3 / 10", f.counter.text); Assert.AreSame(lib.Get(Gender.Female, 2).portrait, f.libraryPortrait.sprite);
            Assert.AreEqual(0, m.lookIndex, "each card browses on its own");
            Assert.IsNull(m.prevButton.shimmer); Assert.IsNull(m.nextButton.shimmer);
        }

        [Test] public void Arrows_DoNotChooseAGender_ContinueThenUsesARandomGenderWithItsFirstLook()
        {
            SaveService save; var p = NewProfile(out save); var s = MakeGender(p, new FakeLoader());
            s.cards[0].nextButton.Click(); s.cards[1].prevButton.Click();
            Assert.AreEqual(Gender.Unset, s.Selected); Assert.IsTrue(s.continueButton.Interactable, "PROMPT_62: never grey"); Assert.IsTrue(s.Continue()); Assert.AreNotEqual(Gender.Unset, p.Current.gender); Assert.AreEqual(0, p.Current.characterIndex, "the browsed look was not chosen");
        }

        [Test] public void Continue_SavesGenderAndTheShownLook()
        {
            SaveService save; var p = NewProfile(out save); var loader = new FakeLoader(); var s = MakeGender(p, loader);
            for (int i = 0; i < 2; i++) s.cards[1].nextButton.Click();   // female look 3
            s.cards[0].nextButton.Click();                               // male look 2 (not chosen)
            s.cards[1].selectArea.onClick.Invoke(); Assert.IsTrue(s.continueButton.Interactable);
            s.continueButton.Click();
            Assert.AreEqual(Gender.Female, p.Current.gender); Assert.AreEqual(2, p.Current.characterIndex);
            var again = new ProfileService(save); Assert.AreEqual(Gender.Female, again.Get(1).gender); Assert.AreEqual(2, again.Get(1).characterIndex);
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void ReopeningTheScreen_ShowsTheSavedLookOnTheSavedGendersCard()
        {
            SaveService save; var p = NewProfile(out save); p.SetLook(1, Gender.Female, 5);
            var s = MakeGender(p, new FakeLoader());
            Assert.AreEqual(5, s.cards[1].lookIndex); Assert.AreEqual("6 / 10", s.cards[1].counter.text); Assert.AreEqual(0, s.cards[0].lookIndex);
        }

        [Test] public void MissingLibraryPortrait_FallsBackToThePortraitSpriteThenThePlaceholder()
        {
            SaveService save; var p = NewProfile(out save); var s = MakeGender(p, new FakeLoader()); var c = s.cards[0];
            var lib = ScriptableObject.CreateInstance<CharacterLibrary>(); try
            {
                lib.male = new CharacterEntry[10]; for (int i = 0; i < 10; i++) lib.male[i] = new CharacterEntry { displayName = "X" };   // no portraits
                c.SetLibrary(lib, 1);
                Assert.IsFalse(c.libraryPortrait.gameObject.activeSelf); Assert.IsTrue(c.skin.gameObject.activeSelf, "generated placeholder");
                var custom = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
                c.portraitSprite = custom; c.ShowLook(1);
                Assert.IsTrue(c.customPortrait.gameObject.activeSelf); Assert.AreSame(custom, c.customPortrait.sprite); Assert.IsFalse(c.skin.gameObject.activeSelf);
            }
            finally { UnityEngine.Object.DestroyImmediate(lib); }
        }

        [Test] public void Prefab_HasTheNewFields_AndStillOnlyContinueShimmers()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GenderScreen.prefab");
            var s = prefab.GetComponent<GenderScreen>(); Assert.IsNotNull(s);
            foreach (var c in s.cards) { Assert.IsNotNull(c.libraryPortrait); Assert.IsNotNull(c.prevButton); Assert.IsNotNull(c.nextButton); Assert.IsNotNull(c.counter); }
            Assert.AreEqual(1, prefab.GetComponentsInChildren<UIShimmer>(true).Length);
        }
    }
}
