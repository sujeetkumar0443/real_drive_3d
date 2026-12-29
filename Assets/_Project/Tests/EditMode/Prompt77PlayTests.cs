using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using Unity.Profiling;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_77: the Garage in play mode with a fresh save: every button through the event system, buying, selecting, saving, BACK; then draw calls, SetPass and triangles for every car. No error may be logged.</summary>
    public class Prompt77PlayTests
    {
        static string Saves => Path.Combine(Application.persistentDataPath, "Saves");
        static string Backup => Saves + "_p77bak";
        readonly List<string> _errors = new List<string>();

        void Note(string text, string stack, LogType type) { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errors.Add(text + "\n" + stack); }

        /// <summary>Leaves play mode (also after a failure) and puts the developer's own save files back.</summary>
        [UnityTearDown] public IEnumerator Restore()
        {
            Application.logMessageReceived -= Note; if (Application.isPlaying) yield return new ExitPlayMode();
            if (!Directory.Exists(Backup)) yield break; if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves);
        }

        static IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done()) { Assert.Less(Time.realtimeSinceStartup, end, "timed out: " + what); yield return null; } }
        static IEnumerator Wait(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }

        static void Tap(UIButton button)
        {
            var rt = (RectTransform)button.transform; var hits = new List<RaycastResult>();
            var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center)) };
            EventSystem.current.RaycastAll(data, hits);
            Assert.Greater(hits.Count, 0, button.name + ": nothing under the finger"); Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(rt), button.name + " is covered by " + hits[0].gameObject.name);
            button.Click();
        }

        [UnityTest, Timeout(600000), Explicit("Run it alone: the test runner enters play mode only once per run")]
        public IEnumerator Garage()
        {
            if (Directory.Exists(Backup)) { if (Directory.Exists(Saves)) Directory.Delete(Saves, true); Directory.Move(Backup, Saves); }
            if (Directory.Exists(Saves)) Directory.Move(Saves, Backup);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity"); LogAssert.ignoreFailingMessages = true; yield return new EnterPlayMode(); LogAssert.ignoreFailingMessages = true; Application.logMessageReceived += Note;
            var walk = new List<string>(); void Step(string s) { walk.Add(s); Debug.Log("[walk] " + s); }

            yield return Until(() => SceneManager.GetActiveScene().name == SceneNames.Privacy, 180f, "first start"); yield return Wait(1f); Ads.Service = null;
            var services = GameServices.Instance; var profiles = services.Get<ProfileService>(); var save = services.Get<ISaveService>();
            profiles.Create("ALEX", 2, out _); profiles.Select(1);
            save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12000 });
            SceneManager.LoadScene(SceneNames.Garage);
            yield return Until(() => Object.FindAnyObjectByType<GarageScreen>() != null, 60f, "garage"); yield return Wait(2f); Ads.Service = null;
            var screen = Object.FindAnyObjectByType<GarageScreen>(); var viewer = screen.viewer; var catalog = CarCatalog.Load();
            Assert.AreEqual("CITY TAXI", screen.carText.text); Assert.IsTrue(screen.selectButton.gameObject.activeSelf); Step("open: " + screen.carText.text + ", coins " + screen.coinsText.text);

            float yaw = viewer.Rotator.Angle; yield return Wait(1f); Assert.AreNotEqual(yaw, viewer.Rotator.Angle, "the car turns by itself"); Step("turntable turns");
            var at = new Vector2(Screen.width * 0.5f, Screen.height * 0.55f); var hits = new List<RaycastResult>();
            var drag = new PointerEventData(EventSystem.current) { position = at };
            EventSystem.current.RaycastAll(drag, hits); Assert.AreSame(screen.dragArea.gameObject, hits[0].gameObject, "the middle of the screen is free to drag");
            yaw = viewer.Rotator.Angle; ExecuteEvents.Execute(screen.dragArea.gameObject, drag, ExecuteEvents.pointerDownHandler);
            drag.delta = new Vector2(200f, 0f); drag.position += drag.delta; ExecuteEvents.Execute(screen.dragArea.gameObject, drag, ExecuteEvents.dragHandler);
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(yaw, viewer.Rotator.Angle)), 5f); ExecuteEvents.Execute(screen.dragArea.gameObject, drag, ExecuteEvents.pointerUpHandler); Step("drag turns the car");

            Tap(screen.plusButton); yield return Wait(0.8f); Assert.IsTrue(screen.CoinsOpen); Step("+: Free Coins open");
            Object.FindAnyObjectByType<RealDrive.UI.GetCoinsScreen>().GoBack(); yield return Wait(0.8f); Assert.IsFalse(screen.CoinsOpen); Step("+: back in the Garage");
            Tap(screen.cards[4].button); yield return Wait(0.4f); Tap(screen.buyButton); yield return Wait(0.4f);
            Assert.IsTrue(screen.buyButton.gameObject.activeSelf); Assert.AreEqual("12,000", screen.coinsText.text); Step("PATROL 73, BUY without enough coins: nothing bought");
            Tap(screen.cards[1].button); yield return Wait(0.4f); Tap(screen.buyButton); yield return Wait(0.5f);
            Assert.AreEqual("500", screen.coinsText.text); Assert.IsTrue(screen.selectButton.gameObject.activeSelf); Assert.IsTrue(save.TryLoad(ProfileService.ProgressKey(1), out ProgressData kept)); Assert.AreEqual(12000 - 11500, kept.coins); Step("LIGHTBODY PICKUP bought, saved");
            if (screen.selectButton.Interactable) { Tap(screen.selectButton); yield return Wait(0.4f); }
            Assert.IsFalse(screen.selectButton.Interactable); Assert.AreEqual(GarageScreen.SelectedText, screen.selectLabel.text); Step("SELECTED");
            Tap(screen.cards[0].button); yield return Wait(0.4f); Assert.IsTrue(screen.selectButton.Interactable); Tap(screen.selectButton); yield return Wait(0.3f); Assert.IsFalse(screen.selectButton.Interactable); Step("City Taxi selected again");

            // ---- the cost of a frame: the camera and the UI drawn into a 1920x1080 picture, for every car
            var camera = viewer.viewCamera; var rt = new RenderTexture(1920, 1080, 24); camera.targetTexture = rt;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = camera; c.planeDistance = 1f; }
            var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"); var passes = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count"); var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            long maxDraws = 0, maxPasses = 0, maxTris = 0; var table = new System.Text.StringBuilder();
            foreach (var car in catalog.cars)
            {
                screen.Preview(car.id, false); yield return null; yield return null;
                for (int i = 0; i < 3; i++) { camera.Render(); yield return null; }   // the counters lag a frame or two behind: let the car before this one fall out
                long d = 0, p = 0, t = 0;
                for (int i = 0; i < 4; i++) { camera.Render(); yield return null; d = Math.Max(d, draws.LastValue); p = Math.Max(p, passes.LastValue); t = Math.Max(t, tris.LastValue); }
                table.AppendLine($"{car.id} draws {d} setpass {p} tris {t}");
                maxDraws = Math.Max(maxDraws, d); maxPasses = Math.Max(maxPasses, p); maxTris = Math.Max(maxTris, t);
            }
            // the worst screen: a locked car with the message pill open
            screen.Preview("murphy_cruiser", false); screen.toast.Show(GarageScreen.NotEnough); yield return Wait(0.5f);
            {
                long p = 0, d = 0; for (int i = 0; i < 6; i++) { camera.Render(); yield return null; d = Math.Max(d, draws.LastValue); p = Math.Max(p, passes.LastValue); }
                table.AppendLine($"with_message draws {d} setpass {p}"); maxDraws = Math.Max(maxDraws, d); maxPasses = Math.Max(maxPasses, p);
            }
            // the showroom and car alone, without the UI
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.isRootCanvas) c.enabled = false;
            {
                long p = 0, d = 0; for (int i = 0; i < 6; i++) { camera.Render(); yield return null; if (i > 2) { d = Math.Max(d, draws.LastValue); p = Math.Max(p, passes.LastValue); } }
                table.AppendLine($"without_ui draws {d} setpass {p}");
            }
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = true;
            draws.Dispose(); passes.Dispose(); tris.Dispose(); camera.targetTexture = null; rt.Release();
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.isRootCanvas && c.worldCamera == camera) c.renderMode = RenderMode.ScreenSpaceOverlay;
            File.WriteAllText("Logs/p77_stats.txt", $"MAX draws {maxDraws} setpass {maxPasses} tris {maxTris}\n{table}");
            yield return Wait(0.5f);

            Tap(screen.backButton); yield return Until(() => SceneManager.GetActiveScene().name == SceneNames.MainMenu, 120f, "back to the main menu"); Step("BACK -> main menu");

            File.WriteAllText("Logs/p77_walk.txt", string.Join("\n", walk) + "\nerrors: " + _errors.Count + "\n" + string.Join("\n", _errors));
            Assert.Greater(maxDraws, 0, "nothing was measured");
            CollectionAssert.IsEmpty(_errors);
        }
    }
}
