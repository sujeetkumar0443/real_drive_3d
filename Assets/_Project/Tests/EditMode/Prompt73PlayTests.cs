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
    /// <summary>PROMPT_73: the real scenes in play mode, from Bootstrap: Main Menu, START, Select Mode, TAXI MISSIONS, Level Selection and back, pressed through the event system. No error may be logged.</summary>
    public class Prompt73PlayTests
    {
        static string Saves => Path.Combine(Application.persistentDataPath, "Saves");
        static string Backup => Saves + "_p73bak";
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

        /// <summary>A tap: whatever the event system finds at this place must belong to the wanted button.</summary>
        static void Tap(Component button, float u = 0.5f, float v = 0.5f)
        {
            var rt = (RectTransform)button.transform; var r = rt.rect; var hits = new List<RaycastResult>();
            var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(new Vector2(Mathf.Lerp(r.xMin, r.xMax, u), Mathf.Lerp(r.yMin, r.yMax, v)))) };
            EventSystem.current.RaycastAll(data, hits);
            Assert.Greater(hits.Count, 0, button.name + ": nothing under the finger"); Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(rt), $"{button.name} at {data.position} ({r} scale {rt.lossyScale.x}) is covered by {hits[0].gameObject.name}, screen {Screen.width}x{Screen.height}");
            button.GetComponent<UIButton>().Click();
        }

        [UnityTest, Timeout(600000), Explicit("Run it alone: the test runner enters play mode only once per run and Audio52BootTests needs that")]
        public IEnumerator Menu_Mode_Level_AndBack()
        {
            if (Directory.Exists(Backup)) { if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves); }   // a crashed run: the backup is the real one
            if (Directory.Exists(Saves)) Directory.Move(Saves, Backup);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity"); LogAssert.ignoreFailingMessages = true; yield return new EnterPlayMode(); LogAssert.ignoreFailingMessages = true; Application.logMessageReceived += Note;
            while (Application.isPlaying && GameServices.Instance == null) yield return null;   // not Until: the test runner steps the first inner loop once more after play mode, when there are no services
            yield return PrivacyPopupPresser.Accept(90f); Assert.IsTrue(PrivacyPopupPresser.Done, "stuck in " + SceneManager.GetActiveScene().name);
            var services = GameServices.Instance; Assert.IsNotNull(services.Get<ProfileService>(), "ProfileService"); Assert.IsNotNull(services.Get<ISaveService>(), "ISaveService"); Assert.IsNotNull(_errors, "list");
            var profiles = services.Get<ProfileService>(); var e = profiles.Create("TESTER", 2, out _); Assert.IsNotNull(e); profiles.Select(e.id);
            var daily = new DailyRewardService(services.Get<ISaveService>(), e.id); daily.Claim();   // today's gift is taken: its pop-up does not cover the menu
            Ads.Service = null;   // no simulated full-screen ad between Select Mode and Level Selection (nobody closes it here; Prompt65Tests cover the ads)
            var loader = services.Get<ISceneLoader>(); yield return Until(() => loader.Load(SceneNames.MainMenu), 60f, "loader busy"); yield return Arrive(SceneNames.MainMenu);

            var menu = Object.FindAnyObjectByType<MainMenuScreen>(); Assert.AreEqual("TESTER", menu.nameText.text); StringAssert.StartsWith("NEXT REWARD IN", menu.nextRewardText.text); Assert.IsFalse(menu.readyBadge.activeSelf);
            foreach (var b in new[] { menu.garageButton, menu.coinsButton, menu.settingsButton, menu.gearButton }) { var rt = (RectTransform)b.transform; Assert.AreEqual(1f, b.GetComponent<CanvasGroup>().alpha, b.name); Assert.IsTrue(rt.gameObject.activeInHierarchy); }
            Tap(menu.playButton); yield return Arrive(SceneNames.ModeSelection);

            var mode = Object.FindAnyObjectByType<ModeSelectionScreen>(); Tap(mode.Card(GameMode.Challenges)); Assert.IsTrue(mode.toast.IsShowing, "locked: only a message"); Assert.AreEqual(SceneNames.ModeSelection, SceneManager.GetActiveScene().name);
            Tap(mode.Card(GameMode.TaxiMissions), 0.985f, 0.97f);   // the top right corner of the card, where the box of FREE ROAM begins
            yield return Arrive(SceneNames.LevelSelection);

            var level = Object.FindAnyObjectByType<LevelSelectionScreen>(); Assert.AreEqual(1, level.SelectedLevel); Tap(level.BadgeFor(1)); Tap(level.BadgeFor(2)); Assert.IsTrue(level.toast.IsShowing); Assert.AreEqual(1, level.SelectedLevel);
            Tap(level.nextButton); yield return Until(() => level.pageGroup.alpha >= 1f, 3f, "page change"); Assert.AreEqual(1, level.Page); Tap(level.prevButton); yield return Until(() => level.pageGroup.alpha >= 1f, 3f, "page change"); Assert.AreEqual(0f, level.pageRoot.anchoredPosition.x, 0.01f);
            Tap(level.backButton); yield return Arrive(SceneNames.ModeSelection); mode = Object.FindAnyObjectByType<ModeSelectionScreen>(); Tap(mode.backButton); yield return Arrive(SceneNames.MainMenu);
            CollectionAssert.IsEmpty(_errors);
        }
    }
}
