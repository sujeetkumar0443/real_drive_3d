using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class UiKitTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        [TearDown] public void TearDown() { foreach (var g in _made) if (g != null) Object.DestroyImmediate(g); _made.Clear(); SplashFlow.ResetToDefault(); }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        [Test] public void Theme_HasEveryRequiredSpriteAndTheFont()
        {
            var t = Theme(); Assert.IsNotNull(t, "build the kit: Real Drive > UI > Build UI Kit");
            var missing = new List<string>(); Assert.IsTrue(t.Validate(missing), "missing: " + string.Join(", ", missing));
            Assert.IsNotNull(t.font.sourceFontFile, "TMP font asset keeps its source font (OFL Russo One)");
            Assert.AreEqual(System.Enum.GetNames(typeof(UiIcon)).Length - 1, t.icons.Length);
        }

        [Test] public void EveryGeneratedSprite_Exists_WithTheExpectedNineSliceBorders()
        {
            var failures = new List<string>(); int n = 0;
            foreach (var e in UiKitSpec.All())
            {
                n++;
                string path = $"{UiKitSpec.Folder}/{e.name}.png";
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null) { failures.Add(e.name + ": sprite missing"); continue; }
                if ((int)sprite.rect.width != e.w || (int)sprite.rect.height != e.h) failures.Add($"{e.name}: size {sprite.rect.size} expected {e.w}x{e.h}");
                if (sprite.border != e.border) failures.Add($"{e.name}: border {sprite.border} expected {e.border}");
            }
            Assert.Greater(n, 50);
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        [Test] public void Kit_HasAllFiveButtonVariants_WithThreeStates_AndAtlas()
        {
            var t = Theme();
            foreach (ButtonVariant v in System.Enum.GetValues(typeof(ButtonVariant)))
            { var b = t.Button(v); Assert.IsNotNull(b.normal, v + " normal"); Assert.IsNotNull(b.pressed, v + " pressed"); Assert.IsNotNull(b.disabled, v + " disabled"); Assert.AreNotSame(b.normal, b.pressed); }
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<UnityEngine.U2D.SpriteAtlas>("Assets/_Project/Art/UI/UIKit.spriteatlas"));
            foreach (var n in new[] { "UIButton_Green", "TopBar", "TitleBanner", "Panel", "ProgressBar", "PopupDialog" })
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/UI/{n}.prefab"), n + " prefab");
        }

        // ---------------------------------------------------------------- screen stack
        UIScreen MakeScreen(string name) { var g = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup)); _made.Add(g); return g.AddComponent<UIScreen>(); }

        [Test] public void ScreenStack_PushPopReplace_AndBackAtRoot()
        {
            var mgr = new GameObject("Mgr").AddComponent<UIScreenManager>(); _made.Add(mgr.gameObject);
            var a = MakeScreen("A"); var b = MakeScreen("B"); var c = MakeScreen("C");
            mgr.Push(a, true); Assert.AreEqual(1, mgr.Count); Assert.AreSame(a, mgr.Top); Assert.IsTrue(a.gameObject.activeSelf);
            mgr.Push(b, true); Assert.AreEqual(2, mgr.Count); Assert.AreSame(b, mgr.Top); Assert.IsFalse(a.gameObject.activeSelf, "the covered screen is hidden");
            mgr.Replace(c, true); Assert.AreEqual(2, mgr.Count); Assert.AreSame(c, mgr.Top); Assert.IsFalse(b.gameObject.activeSelf);
            Assert.IsTrue(mgr.Pop(true)); Assert.AreEqual(1, mgr.Count); Assert.AreSame(a, mgr.Top); Assert.IsTrue(a.gameObject.activeSelf); Assert.IsFalse(c.gameObject.activeSelf);
            Assert.IsFalse(mgr.Pop(true), "the root cannot be popped"); Assert.AreEqual(1, mgr.Count);
            Assert.IsFalse(mgr.Back(true), "back at the root does nothing"); Assert.AreSame(a, mgr.Top);
            mgr.Push(b, true); Assert.IsTrue(mgr.Back(true)); Assert.AreSame(a, mgr.Top, "back pops");
        }

        sealed class Consuming : UIScreen { public int backs; public override bool OnBack() { backs++; return true; } }

        [Test] public void Back_LetsTheTopScreenConsumeIt()
        {
            var mgr = new GameObject("Mgr").AddComponent<UIScreenManager>(); _made.Add(mgr.gameObject);
            var a = MakeScreen("A"); var g = new GameObject("Dialog", typeof(RectTransform), typeof(CanvasGroup)); _made.Add(g); var d = g.AddComponent<Consuming>();
            mgr.Push(a, true); mgr.Push(d, true);
            Assert.IsTrue(mgr.Back(true)); Assert.AreEqual(1, d.backs); Assert.AreEqual(2, mgr.Count, "the screen handled it, nothing popped");
        }

        [Test] public void Transition_FadesWithoutRemovingTheOldScreenEarly()
        {
            var mgr = new GameObject("Mgr").AddComponent<UIScreenManager>(); _made.Add(mgr.gameObject);
            var a = MakeScreen("A"); var b = MakeScreen("B"); mgr.Push(a, true); mgr.Push(b, false);
            Assert.IsTrue(mgr.Transitioning); Assert.AreEqual(0f, b.GetComponent<CanvasGroup>().alpha, 0.001f);
            Assert.AreEqual(0.2f, mgr.Duration, 0.001f);
        }

        // ---------------------------------------------------------------- splash flow
        [Test] public void SplashFlow_NextTarget_DefaultsToLoading_ThenTheMenu_AndIsConfigurable()
        {
            SplashFlow.ResetToDefault(); LoadingFlow.Target = "";
            Assert.AreEqual(SceneNames.Loading, SplashFlow.Resolve());
            Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target, "splash -> loading -> main menu");
            SplashFlow.NextScene = () => "Other"; Assert.AreEqual("Other", SplashFlow.Resolve());
            SplashFlow.NextScene = () => ""; Assert.AreEqual(SceneNames.Loading, SplashFlow.Resolve(), "an empty target falls back to loading");
            SplashFlow.NextScene = null; Assert.AreEqual(SceneNames.Loading, SplashFlow.Resolve());
            SplashFlow.AfterLoading = "Elsewhere"; SplashFlow.NextScene = () => SceneNames.Loading; SplashFlow.Resolve(); Assert.AreEqual("Elsewhere", LoadingFlow.Target);
        }

        [Test] public void SplashFlow_Timing_FadeInHoldFadeOut_AndSkipAfterOneSecond()
        {
            Assert.AreEqual(0f, SplashFlow.Alpha(0f), 0.001f); Assert.AreEqual(0.5f, SplashFlow.Alpha(0.25f), 0.001f);
            Assert.AreEqual(1f, SplashFlow.Alpha(1.5f), 0.001f); Assert.Less(SplashFlow.Alpha(2.4f), 0.5f);
            Assert.IsFalse(SplashFlow.CanSkip(0.9f)); Assert.IsTrue(SplashFlow.CanSkip(1.0f));
            Assert.IsFalse(SplashFlow.IsDone(2.4f)); Assert.IsTrue(SplashFlow.IsDone(2.5f));
        }

        [Test] public void BootFlow_BootstrapGoesToSplash_AndSplashSceneIsInTheBuild()
        {
            var scenes = EditorBuildSettings.scenes; var names = new List<string>();
            foreach (var s in scenes) if (s.enabled) names.Add(System.IO.Path.GetFileNameWithoutExtension(s.path));
            CollectionAssert.IsSubsetOf(new[] { "Bootstrap", "Splash", "Loading", "MainMenu", SceneNames.GameWorld }, names);
            Assert.IsFalse(names.Contains("UI_KitPreview"), "the kit preview is dev only");
            Assert.IsTrue(System.IO.File.Exists("Assets/_Project/Scenes/UI_KitPreview.unity"));
        }
    }
}
