using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    public class ShimmerTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        [SetUp] public void SetUp() { UIShimmer.ResetForTests(); }
        [TearDown] public void TearDown() { foreach (var g in _made) if (g != null) Object.DestroyImmediate(g); _made.Clear(); UIShimmer.ResetForTests(); }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        UIShimmer MakeShimmer()
        {
            var go = new GameObject("S", typeof(RectTransform)); _made.Add(go); ((RectTransform)go.transform).sizeDelta = new Vector2(300, 100);
            var st = new GameObject("Streak", typeof(RectTransform), typeof(Image)); st.transform.SetParent(go.transform, false);
            var sh = go.AddComponent<UIShimmer>(); sh.streak = st.GetComponent<Image>(); st.SetActive(false);
            sh.SetOffsetForTest(0f);
            return sh;
        }

        [Test] public void Theme_HasTheShimmerSpriteAndSwitch_AndEveryIcon()
        {
            var t = Theme(); var missing = new List<string>();
            Assert.IsTrue(t.Validate(missing), "missing: " + string.Join(", ", missing));
            Assert.IsNotNull(t.shimmerStreak); Assert.IsTrue(t.shimmerEnabled, "default on"); Assert.IsNotNull(t.Icon(UiIcon.Close)); Assert.IsNotNull(t.Icon(UiIcon.Trash));
            Assert.IsTrue(UIShimmer.Enabled);
        }

        [Test] public void Sweep_RunsEvery2Point6Seconds_ThenRests()
        {
            Assert.AreEqual(2.6f, UIShimmer.Cycle);
            Assert.AreEqual(0f, UIShimmer.SweepAt(0f, 0f), 0.001f);
            Assert.AreEqual(0.5f, UIShimmer.SweepAt(UIShimmer.SweepSeconds / 2f, 0f), 0.001f);
            Assert.AreEqual(-1f, UIShimmer.SweepAt(1.5f, 0f), "resting");
            Assert.AreEqual(0.5f, UIShimmer.SweepAt(2.6f + UIShimmer.SweepSeconds / 2f, 0f), 0.001f, "repeats");
            Assert.AreEqual(-1f, UIShimmer.SweepAt(0.1f, 1.0f), "a random offset shifts the phase");
        }

        [Test] public void ButtonPrefabs_HaveShimmerOnlyOnLargeVariants()
        {
            foreach (ButtonVariant v in System.Enum.GetValues(typeof(ButtonVariant)))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/UI/UIButton_{v}.prefab"); Assert.IsNotNull(prefab, v.ToString());
                var sh = prefab.GetComponent<UIShimmer>();
                if (v == ButtonVariant.SquareRed) { Assert.IsNull(sh, "square icon button"); Assert.IsNull(prefab.GetComponent<Mask>()); }
                else { Assert.IsNotNull(sh, v + " is a large button"); Assert.IsNotNull(sh.streak); Assert.IsNotNull(prefab.GetComponent<Mask>(), "clips the streak to the button shape"); Assert.AreSame(sh, prefab.GetComponent<UIButton>().shimmer); }
            }
        }

        [Test] public void SmallButtons_NeverShimmer_AndDisabledButtonsSuppressIt()
        {
            var t = Theme(); var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            var small = KitFactory.Button(t, "Small", host.transform, "OK", ButtonVariant.Green, new Vector2(210, 62));
            Assert.IsNull(small.shimmer); Assert.IsNull(small.GetComponent<UIShimmer>());
            var big = KitFactory.Button(t, "Big", host.transform, "GO", ButtonVariant.Green, new Vector2(300, 100));
            Assert.IsNotNull(big.shimmer); Assert.IsFalse(big.shimmer.Suppressed);
            big.Interactable = false; Assert.IsTrue(big.shimmer.Suppressed, "disabled buttons do not shimmer");
            big.Interactable = true; Assert.IsFalse(big.shimmer.Suppressed);
            var off = KitFactory.Button(t, "NoShimmer", host.transform, "BACK", ButtonVariant.Red, new Vector2(300, 100), UiIcon.None, null, false);
            Assert.IsNull(off.shimmer);
        }

        [Test] public void FifthShimmer_IsRefusedWithAWarning()
        {
            var list = new List<UIShimmer>();
            for (int i = 0; i < 5; i++) list.Add(MakeShimmer());
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("refused"));
            foreach (var s in list) s.Register();
            Assert.AreEqual(4, UIShimmer.ActiveCount);
            for (int i = 0; i < 4; i++) Assert.IsTrue(list[i].IsRegistered);
            Assert.IsTrue(list[4].Refused); Assert.IsFalse(list[4].IsRegistered);
            list[4].Tick(0.1f); Assert.IsFalse(list[4].StreakVisible, "a refused button never shows the streak");
            list[0].Unregister(); Assert.AreEqual(3, UIShimmer.ActiveCount);
            list[4].Register(); Assert.IsTrue(list[4].IsRegistered, "a slot is free again"); Assert.AreEqual(4, UIShimmer.ActiveCount);
        }

        [Test] public void Streak_ShowsDuringTheSweep_MovesAcrossTheButton_AndStopsWhenDisabledOrOff()
        {
            var s = MakeShimmer(); s.Register();
            s.Tick(0.01f); Assert.IsTrue(s.StreakVisible);
            float x1 = s.streak.rectTransform.anchoredPosition.x; s.Tick(0.5f); float x2 = s.streak.rectTransform.anchoredPosition.x;
            Assert.Greater(x2, x1, "left to right");
            s.Tick(0.69f); Assert.Greater(s.streak.rectTransform.anchoredPosition.x, 300f - 1f, "ends past the right edge");
            s.Tick(1.5f); Assert.IsFalse(s.StreakVisible, "resting");

            s.Tick(0.3f); Assert.IsTrue(s.StreakVisible);
            UIShimmer.Enabled = false; s.Tick(0.3f); Assert.IsFalse(s.StreakVisible, "global switch off"); UIShimmer.Enabled = true;
            s.Tick(0.3f); Assert.IsTrue(s.StreakVisible);
            s.Suppressed = true; Assert.IsFalse(s.StreakVisible); s.Tick(0.3f); Assert.IsFalse(s.StreakVisible); s.Suppressed = false;
            s.Tick(0.3f); Assert.IsTrue(s.StreakVisible);
            s.Unregister(); Assert.IsFalse(s.StreakVisible, "inactive / disabled: hidden"); Assert.AreEqual(0, UIShimmer.ActiveCount);
            s.Tick(0.3f); Assert.IsFalse(s.StreakVisible, "and no longer updated");
        }

        [Test] public void InvisibleScreen_StopsTheShimmer()
        {
            var parent = new GameObject("Screen", typeof(RectTransform), typeof(CanvasGroup)); _made.Add(parent);
            var s = MakeShimmer(); s.transform.SetParent(parent.transform, false); s.Register();
            s.Tick(0.2f); Assert.IsTrue(s.StreakVisible);
            parent.GetComponent<CanvasGroup>().alpha = 0f; s.Tick(0.2f); Assert.IsFalse(s.StreakVisible);
        }

        [Test] public void ThemeSwitch_RemovesShimmerFromNewButtons()
        {
            var t = Object.Instantiate(Theme()); _made.Add(new GameObject("tmp")); t.shimmerEnabled = false;
            var host = new GameObject("H", typeof(RectTransform)); _made.Add(host);
            Assert.IsNull(KitFactory.Button(t, "B", host.transform, "GO", ButtonVariant.Green, new Vector2(300, 100)).shimmer);
            Object.DestroyImmediate(t);
        }
    }
}
