using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealDrive.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_65: the owner wants AdMob only. LevelPlay 9.7.1 installs the Unity Ads adapter by itself each time its package is added or updated, and the package has no setting to switch that off.
    /// So this class removes that one generated file when it appears, and refuses every build while an adapter other than AdMob is in the project.
    /// </summary>
    public sealed class AdNetworkGuard : AssetPostprocessor, IPreprocessBuildWithReport
    {
        public const string AdapterFolder = "Assets/LevelPlay/Editor";
        public const string UnityAdsFile = "ISUnityAdsAdapterDependencies.xml";
        public const string AdMobFile = "ISAdMobAdapterDependencies.xml";

        public int callbackOrder => -100;

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var p in imported)
                if (p == AdapterFolder + "/" + UnityAdsFile && AssetDatabase.DeleteAsset(p))
                    Debug.LogWarning("[Ads] LevelPlay installed the Unity Ads adapter by itself. It was removed again: this game uses AdMob only.");
        }

        /// <summary>Pure list logic (unit tested): the adapter files that are not AdMob.</summary>
        public static List<string> Forbidden(IEnumerable<string> fileNames) => fileNames.Select(Path.GetFileName)
            .Where(n => n.EndsWith("AdapterDependencies.xml", StringComparison.OrdinalIgnoreCase) && !string.Equals(n, AdMobFile, StringComparison.OrdinalIgnoreCase)).ToList();

        public static List<string> ForbiddenInProject() => Forbidden(Directory.GetFiles("Assets", "*AdapterDependencies.xml", SearchOption.AllDirectories));

        public void OnPreprocessBuild(BuildReport report)
        {
            var bad = ForbiddenInProject();
            if (bad.Count > 0) throw new BuildFailedException("[Ads] Only the AdMob adapter is allowed. Delete: " + string.Join(", ", bad));
            if (report.summary.platform != BuildTarget.Android) return;
            var config = AdsBuild.EnsureConfig(); var wrong = config.WrongIds(); var missing = config.MissingIds();
            if (wrong.Count > 0) throw new BuildFailedException("[Ads] Wrong ID in " + AdsBuild.ConfigPath + ": " + string.Join("; ", wrong));
            if (missing.Count > 0) Debug.LogWarning("[Ads] This APK shows NO ads. Empty in " + AdsBuild.ConfigPath + ": " + string.Join(", ", missing));
        }
    }
}
