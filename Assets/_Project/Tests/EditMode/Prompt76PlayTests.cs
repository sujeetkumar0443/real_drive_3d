using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_76: a first start from Bootstrap with no save files: splash, loading, privacy, country, profiles, new driver, gender, main menu, pop-ups; every button pressed through the event system. No error may be logged.</summary>
    public class Prompt76PlayTests
    {
        static string Saves => Path.Combine(Application.persistentDataPath, "Saves");
        static string Backup => Saves + "_p76bak";
        readonly List<string> _errors = new List<string>();

        void Note(string text, string stack, LogType type) { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errors.Add(text + "\n" + stack); }

        /// <summary>Leaves play mode (also after a failure) and puts the developer's own save files back.</summary>
        [UnityTearDown] public IEnumerator Restore()
        {
            Application.logMessageReceived -= Note; if (Application.isPlaying) yield return new ExitPlayMode();
            if (!Directory.Exists(Backup)) yield break; if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves);
        }

        static IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done()) { Assert.Less(Time.realtimeSinceStartup, end, "timed out: " + what); yield return null; } }

        static void Tap(Component button)
        {
            var rt = (RectTransform)button.transform; var hits = new List<RaycastResult>();
            var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center)) };
            EventSystem.current.RaycastAll(data, hits);
            Assert.Greater(hits.Count, 0, button.name + ": nothing under the finger"); Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(rt), button.name + " is covered by " + hits[0].gameObject.name);
            button.GetComponent<UIButton>().Click();
        }

        static IEnumerator Wait(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }
        static IEnumerator InScene(string scene) { yield return Until(() => SceneManager.GetActiveScene().name == scene, 180f, "loading " + scene); yield return null; yield return null; }

        static void Tap(RectTransform rt, Action press)
        {
            var hits = new List<RaycastResult>(); var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center)) };
            EventSystem.current.RaycastAll(data, hits);
            Assert.Greater(hits.Count, 0, rt.name + ": nothing under the finger"); Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(rt), rt.name + " is covered by " + hits[0].gameObject.name);
            press();
        }

        [UnityTest, Timeout(600000), Explicit("Run it alone: the test runner enters play mode only once per run")]
        public IEnumerator FirstStart()
        {
            if (Directory.Exists(Backup)) { if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves); }
            if (Directory.Exists(Saves)) Directory.Move(Saves, Backup);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity"); LogAssert.ignoreFailingMessages = true; yield return new EnterPlayMode(); LogAssert.ignoreFailingMessages = true; Application.logMessageReceived += Note;
            var seen = new List<string>(); void Step(string s) { seen.Add(s); Debug.Log("[walk] " + s); }

            yield return InScene(SceneNames.Splash); Step("splash");
            yield return Until(() => SceneManager.GetActiveScene().name == SceneNames.Loading, 90f, "loading screen");
            yield return Until(() => Object.FindAnyObjectByType<LoadingScreen>() != null, 30f, "loading view"); Step("loading: " + Object.FindAnyObjectByType<LoadingScreen>().percentText.text);

            // ---- privacy
            yield return InScene(SceneNames.Privacy); yield return Wait(1.2f);
            var privacy = Object.FindAnyObjectByType<PrivacyScreen>(); Ads.Service = null; Tap(privacy.acceptButton); Step("privacy: ACCEPT");

            // ---- country
            yield return InScene(SceneNames.Country); yield return Wait(1.5f); Ads.Service = null;
            var country = Object.FindAnyObjectByType<CountryScreen>(); var services = GameServices.Instance; var profiles = services.Get<ProfileService>();
            Assert.IsNull(country.SelectedCode, "nothing is read from the phone");
            country.OnBack(); yield return Wait(0.6f); Assert.IsTrue(country.QuitPopupVisible); Tap(country.quitPopup.no); Assert.IsFalse(country.QuitPopupVisible); Step("country: back opens QUIT GAME?, NO closes it");
            var tile = country.tiles[5]; Tap(tile.button.GetComponent<RectTransform>(), () => tile.button.onClick.Invoke()); Assert.AreEqual(tile.code, country.SelectedCode); yield return Wait(0.3f);
            Tap(country.acceptButton); Step("country: chose " + tile.code + ", ACCEPT");

            // ---- profiles and the new driver
            yield return InScene(SceneNames.Profile); yield return Wait(1f);
            var list = Object.FindAnyObjectByType<ProfileScreen>(); Assert.AreEqual(0, profiles.Profiles.Count);
            Tap(list.cards[0].createButton); yield return Wait(0.6f); var d = list.createDialog; Assert.IsTrue(d.IsOpen);
            Tap(d.cancel); Assert.IsFalse(d.IsOpen); Tap(list.cards[0].createButton); yield return Wait(0.6f); Assert.IsTrue(d.IsOpen);
            var dot = d.colorDots[3]; Tap(dot.rectTransform, () => dot.GetComponent<UnityEngine.UI.Button>().onClick.Invoke()); Assert.IsTrue(d.colorRings[3].gameObject.activeSelf);
            Tap(d.skip); yield return Wait(0.3f); Assert.AreEqual(1, profiles.Profiles.Count); Step("new driver: CANCEL, open again, colour 4, SKIP -> " + profiles.Profiles[0].name);

            // ---- gender
            yield return InScene(SceneNames.Gender); yield return Wait(1.5f); Ads.Service = null;
            var gender = Object.FindAnyObjectByType<GenderScreen>(); Assert.IsTrue(gender.BackVisible);
            var female = gender.cards[1]; Tap(female.selectArea.GetComponent<RectTransform>(), () => female.selectArea.onClick.Invoke()); Assert.AreEqual(Gender.Female, gender.Selected);
            Tap(female.nextButton); Assert.AreEqual(1, female.lookIndex); Tap(female.prevButton); Assert.AreEqual(0, female.lookIndex); Tap(female.nextButton);
            Tap(gender.continueButton); Step("gender: FEMALE, look 2, CONTINUE");

            // ---- main menu and its pop-ups
            yield return InScene(SceneNames.MainMenu); yield return Wait(2.5f);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>(); Assert.AreEqual(Gender.Female, profiles.Current.gender); Assert.AreEqual(tile.code, profiles.Current.countryCode); Assert.AreEqual(1, profiles.Current.characterIndex);
            var daily = Object.FindAnyObjectByType<DailyRewardScreen>(); Step("main menu" + (daily != null ? " (daily reward is over it)" : ""));
            if (daily != null) { daily.OnBack(); yield return Wait(1f); }
            menu.OnBack(); yield return Wait(0.6f); Assert.IsTrue(menu.QuitPopupOpen); Tap(menu.quitPopup.no); Assert.IsFalse(menu.QuitPopupOpen); Step("menu: QUIT GAME? NO");

            File.WriteAllText("Logs/p76_walk.txt", string.Join("\n", seen) + "\nerrors: " + _errors.Count + "\n" + string.Join("\n", _errors));
            CollectionAssert.IsEmpty(_errors);
        }
    }
}
