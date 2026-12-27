using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_65: the ad settings asset, the AdMob App ID in the Android manifest, the Android libraries, and the rebuild of all screens with an ad.
    /// Batch: -executeMethod RealDrive.EditorTools.AdsBuild.BatchResolve (with -buildTarget Android) / AdsBuild.BatchScreens.
    /// </summary>
    public sealed class AdsBuild : IPostGenerateGradleAndroidProject
    {
        public const string ConfigPath = "Assets/_Project/Resources/AdsConfig.asset", AppIdKey = "com.google.android.gms.ads.APPLICATION_ID";
        const string Plugins = "Assets/Plugins/Android";
        static readonly string[] Templates = { "mainTemplate.gradle", "gradleTemplate.properties", "settingsTemplate.gradle" };
        static readonly string[] TemplateFlags = { "useCustomMainGradleTemplate", "useCustomGradlePropertiesTemplate", "useCustomGradleSettingsTemplate" };

        public static AdsConfig EnsureConfig()
        {
            var c = AssetDatabase.LoadAssetAtPath<AdsConfig>(ConfigPath); if (c != null) return c;
            c = ScriptableObject.CreateInstance<AdsConfig>(); AssetDatabase.CreateAsset(c, ConfigPath); AssetDatabase.SaveAssets(); return c;
        }

        // ------------------------------------------------------------------ manifest
        public int callbackOrder => 1000;   // after LevelPlay's own step

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            bool release = ReleaseGuard.IsReleaseDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android));
            string id = AdsConfig.ManifestAppId(EnsureConfig().adMobAppId, release);
            if (id == null) throw new BuildFailedException("[Ads] adMobAppId is empty in " + ConfigPath + ". Without an AdMob App ID the app crashes at the start.");
            string file = Path.Combine(path, "src/main/AndroidManifest.xml"); File.WriteAllText(file, WithAppId(File.ReadAllText(file), id)); Debug.Log("[Ads] manifest: " + AppIdKey + " = " + id);
        }

        /// <summary>Pure (unit tested): the manifest with exactly one App ID entry.</summary>
        public static string WithAppId(string manifest, string id)
        {
            const string ns = "http://schemas.android.com/apk/res/android"; var doc = new XmlDocument { PreserveWhitespace = true }; doc.LoadXml(manifest);
            var app = doc.DocumentElement.SelectSingleNode("application") ?? doc.DocumentElement.AppendChild(doc.CreateElement("application"));
            foreach (var old in app.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "meta-data" && e.GetAttribute("name", ns) == AppIdKey).ToList()) app.RemoveChild(old);
            var meta = doc.CreateElement("meta-data"); meta.SetAttribute("name", ns, AppIdKey); meta.SetAttribute("value", ns, id); app.AppendChild(meta);
            return doc.OuterXml;
        }

        // ------------------------------------------------------------------ Android libraries
        /// <summary>Switches Unity's own Gradle template files on (copies of this Unity version) and lets the External Dependency Manager write the libraries of LevelPlay, AdMob and UMP into them.</summary>
        public static void BatchResolve()
        {
            var log = new StringBuilder(); bool ok = false;
            try
            {
                EnsureConfig(); Directory.CreateDirectory(Plugins);
                string source = Path.Combine(BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None), "Tools/GradleTemplates");
                foreach (var t in Templates) if (!File.Exists(Plugins + "/" + t)) { File.Copy(Path.Combine(source, t), Plugins + "/" + t); log.AppendLine("copied " + t); }
                var so = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
                foreach (var f in TemplateFlags) { var p = so.FindProperty(f); if (p == null) throw new Exception("PlayerSettings has no " + f); p.boolValue = true; }
                so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                var type = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.Where(x => x != null); } }).FirstOrDefault(x => x.Name == "PlayServicesResolver");
                if (type == null) throw new Exception("PlayServicesResolver not found");
                log.AppendLine("resolver: " + type.AssemblyQualifiedName);
                foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public).Where(m => m.Name.Contains("Resolve"))) log.AppendLine("  " + m);
                var sync = type.GetMethods(BindingFlags.Static | BindingFlags.Public).First(m => m.Name == "ResolveSync");
                var args = sync.GetParameters().Select(p => p.ParameterType == typeof(bool) ? (object)true : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
                log.AppendLine("ResolveSync: " + sync.Invoke(null, args)); AssetDatabase.Refresh(); ok = true;
            }
            catch (Exception e) { log.AppendLine("FAILED: " + e); Debug.LogError("[Ads] resolve failed: " + e); }
            foreach (var f in Directory.GetFiles(Plugins)) log.AppendLine(f + "  " + new FileInfo(f).Length);
            File.WriteAllText("Logs/p65_resolve.txt", log.ToString()); EditorApplication.Exit(ok ? 0 : 1);
        }

        // ------------------------------------------------------------------ check without an APK
        /// <summary>Compiles the scripts exactly as for an Android APK (test and RD_RELEASE), without building one, and looks for the drawn test ads in the result. Batch, with -buildTarget Android: AdsBuild.BatchPlayerCode. Report: Logs/p65_player_code.txt</summary>
        public static void BatchPlayerCode()
        {
            var log = new StringBuilder(); bool ok = true;
            try
            {
                foreach (bool release in new[] { false, true })
                {
                    string dir = "Temp/p65_player_" + (release ? "release" : "test"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
                    var result = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(new UnityEditor.Build.Player.ScriptCompilationSettings { group = BuildTargetGroup.Android, target = BuildTarget.Android, extraScriptingDefines = release ? new[] { ReleaseGuard.Define } : new string[0] }, dir);
                    var files = Directory.GetFiles(dir, "RealDrive.*.dll"); bool compiled = result.assemblies != null && result.assemblies.Count > 0 && files.Length > 0; ok &= compiled; log.AppendLine($"{(release ? "RD_RELEASE" : "test APK")}: compiled {compiled}, {files.Length} game assemblies");
                    foreach (var word in new[] { "MockAdProvider", "TestAdArt", "TEST AD", "startAsTestDevice", "RD_ADS", "LevelPlayProvider", "UmpConsent" })
                    {
                        var hits = files.Where(f => { var b = File.ReadAllBytes(f); return Contains(b, Encoding.UTF8.GetBytes(word + "\0")) || Contains(b, Encoding.Unicode.GetBytes(word)); }).Select(Path.GetFileName).ToList();
                        bool wanted = word.StartsWith("Level") || word.StartsWith("Ump") || (word.StartsWith("start") || word.StartsWith("RD_")) && !release, right = wanted == hits.Count > 0; ok &= right;
                        log.AppendLine($"  {(right ? "ok" : "WRONG")}: \"{word}\" {(hits.Count > 0 ? "in " + string.Join(", ", hits) : "not found")}");
                    }
                }
            }
            catch (Exception e) { ok = false; log.AppendLine("FAILED: " + e); }
            log.AppendLine(ok ? "OK" : "FAILED"); File.WriteAllText("Logs/p65_player_code.txt", log.ToString()); EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Contains(byte[] all, byte[] part)
        {
            for (int i = 0; i <= all.Length - part.Length; i++) { int k = 0; while (k < part.Length && all[i + k] == part[k]) k++; if (k == part.Length) return true; }
            return false;
        }

        // ------------------------------------------------------------------ screens
        /// <summary>The prefabs and scenes of every screen that got or lost an ad, in one Unity run. The world scenes are not opened: their Pause overlay is an instance of the prefab.</summary>
        public static void BatchScreens()
        {
            var log = new StringBuilder();
            try
            {
                EnsureConfig(); var theme = UITheme.Load();
                CountryBuilder.BuildCountry(theme, log); UiKitBuilder.BuildGender(theme, log);
                DailyRewardBuilder.BatchBuildPhase24(); ModeSelectionBuilder.BatchBuildPhase25(); LevelSelectionBuilder.BatchBuildPhase26(); LevelCompleteBuilder.BatchBuildPhase27(); LevelFailedBuilder.BatchBuildPhase28(); SettingsBuilder.BatchBuildPhase30();
                var pause = PauseOverlay.Build(theme, null, true); PrefabUtility.SaveAsPrefabAsset(pause.gameObject, "Assets/_Project/Prefabs/UI/PauseOverlay.prefab"); UnityEngine.Object.DestroyImmediate(pause.gameObject);
                GarageBuilder.BuildPrefabAndScene(theme, AssetDatabase.LoadAssetAtPath<CarCatalog>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:CarCatalog").First())), log);
                UiKitBuilder.BuildMainMenu(); AssetDatabase.SaveAssets(); File.WriteAllText("Logs/p65_screens.txt", "OK\n" + log);
            }
            catch (Exception e) { Debug.LogError("[Ads] screens failed: " + e); File.WriteAllText("Logs/p65_screens.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }
    }
}
