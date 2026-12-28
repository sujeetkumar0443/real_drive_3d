using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_70: the game is called Open City Taxi, and no player sees the old name.</summary>
    public class Prompt70Tests
    {
        static readonly Regex Old = new Regex(@"real\s*drive\s*3d|REAL\s+DRIVE|RealDrive3D", RegexOptions.None);
        static readonly Regex OldAnyCase = new Regex(@"real\s*drive\s*3d", RegexOptions.IgnoreCase);
        static bool HasOld(string s) { s = Regex.Replace(s ?? "", "<[^>]*>", ""); return Old.IsMatch(s) || OldAnyCase.IsMatch(s); }

        readonly List<Object> _made = new List<Object>();
        [TearDown] public void TearDown() { foreach (var o in _made) if (o != null) Object.DestroyImmediate(o); _made.Clear(); }

        /// <summary>A canvas of the given size in canvas units.</summary>
        RectTransform Host(float w, float h) { var go = new GameObject("H", typeof(RectTransform)); _made.Add(go); var r = (RectTransform)go.transform; r.sizeDelta = new Vector2(w, h); return r; }
        static Rect World(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        static void Inside(Rect inner, Rect outer, string what) => Assert.IsTrue(inner.xMin >= outer.xMin && inner.xMax <= outer.xMax && inner.yMin >= outer.yMin && inner.yMax <= outer.yMax, $"{what}: {inner} not inside {outer}");
        static IEnumerable<string> Texts(GameObject go) => go.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text).Concat(go.GetComponentsInChildren<Text>(true).Select(t => t.text));

        // ================================================================== names
        [Test] public void ProductName_PackageName_ApkName()
        {
            Assert.AreEqual("Open City Taxi", PlayerSettings.productName);
            Assert.AreEqual("com.opencity.taxi.driving.simulator", PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android));
            Assert.AreEqual("OpenCityTaxi_test.apk", Path.GetFileName(AndroidBuild.OutputPath));
        }

        [Test] public void Popup_AndCredits_ShowTheNewName_PolicyVersionUnchanged()
        {
            Assert.AreEqual("WELCOME TO OPEN CITY TAXI!", PrivacyScreen.Welcome); Assert.AreEqual(1, PrivacyGate.PolicyVersion);
            var popup = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/PrivacyScreen.prefab").GetComponent<PrivacyScreen>(); Assert.AreEqual(PrivacyScreen.Welcome, popup.welcomeText.text);
            StringAssert.Contains("Open City Taxi  -  version 9.8.7", CreditsPanel.Compose("9.8.7"));
            var settings = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Resources/SettingsPanel.prefab"); Assert.IsTrue(Texts(settings).Any(t => t.Contains("Open City Taxi  -  version ")));
        }

        [Test] public void NoOldName_InAnyPrefabSceneOrAsset()
        {
            var files = new[] { "Prefabs", "Resources", "Scenes", "Data" }.Select(d => "Assets/_Project/" + d).Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                .Where(f => f.EndsWith(".prefab") || f.EndsWith(".unity") || f.EndsWith(".asset")).ToArray();
            Assert.Greater(files.Length, 20);
            var bad = new List<string>(); foreach (var f in files) foreach (var line in File.ReadLines(f)) if (line.Length < 4000 && HasOld(line)) bad.Add(f + ": " + line.Trim());
            CollectionAssert.IsEmpty(bad);
        }

        /// <summary>Screens that build their texts in code: no text in quotes of a script that goes into the game has the old name.</summary>
        [Test] public void NoOldName_InAnyTextOfTheGameScripts()
        {
            var bad = new List<string>();
            foreach (var f in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Editor")))
                foreach (var line in File.ReadLines(f).Where(l => !l.TrimStart().StartsWith("//")))
                    foreach (Match m in Regex.Matches(line, "\"(?:[^\"\\\\]|\\\\.)*\"")) if (HasOld(m.Value)) bad.Add(f + ": " + m.Value);
            CollectionAssert.IsEmpty(bad);
        }

        [Test] public void NoOldName_InTheAndroidFiles()
        {
            var files = new[] { "Assets/Plugins/Android", "Assets/_Project/Plugins/Android" }.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)).Where(f => f.EndsWith(".xml") || f.EndsWith(".gradle") || f.EndsWith(".java") || f.EndsWith(".properties"));
            CollectionAssert.IsEmpty(files.Where(f => HasOld(File.ReadAllText(f))));
        }

        // ================================================================== logo
        [Test] public void Logo_ImportSettings()
        {
            var i = (TextureImporter)AssetImporter.GetAtPath(BrandBuilder.LogoPath); Assert.AreEqual(TextureImporterType.Sprite, i.textureType); Assert.IsTrue(i.sRGBTexture); Assert.IsTrue(i.alphaIsTransparency); Assert.IsFalse(i.mipmapEnabled);
            Assert.AreEqual(TextureWrapMode.Clamp, i.wrapMode); Assert.AreEqual(2048, i.maxTextureSize); var a = i.GetPlatformTextureSettings("Android"); Assert.IsTrue(a.overridden); Assert.AreEqual(2048, a.maxTextureSize); Assert.AreEqual(TextureImporterFormat.ASTC_4x4, a.format);
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Sprite>(BrandBuilder.LogoPath), UITheme.Load().logo);
        }

        /// <summary>PROMPT_76: the logo is drawn from type (OPEN CITY over the gold TAXI plate), as in layout_10.</summary>
        static void IsTheLogo(RectTransform logo)
        {
            Assert.AreEqual("OPEN CITY", logo.Find("Name").GetComponent<TMP_Text>().text); Assert.AreEqual("TAXI", logo.Find("Plate/Taxi").GetComponent<TMP_Text>().text);
            Assert.AreEqual(2, logo.Cast<Transform>().Count(c => c.name == "Checker"));
        }

        /// <summary>Canvas units of the screens at 16:9, 20:9 and 4:3 (scaler 1920x1080, match 0.5), whole and with a notch of 100 units on both sides and 40 below.</summary>
        [TestCase(1920f, 1080f)] [TestCase(2147f, 966f)] [TestCase(1663f, 1247f)] [TestCase(1947f, 926f)] [TestCase(1463f, 1207f)]
        public void Splash_LogoInsideTheScreen_AboveTheBar(float w, float h)
        {
            var host = Host(w, h); var v = SplashView.Build(UITheme.Load(), host); v.Evaluate(1.5f); Canvas.ForceUpdateCanvases();
            var logo = (RectTransform)v.transform.Find("Logo"); IsTheLogo(logo);
            foreach (var part in new[] { "Name", "Plate", "Checker" }) Inside(World((RectTransform)logo.Find(part)), World(host), part);
            Assert.Greater(World((RectTransform)logo.Find("Plate")).yMin, World((RectTransform)v.transform.Find("Bottom/Hint")).yMax);
            Assert.IsFalse(Texts(v.gameObject).Any(HasOld));
        }

        [Test] public void Splash_IsAFunctionOfTimeOnly()
        {
            var v = SplashView.Build(UITheme.Load(), Host(1920f, 1080f)); var logo = (RectTransform)v.transform.Find("Logo"); var zoom = v.GetComponentInChildren<UIBackground>().PictureRect;
            v.Evaluate(0f); var start = logo.anchoredPosition; v.Evaluate(1.35f); var mid = logo.anchoredPosition; float scale = zoom.localScale.x; Assert.Greater(start.y, mid.y, "the logo comes from above");
            v.Evaluate(2.1f); v.Evaluate(1.35f); Assert.AreEqual(mid, logo.anchoredPosition); Assert.AreEqual(scale, zoom.localScale.x);
        }

        [TestCase(1920f, 1080f)] [TestCase(2147f, 966f)] [TestCase(1663f, 1247f)] [TestCase(1947f, 926f)] [TestCase(1463f, 1207f)]
        public void Loading_LogoInsideTheSafeArea_AwayFromTheEdgeAndTheBar(float w, float h)
        {
            var s = LoadingScreen.Build(UITheme.Load(), Host(w, h)); var safe = (RectTransform)s.logo.parent; safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.offsetMin = safe.offsetMax = Vector2.zero; Canvas.ForceUpdateCanvases();
            IsTheLogo(s.logo); Rect area = World(safe), top = World((RectTransform)s.logo.Find("Name")), plate = World((RectTransform)s.logo.Find("Plate")); Inside(top, area, "name"); Inside(plate, area, "plate");
            Assert.GreaterOrEqual(area.yMax - World(s.logo).yMax, 20f);
            Assert.Greater(plate.yMin, World(s.loadingText.rectTransform).yMax + 100f); Assert.Greater(plate.yMin, World((RectTransform)s.progress.transform).yMax + 100f); Assert.IsFalse(Texts(s.gameObject).Any(HasOld));
        }

        [Test] public void LoadingPrefab_HasTheLogo_NotTheOldTitle()
        {
            var s = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/LoadingScreen.prefab").GetComponent<LoadingScreen>(); IsTheLogo(s.logo); Assert.AreEqual(LoadingScreen.LogoScale, s.logo.localScale.y); Assert.IsFalse(Texts(s.gameObject).Any(HasOld));
        }
    }
}
