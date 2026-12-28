using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_73: the slanted style kit and its first three screens.</summary>
    public class Prompt73Tests
    {
        sealed class FakeLoader : ISceneLoader { public bool IsLoading => false; public string CurrentSceneName => ""; public event Action<string> SceneLoaded { add { } remove { } } public bool Load(string sceneName) => true; }

        static readonly string[] Names = { "MainMenuScreen", "ModeSelectionScreen", "LevelSelectionScreen" };
        readonly List<GameObject> _made = new List<GameObject>(); string _dir; SaveService _save; ProfileService _profiles;

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_73_" + Guid.NewGuid().ToString("N")); _save = new SaveService(_dir); _profiles = new ProfileService(_save); var e = _profiles.Create("MAXIMILIANO THE THIRD", 2, out _); if (e == null) e = _profiles.Create("MAYA", 2, out _); _profiles.Select(e.id); UIShimmer.ResetForTests(); MainMenuFlow.ResetToDefault(); }
        [TearDown] public void TearDown() { foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear(); UIShimmer.ResetForTests(); MainMenuFlow.ResetToDefault(); try { Directory.Delete(_dir, true); } catch { } }

        static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/" + name + ".prefab");

        /// <summary>The saved prefab on a canvas of this shape, with real profile data.</summary>
        GameObject Open(string name, float aspect)
        {
            float scale = Mathf.Sqrt(1080f * aspect / 1920f); var host = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(host); host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; ((RectTransform)host.transform).sizeDelta = new Vector2(1080f * aspect / scale, 1080f / scale);
            var go = UnityEngine.Object.Instantiate(Prefab(name), host.transform, false); var l = new FakeLoader();
            go.GetComponent<MainMenuScreen>()?.Bind(_profiles, _save, l); go.GetComponent<ModeSelectionScreen>()?.Bind(_profiles, _save, l); go.GetComponent<LevelSelectionScreen>()?.Bind(_profiles, _save, l);
            foreach (var f in go.GetComponentsInChildren<DesignFit>(true)) f.Apply(); return go;
        }

        static Rect World(RectTransform t) { var c = new Vector3[4]; t.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        [Test] public void Buttons_AreOnTheScreen_InsideTheSafeArea_AndDoNotCoverEachOther([Values("MainMenuScreen", "ModeSelectionScreen", "LevelSelectionScreen")] string name, [Values(16f / 9f, 20f / 9f, 4f / 3f)] float aspect)
        {
            var go = Open(name, aspect); var screen = World((RectTransform)go.transform); var all = go.GetComponentsInChildren<UIButton>(); Assert.Greater(all.Length, 3);
            foreach (var b in all)
            {
                var r = World((RectTransform)b.transform); Assert.IsTrue(r.xMin >= screen.xMin - 0.1f && r.xMax <= screen.xMax + 0.1f && r.yMin >= screen.yMin - 0.1f && r.yMax <= screen.yMax + 0.1f, b.name + " is cut off");
                Assert.IsNotNull(b.GetComponentInParent<SafeAreaFitter>(), b.name + " follows the safe area");
            }
            for (int i = 0; i < all.Length; i++) for (int j = i + 1; j < all.Length; j++)
            {
                Rect a = World((RectTransform)all[i].transform), b = World((RectTransform)all[j].transform); if (!a.Overlaps(b)) continue;
                var ha = all[i].GetComponent<SlantHit>(); var hb = all[j].GetComponent<SlantHit>(); Assert.IsTrue(ha != null && hb != null, all[i].name + " / " + all[j].name + " overlap");
                for (int k = 0; k <= 20; k++) for (int m = 0; m <= 200; m++) { var p = new Vector2(Mathf.Lerp(a.xMin, a.xMax, m / 200f), Mathf.Lerp(a.yMin, a.yMax, k / 20f)); float s = all[i].transform.lossyScale.x; Assert.IsFalse(SlantHit.Inside(p, a, ha.slant * s) && SlantHit.Inside(p, b, hb.slant * s), "one tap, one card"); }
            }
        }

        [Test] public void Texts_StayInTheirBoxes_UseTheNewFont_AndNobodyDrawsTheBannerWords([ValueSource(nameof(Names))] string name)
        {
            var go = Open(name, 16f / 9f); var art = SlantArt.Load(); var fonts = new[] { art.semiBold, art.bold, art.black };
            foreach (var t in go.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                StringAssert.DoesNotContain("BANNER", t.text.ToUpperInvariant()); if (t.GetComponentInParent<ToastView>(true) != null || t.GetComponentInParent<PopupDialog>(true) != null || t.GetComponentInParent<AdSlot>(true) != null) continue;
                CollectionAssert.Contains(fonts, t.font, t.name); if (!t.gameObject.activeInHierarchy) continue; t.ForceMeshUpdate(); Assert.LessOrEqual(t.textBounds.size.x, t.rectTransform.rect.width + 1f, name + ": " + t.name + " \"" + t.text + "\"");
            }
        }

        [Test] public void Intro_EndsExactlyAtTheRestingLayout([ValueSource(nameof(Names))] string name)
        {
            var go = Open(name, 20f / 9f); var fx = go.GetComponent<SlantFx>(); Assert.Greater(fx.items.Count, 5); var rest = fx.items.Select(i => i.rect.anchoredPosition).ToArray();
            fx.Show(0f); Assert.IsTrue(fx.fade.enabled); Assert.AreEqual(1f, fx.fade.color.a, 0.001f); Assert.IsTrue(fx.items.Where(i => !i.pop).All(i => i.group.alpha == 0f)); Assert.IsTrue(fx.items.Where(i => i.pop).All(i => i.rect.localScale.x == 0f));
            for (float t = 0f; t < 3f; t += 0.05f) fx.Show(t);
            Assert.IsTrue(fx.IntroDone); Assert.IsFalse(fx.fade.enabled, "nothing black is drawn afterwards");
            for (int i = 0; i < rest.Length; i++) { var it = fx.items[i]; Assert.AreEqual(rest[i], it.rect.anchoredPosition, it.rect.name); if (it.pop) Assert.AreEqual(1f, it.rect.localScale.x, 1e-4f); else Assert.AreEqual(1f, it.group.alpha); }
            Assert.AreEqual(1, go.GetComponentsInChildren<SlantParticles>().Length); Assert.AreEqual(0, go.GetComponentsInChildren<ParticleSystem>(true).Length); Assert.AreEqual(0, go.GetComponentsInChildren<Canvas>(true).Length); Assert.AreEqual(0, go.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true).Length);
        }

        [Test] public void Gear_DoesTheSameAsSettings()
        {
            var m = Open("MainMenuScreen", 16f / 9f).GetComponent<MainMenuScreen>(); LoadingFlow.Target = ""; m.gearButton.Click(); Assert.AreEqual(SceneNames.Settings, LoadingFlow.Target);
        }

        [Test] public void Sweeps_StopWithTheShimmerSwitch_AndTheTitleBandRunsAcross()
        {
            var go = Open("ModeSelectionScreen", 16f / 9f); var sweeps = go.GetComponentsInChildren<SlantSweep>(); Assert.Greater(sweeps.Length, 2);
            foreach (var s in sweeps) { s.Step(s.start - 0.1f); Assert.Less(s.Progress, 0f); s.Step(s.start + 0.5f * s.duration); Assert.AreEqual(0.5f, s.Progress, 0.01f); s.Step(s.start + s.duration + 0.1f); Assert.Less(s.Progress, 0f); }
            var title = go.GetComponentInChildren<SlantMetalTitle>(); float at = title.OffsetAt(title.start), half = title.OffsetAt(title.start + 0.5f * title.duration); Assert.Greater(at, half, "left to right"); Assert.AreEqual(SlantMetalTitle.Rest, title.OffsetAt(title.start + 2f));
            UIShimmer.Enabled = false; sweeps[0].Step(sweeps[0].start + 0.5f * sweeps[0].duration); Assert.Less(sweeps[0].Progress, 0f); Assert.AreEqual(SlantMetalTitle.Rest, title.OffsetAt(title.start + 0.5f * title.duration)); UIShimmer.Enabled = true;
        }

        [Test] public void BackgroundZoom_IsSlow_AndNeverShowsAnEdge()
        {
            foreach (var name in new[] { "MainMenuScreen", "LevelSelectionScreen" }) foreach (float aspect in new[] { 16f / 9f, 20f / 9f, 4f / 3f })
            {
                var go = Open(name, aspect); var bg = go.GetComponentInChildren<UIBackground>(); bg.Apply(); var z = go.GetComponentInChildren<SlantZoom>(); var screen = World((RectTransform)go.transform);
                for (float t = 0f; t < 12f; t += 0.25f) { z.Step(t); var r = World(bg.PictureRect); Assert.IsTrue(r.xMin <= screen.xMin + 0.1f && r.xMax >= screen.xMax - 0.1f && r.yMin <= screen.yMin + 0.1f && r.yMax >= screen.yMax - 0.1f, $"{name} {aspect} at {t}"); if (t > 2f) Assert.Less(Mathf.Abs(z.ScaleAt(t + 0.1f) - z.ScaleAt(t)), 0.0015f); }
            }
        }

        [Test] public void Prefabs_DoNotUseTheReferencePictures([ValueSource(nameof(Names))] string name)
        {
            var used = AssetDatabase.GetDependencies("Assets/_Project/Prefabs/UI/" + name + ".prefab", true); Assert.IsFalse(used.Any(p => p.Contains("ref_0"))); Assert.IsTrue(used.Any(p => p.EndsWith("BarlowCondensed-Italic900 SDF.asset")));
            Assert.IsTrue(File.Exists("Assets/_Project/Art/UI/Fonts/BarlowCondensed-OFL.txt"), "the licence travels with the font");
        }
    }
}
