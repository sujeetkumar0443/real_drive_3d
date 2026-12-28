using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_74: Daily Reward, Free Coins and Settings in play mode, from Bootstrap, pressed through the event system: the pop-up over the menu, CLAIM with the coins counting up, OK, Free Coins and back, Settings, Credits and back. No error may be logged.</summary>
    public class Prompt74PlayTests
    {
        static string Saves => Path.Combine(Application.persistentDataPath, "Saves");
        static string Backup => Saves + "_p74bak";
        readonly List<string> _errors = new List<string>();

        void Note(string text, string stack, LogType type) { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errors.Add(text + "\n" + stack); }

        /// <summary>Leaves play mode (also after a failure) and puts the developer's own save files back.</summary>
        [UnityTearDown] public IEnumerator Restore()
        {
            Application.logMessageReceived -= Note; if (Application.isPlaying) yield return new ExitPlayMode();
            if (!Directory.Exists(Backup)) yield break; if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves);
        }

        static IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done()) { Assert.Less(Time.realtimeSinceStartup, end, "timed out: " + what); yield return null; } }

        static IEnumerator Arrive(string scene)
        {
            yield return Until(() => SceneManager.GetActiveScene().name == scene, 120f, "loading " + scene); yield return Until(() => Object.FindAnyObjectByType<SlantFx>() != null, 10f, scene + " screen");
            var fx = Object.FindAnyObjectByType<SlantFx>(); Assert.Less(fx.Seconds, 0.6f, "the slide-in starts with the scene"); yield return Until(() => fx.IntroDone, 10f, scene + " slide-in"); Assert.IsFalse(fx.fade.enabled); yield return null; yield return null;
        }

        static void Tap(Component button, float u = 0.5f, float v = 0.5f)
        {
            var rt = (RectTransform)button.transform; var r = rt.rect; var hits = new List<RaycastResult>();
            var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(new Vector2(Mathf.Lerp(r.xMin, r.xMax, u), Mathf.Lerp(r.yMin, r.yMax, v)))) };
            EventSystem.current.RaycastAll(data, hits);
            Assert.Greater(hits.Count, 0, button.name + ": nothing under the finger"); Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(rt), $"{button.name} at {data.position} ({r} scale {rt.lossyScale.x}) is covered by {hits[0].gameObject.name}, screen {Screen.width}x{Screen.height}");
            button.GetComponent<UIButton>().Click();
        }

        static IEnumerator Intro(Component screen, string what) { var fx = screen.GetComponent<SlantFx>(); Assert.IsNotNull(fx, what); yield return Until(() => fx.IntroDone, 10f, what + " slide-in"); yield return null; yield return null; }
        static IEnumerator Wait(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }

        [UnityTest, Timeout(600000), Explicit("Run it alone: the test runner enters play mode only once per run")]
        public IEnumerator DailyReward_FreeCoins_Settings()
        {
            if (Directory.Exists(Backup)) { if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves); }
            if (Directory.Exists(Saves)) Directory.Move(Saves, Backup);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity"); LogAssert.ignoreFailingMessages = true; yield return new EnterPlayMode(); LogAssert.ignoreFailingMessages = true; Application.logMessageReceived += Note;
            while (Application.isPlaying && GameServices.Instance == null) yield return null;
            yield return Wait(0.1f);   // the test runner steps the first nested enumerator once more after play mode: it must be a harmless one
            yield return PrivacyPopupPresser.Accept(90f); Assert.IsTrue(PrivacyPopupPresser.Done, "stuck in " + SceneManager.GetActiveScene().name);
            var services = GameServices.Instance; var profiles = services.Get<ProfileService>(); var e = profiles.Create("TESTER", 2, out _); Assert.IsNotNull(e); profiles.Select(e.id);
            Ads.Service = null;
            var loader = services.Get<ISceneLoader>(); yield return Until(() => loader.Load(SceneNames.MainMenu), 60f, "loader busy"); yield return Arrive(SceneNames.MainMenu);

            // Daily Reward over the menu: opens by itself with a gift ready
            var menu = Object.FindAnyObjectByType<MainMenuScreen>(); yield return Until(() => menu.DailyPopup != null, 15f, "daily pop-up");
            var daily = menu.DailyPopup; yield return Intro(daily, "daily"); Assert.AreEqual("0", daily.coinsText.text);
            Tap(daily.claimButton); Assert.IsTrue(daily.PopupOpen); yield return Wait(3f);
            Assert.AreEqual("100", daily.coinsText.text, "the balance counted up"); Assert.IsFalse(daily.coinFly.enabled, "the coins landed"); foreach (var c in daily.coinFly.coins) Assert.IsFalse(c.enabled);
            Tap(daily.popup.okButton); yield return null; yield return null; Assert.IsTrue(menu.DailyPopup == null, "OK closes the pop-up"); Assert.AreEqual("100", menu.coinsText.text);

            // Free Coins: open, close, open again (the slide-in replays)
            Tap(menu.coinsButton); yield return null; var coins = Object.FindAnyObjectByType<GetCoinsScreen>(); Assert.IsNotNull(coins); yield return Until(() => coins.GetComponent<CanvasGroup>().blocksRaycasts, 5f, "screen fade"); yield return Intro(coins, "free coins");
            Assert.AreEqual("100", coins.coinsText.text); Tap(coins.backButton); yield return Wait(1f); Assert.IsFalse(coins.gameObject.activeInHierarchy, "BACK closes Free Coins");
            Tap(menu.coinsButton); var group = coins.GetComponent<CanvasGroup>(); yield return null; Assert.Less(coins.fx.Seconds, 0.2f, "the slide-in replays from the start"); yield return Until(() => group.blocksRaycasts, 5f, "screen fade"); Assert.Greater(coins.fx.Seconds, 0.1f, "and is not restarted after the fade"); yield return Intro(coins, "free coins again"); Tap(coins.backButton); yield return Wait(1f);

            // Settings: a switch, a choice, Credits, BACK
            Tap(menu.settingsButton); yield return Arrive(SceneNames.Settings);
            var settings = Object.FindAnyObjectByType<SettingsScreen>(); var art = SlantArt.Need();
            Tap(settings.soundToggle); Assert.AreEqual("OFF", settings.soundToggle.label.text); Assert.AreSame(art.switchOff, settings.soundToggle.GetComponent<UnityEngine.UI.Image>().sprite); yield return Wait(0.3f); Assert.AreSame(art.switchOff, settings.soundToggle.GetComponent<UnityEngine.UI.Image>().sprite, "stays off after the press animation");
            Tap(settings.soundToggle); Assert.AreEqual("ON", settings.soundToggle.label.text);
            Tap(settings.creditsButton); yield return Wait(0.3f); Assert.IsTrue(settings.credits.IsOpen);
            Assert.Throws<AssertionException>(() => Tap(settings.closeButton), "the Credits view covers the X");
            Tap(settings.credits.okButton); yield return Wait(0.3f); Assert.IsFalse(settings.credits.IsOpen);
            Tap(settings.backButton); yield return Arrive(SceneNames.MainMenu);
            File.WriteAllText("Logs/p74_walk.txt", "walked to the end, errors: " + _errors.Count + "\n" + string.Join("\n", _errors));
            CollectionAssert.IsEmpty(_errors);
        }
    }
}
