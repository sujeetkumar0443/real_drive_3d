using System;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class LoadingScreenTests
    {
        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [TearDown] public void TearDown() { SplashFlow.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu; }

        [Test] public void Tips_AreEightNonEmptyLines()
        {
            Assert.AreEqual(8, LoadingScreen.Tips.Length);
            foreach (var t in LoadingScreen.Tips) Assert.IsFalse(string.IsNullOrWhiteSpace(t));
            Assert.AreEqual(0, LoadingScreen.TipIndex(0f)); Assert.AreEqual(0, LoadingScreen.TipIndex(2.9f)); Assert.AreEqual(1, LoadingScreen.TipIndex(3.0f));
            Assert.AreEqual(0, LoadingScreen.TipIndex(24f), "wraps after 8 tips");
        }

        [Test] public void Progress_ZeroToPointNine_MapsToZeroToHundredPercent()
        {
            Assert.AreEqual(0, LoadingScreen.Percent(LoadingScreen.MapProgress(0f)));
            Assert.AreEqual(50, LoadingScreen.Percent(LoadingScreen.MapProgress(0.45f)));
            Assert.AreEqual(100, LoadingScreen.Percent(LoadingScreen.MapProgress(0.9f)));
            Assert.AreEqual(100, LoadingScreen.Percent(LoadingScreen.MapProgress(1f)), "clamped");
        }

        [Test] public void MinimumTime_KeepsTheScreenUpForOneAndAHalfSeconds()
        {
            Assert.IsFalse(LoadingScreen.ShouldActivate(0.3f, 0.9f), "loaded instantly but too early");
            Assert.IsFalse(LoadingScreen.ShouldActivate(1.49f, 0.9f));
            Assert.IsTrue(LoadingScreen.ShouldActivate(1.5f, 0.9f));
            Assert.IsFalse(LoadingScreen.ShouldActivate(5f, 0.6f), "slow load: waits for the real progress");
            Assert.AreEqual(0.2f, LoadingScreen.DisplayProgress(0.9f, 0.3f), 0.001f, "the bar does not run ahead of the minimum time");
            Assert.AreEqual(0.5f, LoadingScreen.DisplayProgress(0.45f, 3f), 0.001f, "the bar shows the real progress");
        }

        [Test] public void Prefab_HasTheProgressBar_AndEveryTextAssigned_AndAReplaceableBackground()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/LoadingScreen.prefab");
            Assert.IsNotNull(prefab, "build it: Real Drive > UI > Build Loading Screen");
            var s = prefab.GetComponent<LoadingScreen>(); Assert.IsNotNull(s);
            Assert.IsNotNull(s.progress, "progress bar"); Assert.IsNotNull(s.progress.fill, "bar fill");
            Assert.IsNotNull(s.logo, "logo"); Assert.IsNotNull(s.loadingText); Assert.IsNotNull(s.percentText); Assert.IsNotNull(s.tipText); Assert.IsNotNull(s.versionText);
            StringAssert.Contains("LOADING", s.loadingText.text); StringAssert.StartsWith("V", s.versionText.text);
            var bg = prefab.transform.Find("Background"); Assert.IsNotNull(bg, "Background object");
            var ui = bg.GetComponent<UIBackground>(); Assert.IsNotNull(ui); Assert.IsNotNull(ui.Picture.sprite, "library picture");
            Assert.IsNull(s.backgroundSprite, "no custom background yet: the user assigns this field");
            var rt = (RectTransform)bg; Assert.AreEqual(Vector2.zero, rt.anchorMin); Assert.AreEqual(Vector2.one, rt.anchorMax);
        }

        [Test] public void Assigning_BackgroundSprite_ReplacesTheGradient_WithoutCode()
        {
            var t = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
            var host = new GameObject("H", typeof(RectTransform));
            try
            {
                var s = LoadingScreen.Build(t, host.transform);
                var img = s.transform.Find("Background").GetComponent<UIBackground>().Picture;
                var lib = BackgroundLibrary.Get(BackgroundId.SharedRoad);
                Assert.AreSame(lib, img.sprite);
                s.backgroundSprite = t.glow; s.ApplyBackground(); Assert.AreSame(t.glow, img.sprite);
                s.backgroundSprite = null; s.Background.backgroundSprite = null; s.ApplyBackground(); Assert.AreSame(lib, img.sprite);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test] public void MenuToWorld_GoesThroughTheLoadingScene_AndBackIsIgnoredWhileLoading()
        {
            var loader = new FakeLoader();
            Assert.IsTrue(LoadingFlow.Go(loader, SceneNames.WorldTest));
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.WorldTest, LoadingFlow.Target);
            var host = new GameObject("H", typeof(RectTransform));
            try { var s = LoadingScreen.Build(AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset"), host.transform); Assert.IsFalse(s.OnBack(), "idle screen does not consume back"); }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
    }
}
