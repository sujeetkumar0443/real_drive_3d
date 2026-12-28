using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.Levels;
using RealDrive.Navigation;
using RealDrive.Traffic;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_71: app icon, RATE US, distances in feet and miles, and the plate after the car was moved.</summary>
    public class Prompt71Tests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        [SetUp] public void SetUp() => AppLinks.ResetForTests();
        [TearDown] public void TearDown() { AppLinks.ResetForTests(); foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear(); }

        // ================================================================ icon
        static string Guid(string path) { string g = AssetDatabase.AssetPathToGUID(path); Assert.IsNotEmpty(g, path); return g; }

        [Test] public void Icon_EveryAndroidSizeIsSet_WithTheRightPictures()
        {
            void Check(PlatformIconKind kind, params string[] paths)
            {
                var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind); Assert.Greater(icons.Length, 0, kind.ToString());
                foreach (var i in icons) CollectionAssert.AreEqual(paths, i.GetTextures().Select(AssetDatabase.GetAssetPath), $"{kind} {i.width}");
            }
            Check(AndroidPlatformIconKind.Adaptive, AppIconBuilder.BackgroundPath, AppIconBuilder.ForegroundPath); Assert.AreEqual(1, PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android).Length, "Unity 6000.6 knows only adaptive icons; a new kind must be filled too"); Assert.LessOrEqual(26, (int)PlayerSettings.Android.minSdkVersion, "adaptive icons need Android 8");
            CollectionAssert.AreEqual(new[] { AppIconBuilder.MainPath }, PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any).Select(AssetDatabase.GetAssetPath));
        }

        [Test] public void Icon_IsReallySavedInTheProjectSettingsFile()
        {
            string all = File.ReadAllText("ProjectSettings/ProjectSettings.asset").Replace("\r", ""); int from = all.IndexOf("m_BuildTargetPlatformIcons:", StringComparison.Ordinal); string text = all.Substring(from);
            string main = Guid(AppIconBuilder.MainPath); StringAssert.Contains(main, all.Substring(all.IndexOf("m_BuildTargetIcons:", StringComparison.Ordinal), from - all.IndexOf("m_BuildTargetIcons:", StringComparison.Ordinal)), "default icon");
            string android = Regex.Match(text, @"- m_BuildTarget: Android\n    m_Icons:\n(.*?)(?=\n  - m_BuildTarget:|\n  m_)", RegexOptions.Singleline).Groups[1].Value; var sizes = 0;
            var want = new[] { Guid(AppIconBuilder.BackgroundPath), Guid(AppIconBuilder.ForegroundPath) };
            foreach (var part in Regex.Split(android, @"(?m)^    - m_Textures:").Skip(1))
            {
                int kind = int.Parse(Regex.Match(part, @"m_Kind: (\d)").Groups[1].Value); sizes++; Assert.AreEqual(2, kind, "adaptive");
                CollectionAssert.AreEqual(want, Regex.Matches(part, "guid: ([0-9a-f]{32})").Cast<Match>().Select(m => m.Groups[1].Value), "kind " + kind + ", size " + Regex.Match(part, @"m_Width: (\d+)").Groups[1].Value);
            }
            Assert.AreEqual(6, sizes);
            foreach (var other in new[] { "iPhone", "tvOS" }) StringAssert.DoesNotContain("guid:", Regex.Match(text, @"- m_BuildTarget: " + other + @"\n    m_Icons:\n(.*?)(?=\n  - m_BuildTarget:|\n  m_)", RegexOptions.Singleline).Value, other + " is left as it was");
        }

        [Test] public void Icon_PicturesAreTheOwnersFiles_AndImportedSharp()
        {
            foreach (var p in new[] { AppIconBuilder.MainPath, AppIconBuilder.BackgroundPath, AppIconBuilder.ForegroundPath }) CollectionAssert.AreEqual(File.ReadAllBytes("Documentation/Art71/" + Path.GetFileName(p)), File.ReadAllBytes(p), p);
            foreach (var p in new[] { AppIconBuilder.MainPath, AppIconBuilder.BackgroundPath, AppIconBuilder.ForegroundPath })
            {
                var i = (TextureImporter)AssetImporter.GetAtPath(p); Assert.IsTrue(i.sRGBTexture, p); Assert.IsFalse(i.mipmapEnabled, p); Assert.AreEqual(TextureWrapMode.Clamp, i.wrapMode, p); Assert.AreEqual(TextureImporterCompression.Uncompressed, i.textureCompression, p);
                Assert.AreEqual(1024, i.maxTextureSize, p); Assert.AreEqual(TextureImporterNPOTScale.None, i.npotScale, p); Assert.AreEqual(p == AppIconBuilder.ForegroundPath, i.alphaIsTransparency, p);
            }
        }

        [Test] public void Icon_IsNotLoadedByTheGame()
        {
            var roots = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).Concat(AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/") && p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p))).ToArray(); Assert.Greater(roots.Length, 5);
            CollectionAssert.IsEmpty(AssetDatabase.GetDependencies(roots, true).Where(p => p.StartsWith(AppIconBuilder.Folder)));
        }

        // ================================================================ RATE US
        [Test] public void Rate_StoreAppFirst_ThenTheWebPage_ThenFalse_NeverAnException()
        {
            Assert.AreEqual("com.opencity.taxi.driving.simulator", PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)); string market = AppLinks.RateMarketUrl(Application.identifier), web = AppLinks.RateWebUrl(Application.identifier); var asked = new List<string>();
            AppLinks.BrowserOverride = u => { asked.Add(u); return true; }; Assert.IsTrue(AppLinks.OpenRate()); CollectionAssert.AreEqual(new[] { market }, asked); Assert.AreEqual(market, AppLinks.LastOpened);
            AppLinks.ResetForTests(); asked.Clear(); AppLinks.BrowserOverride = u => { asked.Add(u); if (u.StartsWith("market")) throw new InvalidOperationException("no app"); return true; };
            Assert.IsTrue(AppLinks.OpenRate()); CollectionAssert.AreEqual(new[] { market, web }, asked); Assert.AreEqual(web, AppLinks.LastOpened);
            AppLinks.ResetForTests(); asked.Clear(); AppLinks.BrowserOverride = u => { asked.Add(u); throw new InvalidOperationException("nothing"); };
            Assert.IsFalse(AppLinks.OpenRate()); CollectionAssert.AreEqual(new[] { market, web }, asked); Assert.IsNull(AppLinks.LastOpened);
            AppLinks.ResetForTests(); Assert.IsFalse(AppLinks.OpenRate(), "the Editor opens nothing");
        }

        [Test] public void Rate_ADoubleTapOpensOnce_ALaterTapOpensAgain()
        {
            double now = 100; int opened = 0; AppLinks.ClockOverride = () => now; AppLinks.BrowserOverride = u => { opened++; return true; };
            Assert.IsTrue(AppLinks.OpenRate()); now += 0.2; Assert.IsTrue(AppLinks.OpenRate(), "no toast for the second tap"); Assert.AreEqual(1, opened); now += 2; Assert.IsTrue(AppLinks.OpenRate()); Assert.AreEqual(2, opened);
        }

        [Test] public void Toast_GrowsForALongText_AndGoesBack()
        {
            var root = new GameObject("Root", typeof(RectTransform)); _made.Add(root); var toast = ToastView.Build(UITheme.Load(), root.transform); var rt = (RectTransform)toast.transform;
            foreach (var m in new[] { SettingsFlow.StoreNotOpened, SettingsFlow.PageNotOpened, "OK" }) { toast.Show(m); Assert.GreaterOrEqual(rt.sizeDelta.x, toast.text.GetPreferredValues(m).x + 80f, m); }
            Assert.AreEqual(620f, rt.sizeDelta.x);
        }

        // ================================================================ feet and miles
        [TestCase(0f, "0 FT")] [TestCase(7f, "0 FT")] [TestCase(8f, "50 FT")] [TestCase(100f, "350 FT")] [TestCase(304f, "0.2 MI")] [TestCase(305f, "0.2 MI")] [TestCase(1000f, "0.6 MI")] [TestCase(1609f, "1.0 MI")] [TestCase(16093f, "10 MI")]
        [TestCase(-5f, "0 FT")] [TestCase(290f, "950 FT")] [TestCase(2253f, "1.4 MI")] [TestCase(15900f, "9.9 MI")]
        public void Distance_InFeetAndMiles(float metres, string text) => Assert.AreEqual(text, HudMath.DistanceText(metres));

        [Test] public void Distance_NeverAThousandFeetOrZeroMiles_AndTheKeyChangesWithTheText()
        {
            var culture = System.Threading.Thread.CurrentThread.CurrentCulture; System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            try
            {
                int key = -1; string text = null;
                for (float m = 0f; m < 20000f; m += 0.5f)
                {
                    string t = HudMath.DistanceText(m); int k = HudMath.DistanceKey(m); StringAssert.IsMatch(@"^(\d{1,3} FT|\d\.\d MI|\d\d MI)$", t); Assert.AreNotEqual("0.0 MI", t); Assert.AreNotEqual("0.1 MI", t);
                    if (text != null) Assert.AreEqual(k != key, t != text, $"at {m} m: {text} -> {t}"); key = k; text = t;
                }
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
        }

        [Test] public void Distance_NoMemoryWhileTheShownValueStays()
        {
            var g = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab")); _made.Add(g); var map = g.GetComponentInChildren<HudMinimapView>(true); for (int i = 0; i < 50; i++) map.ShowTurn(MapTurn.Right, 100f);
            long a = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 500; i++) map.ShowTurn(MapTurn.Right, 100f + i % 5); long b = GC.GetAllocatedBytesForCurrentThread(); Assert.AreEqual("350 FT", map.turnText.text); Assert.AreEqual(0, b - a);
        }

        [Test] public void Distance_TextsFitTheirBoxes()
        {
            var g = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab")); _made.Add(g); var hud = g.GetComponentInChildren<GameplayHud>(true); var turn = hud.minimap.turnText;
            foreach (var t in new[] { "0 FT", "350 FT", "950 FT", "1.4 MI", "9.9 MI", "12 MI" })
            {
                Assert.LessOrEqual(hud.distanceText.GetPreferredValues(t).x, 190f, "arrow plate " + t); turn.text = t; turn.ForceMeshUpdate(true, true); Assert.LessOrEqual(turn.textBounds.size.x, turn.rectTransform.rect.width + 0.5f, "map plate " + t); Assert.GreaterOrEqual(turn.fontSize, 20f, "readable: " + t);
            }
        }

        [Test] public void NoVisibleText_InMetresOrKilometres()
        {
            var metric = new Regex(@"\d\s*(M|KM|metres?|meters?|kilomet(re|er)s?)\b", RegexOptions.IgnoreCase); var bad = new List<string>(); int seen = 0;
            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project" }).Select(AssetDatabase.GUIDToAssetPath)) foreach (var t in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<TMP_Text>(true)) { seen++; if (metric.IsMatch(t.text ?? "")) bad.Add(path + ": " + t.text); }
            foreach (var s in EditorBuildSettings.scenes.Where(s => s.enabled)) foreach (var line in File.ReadLines(s.path)) if ((line.Contains(" m_text: ") || line.Contains(" m_Text: ")) && metric.IsMatch(line)) bad.Add(s.path + ": " + line.Trim());
            foreach (var catalog in AssetDatabase.FindAssets("t:LevelCatalog").Select(g => AssetDatabase.LoadAssetAtPath<LevelCatalog>(AssetDatabase.GUIDToAssetPath(g)))) foreach (var level in catalog.levels)
            {
                var it = new SerializedObject(level).GetIterator(); while (it.Next(true)) if (it.propertyType == SerializedPropertyType.String) { seen++; if (metric.IsMatch(it.stringValue)) bad.Add(level.name + ": " + it.stringValue); }
            }
            var unit = new Regex("\"\\s*(M|KM)\"|\\d (M|KM)\\b[^\"]*\"", RegexOptions.IgnoreCase);
            foreach (var file in Directory.GetFiles("Assets/_Project/Scripts/UI", "*.cs", SearchOption.AllDirectories)) foreach (var line in File.ReadLines(file)) if (!line.TrimStart().StartsWith("//") && !line.Contains("[Tooltip") && !line.Contains("Debug.Log") && unit.IsMatch(line)) bad.Add(Path.GetFileName(file) + ": " + line.Trim());
            Assert.Greater(seen, 200); CollectionAssert.IsEmpty(bad);
        }

        static LevelCatalog MegaLevels() => AssetDatabase.LoadAssetAtPath<LevelCatalog>(AssetDatabase.FindAssets("t:LevelCatalog").Select(AssetDatabase.GUIDToAssetPath).First(p => p.Contains("MegaCity")));

        // ================================================================ the plate when the car was moved
        [Test] public void Plate_AfterTheCarWasMovedToTheTarget_DoesNotShowTheOldTurn()
        {
            var nav = new NavigationService(AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath)); var wrong = new List<string>(); int trips = 0; var catalog = MegaLevels();
            foreach (var level in catalog.levels) for (int i = 0; i < level.trips.Length; i++)
            {
                var trip = level.trips[i]; var way = Quaternion.Euler(0f, trip.pickupHeading, 0f) * Vector3.forward; Assert.IsTrue(nav.SetTarget(trip.drop, trip.pickup, way), level.name); float time = 0f; for (int k = 0; k < 5; k++) nav.Update(trip.pickup, way, 0.02f, time += 0.02f);
                var before = MapBoxMath.Guide(nav, out float far); var end = nav.Route; var dir = (end.points[end.points.Count - 1] - end.points[end.points.Count - 2]).normalized; var ahead = new Vector3(dir.x, 0f, dir.y); trips++;
                for (int k = 0; k < 3; k++) nav.Update(trip.drop, ahead, 0.02f, time += 0.02f); var shown = MapBoxMath.Guide(nav, out float metres);
                if (shown != MapTurn.Straight || metres > 12f) wrong.Add($"{level.name} trip {i + 1}: {shown} {HudMath.DistanceText(metres)} (at the pick-up: {before} {HudMath.DistanceText(far)})");
            }
            Assert.GreaterOrEqual(trips, 20); Assert.IsEmpty(wrong, $"{wrong.Count} of {trips}:\n" + string.Join("\n", wrong));
        }

        [Test] public void Plate_AJumpMakesOneNewRoute_FastDrivingMakesNone()
        {
            var trip = MegaLevels().levels[7].trips[0]; var nav = new NavigationService(AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath)); Assert.IsTrue(nav.SetTarget(trip.drop, trip.pickup, Vector3.forward)); int plans = nav.Attempts, hint = 0; float time = 0f;
            for (float d = 0f; d < nav.Route.Length; d += 18f) { nav.Route.Sample(d, ref hint, out var p, out var dir); nav.Update(new Vector3(p.x, nav.Route.HeightAt(d, hint), p.y), new Vector3(dir.x, 0f, dir.y), 0.33f, time += 0.33f); } Assert.AreEqual(plans, nav.Attempts, "54 m/s at 3 pictures per second is still driving");
            for (int i = 0; i < 20; i++) nav.Update(trip.pickup, Vector3.forward, 0.02f, time += 0.02f); Assert.AreEqual(plans + 1, nav.Attempts, "moved back: one new route"); Assert.Greater(nav.DistanceToTarget, 100f);
        }

        [Test] public void Plate_WhenTheCarDrivesToTheTarget_ShowsStraightAtTheEnd()
        {
            var nav = new NavigationService(AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath)); var catalog = MegaLevels(); var wrong = new List<string>();
            foreach (var level in catalog.levels) foreach (var trip in level.trips)
            {
                Assert.IsTrue(nav.SetTarget(trip.drop, trip.pickup, Quaternion.Euler(0f, trip.pickupHeading, 0f) * Vector3.forward)); int plans = nav.Attempts, hint = 0; float time = 0f; Vector2 p = default, dir = default;
                for (float d = 0f; d <= nav.Route.Length + 6f; d += 1.5f)   // 55 m/s, then a car length too far
                {
                    if (d <= nav.Route.Length) nav.Route.Sample(d, ref hint, out p, out dir); else p += dir * 1.5f; nav.Update(new Vector3(p.x, nav.Route.HeightAt(Mathf.Min(d, nav.Route.Length), hint), p.y), new Vector3(dir.x, 0f, dir.y), 0.027f, time += 0.027f);
                }
                var shown = MapBoxMath.Guide(nav, out float metres); if (shown != MapTurn.Straight || metres > 1f || nav.Attempts != plans) wrong.Add($"{level.name} {trip.destinationName}: {shown} {metres:0}, new routes {nav.Attempts - plans}");
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
