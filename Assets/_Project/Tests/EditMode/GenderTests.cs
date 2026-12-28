using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    public class GenderTests
    {
        string _dir;
        readonly List<GameObject> _made = new List<GameObject>();

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_gender_" + Guid.NewGuid().ToString("N")); ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; UIShimmer.ResetForTests(); }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; SplashFlow.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu; UIShimmer.ResetForTests();
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        GenderScreen MakeGender(ProfileService p, ISceneLoader loader)
        {
            var host = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(host);
            var s = GenderScreen.Build(Theme(), host.transform); s.Bind(p, loader); return s;
        }

        ProfileScreen MakeProfileScreen(ProfileService p, ISaveService save, ISceneLoader loader)
        {
            var host = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(host);
            var s = ProfileScreen.Build(Theme(), host.transform); s.Bind(p, save, loader); return s;
        }

        // ---------------------------------------------------------------- data
        [Test] public void Gender_IsSavedPerProfile()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 0, out err); p.Create("B", 1, out err);
            Assert.AreEqual(Gender.Unset, p.Get(1).gender);
            Assert.IsTrue(p.SetGender(2, Gender.Female)); Assert.IsFalse(p.SetGender(3, Gender.Male), "no such profile");
            var again = new ProfileService(save);
            Assert.AreEqual(Gender.Unset, again.Get(1).gender); Assert.AreEqual(Gender.Female, again.Get(2).gender);
            again.Select(2); Assert.AreEqual(Gender.Female, again.Current.gender, "the accessor for the garage / character screens");
        }

        [Test] public void OldSave_WithoutAGenderField_LoadsAsUnset_AndKeepsEverything()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "profiles.json"), "{\"currentId\":2,\"profiles\":[{\"id\":1,\"name\":\"Old One\",\"colorIndex\":3},{\"id\":2,\"name\":\"Old Two\",\"colorIndex\":4}]}");
            var p = new ProfileService(new SaveService(_dir));
            Assert.AreEqual(2, p.Count); Assert.AreEqual(2, p.CurrentId); Assert.AreEqual("Old One", p.Get(1).name); Assert.AreEqual(3, p.Get(1).colorIndex);
            Assert.AreEqual(Gender.Unset, p.Get(1).gender); Assert.AreEqual(Gender.Unset, p.Get(2).gender);
        }

        [Test] public void MigratedSingleSlotProfile_StartsUnset()
        {
            var save = new SaveService(_dir); save.Save("progress", new RealDrive.Levels.ProgressData { coins = 9 });
            var p = new ProfileService(save); Assert.AreEqual(Gender.Unset, p.Current.gender); Assert.AreEqual(SceneNames.Gender, ProfileFlow.EntryScene(p));
        }

        // ---------------------------------------------------------------- screen
        [Test] public void Continue_IsAlwaysActive_SavesTheSelectionAndGoesToTheMenu()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); var loader = new FakeLoader(); NameError err;
            p.Create("A", 0, out err); p.Select(1);
            var s = MakeGender(p, loader);
            Assert.AreEqual(Gender.Unset, s.Selected, "nothing is pre-selected"); Assert.IsTrue(s.continueButton.Interactable, "PROMPT_62: never grey");
            foreach (var c in s.cards) Assert.IsFalse(c.badge.gameObject.activeSelf);

            s.cards[1].selectArea.onClick.Invoke();
            Assert.AreEqual(Gender.Female, s.Selected); Assert.IsTrue(s.continueButton.Interactable);
            Assert.IsTrue(s.cards[1].badge.gameObject.activeSelf); Assert.IsFalse(s.cards[0].badge.gameObject.activeSelf);
            Assert.AreSame(SlantArt.Need().portraitBoxOn, s.cards[1].card.frame.sprite); Assert.AreSame(SlantArt.Need().portraitBox, s.cards[0].card.frame.sprite);
            s.cards[0].selectArea.onClick.Invoke(); Assert.AreEqual(Gender.Male, s.Selected);

            s.continueButton.Click();
            Assert.AreEqual(Gender.Male, p.Current.gender); Assert.AreEqual(Gender.Male, new ProfileService(save).Get(1).gender, "saved");
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void Back_OnlyWhenOpenedFromCreate_AndAndroidBackFollowsIt()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); var loader = new FakeLoader(); NameError err;
            p.Create("A", 0, out err); p.Select(1);
            var fromPlay = MakeGender(p, loader);
            Assert.IsFalse(fromPlay.BackVisible); Assert.IsTrue(fromPlay.OnBack(), "consumed"); Assert.IsNull(loader.Loaded, "and ignored");
            GenderFlow.OpenedFromCreate = true;
            var fromCreate = MakeGender(p, loader);
            Assert.IsTrue(fromCreate.BackVisible); Assert.IsTrue(fromCreate.OnBack());
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target);
        }

        [Test] public void Play_OnAnUnsetProfile_GoesToGender_OnASetProfile_ToTheMenu()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); var loader = new FakeLoader(); NameError err;
            p.Create("A", 0, out err); p.Create("B", 1, out err); p.SetGender(2, Gender.Female);
            var s = MakeProfileScreen(p, save, loader);
            s.cards[0].playButton.Click(); Assert.AreEqual(1, p.CurrentId); Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.Gender, LoadingFlow.Target);
            Assert.IsFalse(GenderFlow.OpenedFromCreate, "no BACK when opened from PLAY");
            s.cards[1].playButton.Click(); Assert.AreEqual(2, p.CurrentId); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void AfterCreate_DefaultsToTheGenderScreen_AndIsReplaceable()
        {
            Assert.IsNotNull(ProfileFlow.AfterCreate, "default hook: create -> Gender");
            Assert.DoesNotThrow(() => ProfileFlow.GoToGender(new ProfileEntry { id = 1 }), "no services in edit mode: nothing happens");
            ProfileFlow.AfterCreate = null; ProfileFlow.ResetToDefault(); Assert.IsNotNull(ProfileFlow.AfterCreate);
        }

        [Test] public void Portraits_AreTinted_WithTheAvatarColour_AndReplaceable()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err;
            p.Create("A", 4, out err); p.Select(1);
            var s = MakeGender(p, new FakeLoader());
            var red = ProfileFlow.ColorFor(4);
            foreach (var c in s.cards) { Assert.AreEqual(red, c.jacket.color); Assert.Less(c.hair.color.r, red.r, "hair is darker"); Assert.IsNotNull(c.jacket.sprite); Assert.IsNotNull(c.skin.sprite); Assert.IsNotNull(c.hair.sprite); }
            Assert.AreNotSame(s.cards[0].skin.sprite, s.cards[1].skin.sprite, "male and female art differ");
            var custom = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
            s.cards[0].SetLibrary(null, 0);   // no library portrait -> the replace slot is the fallback (with the library, its portrait wins)
            s.cards[0].portraitSprite = custom; s.cards[0].SetColor(red);
            Assert.IsTrue(s.cards[0].customPortrait.gameObject.activeSelf); Assert.AreSame(custom, s.cards[0].customPortrait.sprite); Assert.IsFalse(s.cards[0].skin.gameObject.activeSelf);
            Assert.IsFalse(s.cards[1].customPortrait.gameObject.activeSelf);
        }

        [Test] public void Prefab_HasEveryField_AndOnlyContinueShimmers()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GenderScreen.prefab");
            Assert.IsNotNull(prefab, "build it: Real Drive > UI > Build Gender Screen");
            var s = prefab.GetComponent<GenderScreen>(); Assert.IsNotNull(s);
            Assert.IsNotNull(s.titleBanner); Assert.IsNotNull(s.continueButton); Assert.IsNotNull(s.backButton); Assert.AreEqual(2, s.cards.Length);
            Assert.AreEqual(Gender.Male, s.cards[0].gender); Assert.AreEqual(Gender.Female, s.cards[1].gender);
            foreach (var c in s.cards)
            {
                Assert.IsNotNull(c); Assert.IsNotNull(c.card); Assert.IsNotNull(c.glowImage); Assert.IsNotNull(c.jacket); Assert.IsNotNull(c.skin); Assert.IsNotNull(c.hair); Assert.IsNotNull(c.customPortrait);
                Assert.IsNotNull(c.badge); Assert.IsNotNull(c.badgeCheck.sprite); Assert.IsNotNull(c.label); Assert.IsNotNull(c.selectArea);
            }
            Assert.AreEqual("MALE", s.cards[0].label.text); Assert.AreEqual("FEMALE", s.cards[1].label.text);
            var shimmers = prefab.GetComponentsInChildren<UIShimmer>(true);
            Assert.AreEqual(1, shimmers.Length, "CONTINUE only"); Assert.AreSame(s.continueButton.shimmer, shimmers[0]); Assert.IsNull(s.backButton.shimmer);
            var so = new SerializedObject(s); Assert.IsNull(so.FindProperty("backgroundSprite").objectReferenceValue); Assert.IsNotNull(so.FindProperty("background").objectReferenceValue);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Gender.unity"));
        }

        // ---------------------------------------------------------------- part A: kit fixes
        [Test] public void SquareIconButtons_ScaleTheIconTo55Percent_AndCentreIt()
        {
            var t = Theme(); var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            foreach (var icon in new[] { UiIcon.Trash, UiIcon.Close, UiIcon.Back })
            {
                var b = KitFactory.Button(t, "Sq", host.transform, "", ButtonVariant.SquareRed, new Vector2(80, 80), icon);
                var r = b.icon.rectTransform; Assert.AreEqual(44f, r.sizeDelta.y, 0.01f, icon + " = 55% of 80"); Assert.AreEqual(r.sizeDelta.x, r.sizeDelta.y);
                Assert.AreEqual(new Vector2(0.5f, 0.5f), r.anchorMin); Assert.AreEqual(0f, r.anchoredPosition.x); Assert.Less(Mathf.Abs(r.anchoredPosition.y), 6f);
            }
            var bar = KitFactory.CreateTopBar(t, host.transform); _made.Add(bar.gameObject);
            Assert.AreEqual(82f * 0.55f, bar.back.icon.rectTransform.sizeDelta.y, 0.01f, "top bar back");
        }

        [Test] public void ProfileCardTrashButton_UsesTheFix()
        {
            var save = new SaveService(_dir); var p = new ProfileService(save); NameError err; p.Create("A", 0, out err);
            var s = MakeProfileScreen(p, save, new FakeLoader());
            var del = s.cards[0].deleteButton; Assert.AreEqual(del.GetComponent<RectTransform>().sizeDelta.y * 0.55f, del.icon.rectTransform.sizeDelta.y, 0.01f);
        }

        [Test] public void ButtonLabels_AutoShrinkToSixtyPercent_WithMarginsForTheSlant()
        {
            var t = Theme(); var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            var locked = KitFactory.Button(t, "Locked", host.transform, "LOCKED", ButtonVariant.Green, new Vector2(280, 100), UiIcon.Lock);
            var l = locked.label; Assert.IsTrue(l.enableAutoSizing); Assert.AreEqual(l.fontSizeMax * 0.6f, l.fontSizeMin, 0.01f);
            Assert.AreEqual(46f, -l.rectTransform.offsetMax.x, "right margin keeps text off the slanted edge"); Assert.GreaterOrEqual(l.rectTransform.offsetMin.x, 100f, "icon is taken into account");
            var small = KitFactory.Button(t, "Small", host.transform, "CANCEL", ButtonVariant.Red, new Vector2(210, 62));
            Assert.IsTrue(small.label.enableAutoSizing); Assert.AreEqual(small.label.fontSizeMax * 0.6f, small.label.fontSizeMin, 0.01f);
        }

        [Test] public void Theme_HasThePortraitsAndCheckIcon()
        {
            var t = Theme(); var missing = new List<string>(); Assert.IsTrue(t.Validate(missing), string.Join(", ", missing));
            Assert.AreEqual(6, t.portraits.Length); Assert.IsNotNull(t.Icon(UiIcon.Check));
        }

        // ---------------------------------------------------------------- input regression (buttons must receive pointer events)
        [Test] public void UIButton_ReceivesPointerEvents_ThroughTheEventSystemDispatcher()
        {
            var t = Theme(); var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            var b = KitFactory.Button(t, "B", host.transform, "GO", ButtonVariant.Green, new Vector2(300, 100));
            int clicks = 0; b.Clicked += () => clicks++;
            Assert.IsTrue(b.enabled, "a disabled behaviour is skipped by ExecuteEvents: the button would never get a click");
            var ev = new UnityEngine.EventSystems.PointerEventData(null);
            Assert.IsTrue(UnityEngine.EventSystems.ExecuteEvents.Execute(b.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler), "pointer down delivered");
            Assert.IsTrue(UnityEngine.EventSystems.ExecuteEvents.Execute(b.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler), "pointer click delivered");
            Assert.AreEqual(1, clicks);
            b.Interactable = false; UnityEngine.EventSystems.ExecuteEvents.Execute(b.gameObject, ev, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler); Assert.AreEqual(1, clicks, "disabled look = no click");
        }

        [Test] public void KitScreenPrefabs_AllButtonsEnabled_NoFullScreenRaycastBlockers_AndHaveRaycasters()
        {
            foreach (var path in new[] { "GenderScreen", "ProfileScreen" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/" + path + ".prefab"); Assert.IsNotNull(prefab, path);
                var buttons = prefab.GetComponentsInChildren<UIButton>(true); Assert.Greater(buttons.Length, 1, path);
                foreach (var b in buttons) { Assert.IsTrue(b.enabled, path + "/" + b.name + " must stay enabled to receive clicks"); Assert.IsTrue(b.GetComponent<Image>().raycastTarget, b.name + " needs a raycast target"); }
                var group = prefab.GetComponent<CanvasGroup>(); Assert.IsTrue(group.interactable && group.blocksRaycasts, path + " CanvasGroup");
                foreach (var g in prefab.GetComponentsInChildren<Graphic>(false))   // active ones only: modal dialogs (dim overlays) start hidden and are fine
                {
                    if (!g.raycastTarget || g.transform == prefab.transform || g.GetComponentInParent<UIButton>(true) != null) continue;
                    var r = g.rectTransform; bool fullScreen = r.anchorMin == Vector2.zero && r.anchorMax == Vector2.one && r.offsetMin.magnitude < 1f && r.offsetMax.magnitude < 1f;
                    Assert.IsFalse(fullScreen, path + "/" + g.name + " is a full-screen raycast target that would swallow clicks");
                }
            }
            foreach (var scene in new[] { "Gender", "Profile" })
            {
                var text = File.ReadAllText("Assets/_Project/Scenes/" + scene + ".unity");
                Assert.IsTrue(text.Contains("m_Script: {fileID: 11500000, guid: 8764405368a9ed948af2799cf4880ac1"), scene + " canvas needs a GraphicRaycaster");
                Assert.IsTrue(text.Contains("m_RenderMode: 0"), scene + " canvas is screen-space overlay");
            }
        }

        [Test] public void EnsureEventSystem_UsesTheInputSystemModule_MatchingThePlayerSettings()
        {
            foreach (var old in UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            UiFactory.EnsureEventSystem();
            var es = UnityEngine.Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>(); Assert.IsNotNull(es); _made.Add(es.gameObject);
            Assert.IsNotNull(es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>());
            Assert.IsNull(es.GetComponent<UnityEngine.EventSystems.StandaloneInputModule>(), "the project uses the new Input System only");
            var settings = File.ReadAllText("ProjectSettings/ProjectSettings.asset");
            StringAssert.Contains("activeInputHandler: 1", settings);
            UiFactory.EnsureEventSystem(); Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include).Length, "never a second EventSystem");
        }
    }
}
