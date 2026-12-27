using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    /// <summary>Fixes from the "first screen / white daily cards / shimmer NRE / two loading screens" pass.</summary>
    public class StartupAndSerializationTests
    {
        const string ThemePath = "Assets/_Project/Resources/UITheme.asset";
        readonly List<GameObject> _made = new List<GameObject>();

        sealed class CountingLoader : ISceneLoader
        {
            public readonly List<string> Loads = new List<string>();
            public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loads.Add(sceneName); return true; }
        }

        [SetUp] public void SetUp() { UIShimmer.ResetForTests(); SplashFlow.ResetToDefault(); }
        [TearDown] public void TearDown() { foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear(); UIShimmer.ResetForTests(); SplashFlow.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu; }

        // ---------------------------------------------------------------- C: shimmer
        [Test] public void Shimmer_StreakAssignedAfterTheComponentWasAdded_TicksWithoutException()
        {
            var go = new GameObject("Btn", typeof(RectTransform)); _made.Add(go); ((RectTransform)go.transform).sizeDelta = new Vector2(300, 100);
            var sh = go.AddComponent<UIShimmer>();                 // like DailyCardView.AddShimmer: component first ...
            sh.Register();                                          // (OnEnable would do this in play mode, before the streak exists)
            var st = new GameObject("Streak", typeof(RectTransform), typeof(Image)); st.transform.SetParent(go.transform, false);
            sh.streak = st.GetComponent<Image>();                   // ... streak assigned afterwards
            sh.SetOffsetForTest(0f);
            Assert.DoesNotThrow(() => sh.Tick(0.01f));
            Assert.IsTrue(sh.StreakVisible, "the sweep runs even though the streak came late");
            Assert.DoesNotThrow(() => sh.Tick(1.5f));
        }

        [Test] public void Shimmer_WithoutAStreak_TickDoesNothing()
        {
            var go = new GameObject("Btn", typeof(RectTransform)); _made.Add(go);
            var sh = go.AddComponent<UIShimmer>(); sh.Register();
            Assert.DoesNotThrow(() => sh.Tick(0.1f));
        }

        // ---------------------------------------------------------------- B: serialized art
        static bool HasRef(UnityEngine.Object o, string field) => new SerializedObject(o).FindProperty(field).objectReferenceValue != null;

        [Test] public void DailyCardView_KeepsItsArt_InASerializedField_AndAfterAPrefabRoundTrip()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var art = AssetDatabase.LoadAssetAtPath<RewardArt>("Assets/_Project/Resources/RewardArt.asset");
            Assert.IsNotNull(art, "build the daily reward screen first"); Assert.IsNotNull(art.dayBlue); Assert.IsNotNull(art.dayGold);
            var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            var v = DailyCardView.Build(theme, art, host.transform, 2);
            Assert.IsTrue(HasRef(v, "_base"), "_base must be serialized"); Assert.IsTrue(HasRef(v, "_gold"), "_gold must be serialized");

            string path = "Assets/_Project/Tests/_tmp_daily_card.prefab";
            try
            {
                var saved = PrefabUtility.SaveAsPrefabAsset(v.gameObject, path);
                var loaded = saved.GetComponent<DailyCardView>();
                loaded.SetState(DayState.Today);
                Assert.AreSame(art.dayGold, loaded.frame.sprite, "today card shows the gold frame after the prefab round trip");
                loaded.SetState(DayState.Upcoming);
                Assert.AreSame(art.dayBlue, loaded.frame.sprite, "upcoming card shows the blue frame");
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test] public void SavedDailyRewardPrefab_EveryCardHasItsFrameSprites()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/DailyRewardScreen.prefab");
            Assert.IsNotNull(prefab);
            var cards = prefab.GetComponentsInChildren<DailyCardView>(true);
            Assert.AreEqual(7, cards.Length);
            foreach (var c in cards) { Assert.IsTrue(HasRef(c, "_base"), c.name + " _base"); Assert.IsTrue(HasRef(c, "_gold"), c.name + " _gold"); Assert.IsNotNull(c.frame.sprite, c.name + " frame sprite"); }
        }

        [Test] public void CountryTile_And_ModeCard_And_LevelFailed_KeepTheirBuildTimeFields()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            var cArt = AssetDatabase.LoadAssetAtPath<CountryArt>("Assets/_Project/Resources/CountryArt.asset");
            Assert.IsNotNull(cArt);
            var tile = CountryTileView.Build(theme, cArt, host.transform, CountryData.All[0]);
            Assert.IsTrue(HasRef(tile, "_frameNormal")); Assert.IsTrue(HasRef(tile, "_frameSelected"));

            var modeArt = AssetDatabase.LoadAssetAtPath<ModeArt>("Assets/_Project/Resources/ModeArt.asset");
            if (modeArt != null)
            {
                var go = new GameObject("Mode", typeof(RectTransform), typeof(Image)); go.transform.SetParent(host.transform, false);
                var mv = go.AddComponent<ModeCardView>(); mv.SetSprites(modeArt, theme);
                Assert.IsTrue(HasRef(mv, "_card")); Assert.IsTrue(HasRef(mv, "_pillOn"));
            }

            var lf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/LevelFailedScreen.prefab");
            if (lf != null)
            {
                var so = new SerializedObject(lf.GetComponent<LevelFailedScreen>()).FindProperty("_starHome");
                Assert.IsNotNull(so); Assert.AreEqual(3, so.arraySize);
            }
        }

        // ---------------------------------------------------------------- D: one loading screen
        [Test] public void NoCodeBuiltLoadingOverlay_RemainsInTheCodeBase()
        {
            // the old LoadingScreenView (an ILoadingScreen) drew a second loading screen on every scene change
            var impls = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.StartsWith("RealDrive"))
                .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
                .Where(t => typeof(ILoadingScreen).IsAssignableFrom(t) && !t.IsInterface).ToList();
            Assert.IsEmpty(impls, "ILoadingScreen implementations: " + string.Join(", ", impls.Select(t => t.Name)));
        }

        [Test] public void StartupChain_BootstrapToFirstScreen_LoadsTheLoadingSceneExactlyOnce()
        {
            string boot = File.ReadAllText("Assets/_Project/Scenes/Bootstrap.unity");
            StringAssert.Contains("firstScene: Splash", boot, "Bootstrap starts the Splash");
            var loader = new CountingLoader();
            loader.Load(SceneNames.Splash);                         // GameBootstrap.Start
            loader.Load(SplashFlow.Resolve());                      // SplashScreen.Leave
            Assert.AreEqual(new[] { SceneNames.Splash, SceneNames.Loading }, loader.Loads.ToArray());
            Assert.AreEqual(1, loader.Loads.Count(s => s == SceneNames.Loading), "the Loading scene is loaded once");
            Assert.IsNotNull(LoadingFlow.Target); Assert.AreNotEqual(SceneNames.Loading, LoadingFlow.Target, "Loading never loads itself");
        }

        [Test] public void LoadingFlowGo_StillLoadsTheLoadingSceneOnce_WithTheTarget()
        {
            var loader = new CountingLoader();
            Assert.IsTrue(LoadingFlow.Go(loader, SceneNames.WorldTest));
            Assert.AreEqual(1, loader.Loads.Count); Assert.AreEqual(SceneNames.Loading, loader.Loads[0]); Assert.AreEqual(SceneNames.WorldTest, LoadingFlow.Target);
        }
    }
}
