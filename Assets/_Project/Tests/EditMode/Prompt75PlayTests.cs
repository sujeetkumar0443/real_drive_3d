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
    /// <summary>PROMPT_75: Pause over the running game (time stopped), Level Complete and Level Failed in play mode, from Bootstrap, pressed through the event system. No error may be logged.</summary>
    public class Prompt75PlayTests
    {
        static string Saves => Path.Combine(Application.persistentDataPath, "Saves");
        static string Backup => Saves + "_p75bak";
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

        [UnityTest, Timeout(600000), Explicit("Run it alone: the test runner enters play mode only once per run")]
        public IEnumerator Pause_LevelComplete_LevelFailed()
        {
            if (Directory.Exists(Backup)) { if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves); }
            if (Directory.Exists(Saves)) Directory.Move(Saves, Backup);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity"); LogAssert.ignoreFailingMessages = true; yield return new EnterPlayMode(); LogAssert.ignoreFailingMessages = true; Application.logMessageReceived += Note;
            while (Application.isPlaying && GameServices.Instance == null) yield return null;
            yield return Wait(0.1f);
            yield return PrivacyPopupPresser.Accept(90f); Assert.IsTrue(PrivacyPopupPresser.Done, "stuck in " + SceneManager.GetActiveScene().name);
            var services = GameServices.Instance; var profiles = services.Get<ProfileService>(); var e = profiles.Create("TESTER", 2, out _); Assert.IsNotNull(e); profiles.Select(e.id);
            Ads.Service = null;
            var loader = services.Get<ISceneLoader>(); var seen = new List<string>(); void Step(string s) { seen.Add(s); Debug.Log("[walk] " + s); }

            Step("start");
            // ---- Pause over the running game
            yield return Until(() => LevelSelectionFlow.OnPlay(1, loader), 60f, "loader busy"); yield return InScene(SceneNames.GameWorld);
            Step("world loaded");
            yield return Until(() => Object.FindAnyObjectByType<PauseOverlay>() != null && !loader.IsLoading, 120f, "the game"); yield return Wait(2f);
            var pause = Object.FindAnyObjectByType<PauseOverlay>(); var row = (RectTransform)pause.resumeButton.transform.parent; var rest = Vector2.zero;
            Step("opening pause"); Assert.IsTrue(PauseFlow.Open()); Assert.AreEqual(0f, Time.timeScale); yield return null;
            Step("rows x " + row.anchoredPosition.x + " t " + pause.fx.Seconds);
            Assert.Less(row.anchoredPosition.x, -100f, "the rows start outside"); Assert.Less(pause.fx.Seconds, 0.3f);
            yield return Until(() => pause.fx.IntroDone, 10f, "pause slide-in with time stopped"); yield return Wait(0.2f); Assert.AreEqual(rest, row.anchoredPosition); Assert.AreEqual(0f, Time.timeScale);
            Step("pause: slid in with timeScale 0");
            Tap(pause.soundButton); Assert.IsTrue(pause.soundSlash.gameObject.activeSelf); Tap(pause.soundButton); Assert.IsFalse(pause.soundSlash.gameObject.activeSelf);
            Tap(pause.restartButton); yield return Wait(0.3f); Assert.IsTrue(pause.ConfirmOpen); Tap(pause.confirm.no); Assert.IsFalse(pause.ConfirmOpen);
            float before = pause.fx.Seconds; Tap(pause.settingsButton); yield return Wait(0.5f); Assert.IsFalse(pause.IsOpen); Assert.IsTrue(PauseFlow.Back()); yield return Wait(0.3f);
            Assert.IsTrue(pause.IsOpen); Assert.GreaterOrEqual(pause.fx.Seconds, before, "no second slide-in after Settings"); Assert.AreEqual(rest, row.anchoredPosition);
            Tap(pause.resumeButton); Assert.IsFalse(pause.IsOpen); Assert.AreEqual(1f, Time.timeScale);
            yield return Wait(0.5f); Assert.IsTrue(PauseFlow.Open()); yield return null; Assert.Less(pause.fx.Seconds, 0.3f, "it slides in again on the next pause"); yield return Until(() => pause.fx.IntroDone, 10f, "second slide-in"); yield return Wait(0.3f); Tap(pause.resumeButton);
            Step("pause: sound, restart NO, settings and back, resume, reopen");

            // ---- Level Complete
            Assert.IsTrue(LevelResultFlow.ShowComplete(LevelResultFlow.SampleResult(1), loader)); yield return InScene(SceneNames.LevelComplete);
            var done = Object.FindAnyObjectByType<LevelCompleteScreen>(); Assert.IsNotNull(done); var fx = done.GetComponent<SlantFx>();
            Assert.AreEqual(SlantArt.Need().metalGold.shader, done.bannerText.fontSharedMaterial.shader, "gold title");
            Assert.AreEqual(0, done.CoinsShown, "counting starts at 0"); Assert.AreEqual(0f, done.stars[0].rectTransform.localScale.x, "no star yet"); Assert.IsFalse(done.nextButton.GetComponent<CanvasGroup>().blocksRaycasts, "NEXT takes no taps before it is there");
            yield return Until(() => done.stars[0].rectTransform.localScale.x > 0f, 10f, "first star"); yield return Until(() => done.CoinsShown > 0 && done.CoinsShown < done.CoinsTarget, 10f, "coins counting"); Assert.IsTrue(SlantConfetti.Falling(fx.Seconds));
            yield return Until(() => fx.IntroDone && !done.Animating, 15f, "complete intro"); yield return Wait(0.5f);
            Assert.AreEqual(done.CoinsTarget, done.CoinsShown); foreach (var s in done.stars) Assert.AreEqual(1f, s.rectTransform.localScale.x);
            int was = done.CoinsTarget; Tap(done.doubleButton); yield return Until(() => done.CoinsShown == was * 2, 10f, "doubled"); Assert.AreEqual("DOUBLED!", done.doubleButton.label.text);
            Step("complete: stars popped, coins counted, confetti, DOUBLE REWARD " + was + " -> " + done.CoinsShown);
            yield return Wait(0.5f); Tap(done.nextButton); yield return InScene(SceneNames.GameWorld);
            Step("world loaded");
            yield return Until(() => Object.FindAnyObjectByType<PauseOverlay>() != null && !loader.IsLoading, 120f, "level 2"); Assert.AreEqual(2, LevelSession.CurrentLevel); Step("complete: NEXT started level 2"); yield return Wait(2f);

            // ---- Level Failed
            Assert.IsTrue(LevelResultFlow.ShowFailed(LevelResultFlow.SampleFailedResult(2), RealDrive.Results.FailReason.TimeUp, loader)); yield return InScene(SceneNames.LevelFailed);
            var lost = Object.FindAnyObjectByType<LevelFailedScreen>(); Assert.IsNotNull(lost); fx = lost.GetComponent<SlantFx>(); Assert.AreEqual(0, lost.CoinsShown);
            Assert.AreEqual(SlantArt.Need().metalRed.shader, lost.bannerText.fontSharedMaterial.shader, "red title");
            yield return Until(() => lost.CoinsShown > 0, 10f, "coins counting"); yield return Until(() => fx.IntroDone && !lost.Animating, 15f, "failed intro"); yield return Wait(0.5f);
            Assert.AreEqual("+80", lost.coinsValue.text); Assert.IsTrue(lost.ContinueVisible); Assert.IsNotNull(Object.FindAnyObjectByType<SlantRain>());
            Step("failed: coins counted, rain");
            Tap(lost.retryButton); yield return InScene(SceneNames.GameWorld); yield return Until(() => Object.FindAnyObjectByType<PauseOverlay>() != null && !loader.IsLoading, 120f, "retry"); Step("failed: RETRY started the level again"); yield return Wait(2f);

            // ---- and HOME from the pause
            pause = Object.FindAnyObjectByType<PauseOverlay>(); Assert.IsTrue(PauseFlow.Open()); yield return Until(() => pause.fx.IntroDone, 10f, "pause"); yield return Wait(0.3f); Tap(pause.homeButton); yield return Wait(0.3f); Tap(pause.confirm.yes); yield return InScene(SceneNames.MainMenu); Step("pause: HOME -> main menu");
            File.WriteAllText("Logs/p75_walk.txt", string.Join("\n", seen) + "\nerrors: " + _errors.Count + "\n" + string.Join("\n", _errors));
            CollectionAssert.IsEmpty(_errors);
        }
    }
}
