using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_44: builds the test APK for the owner's phone (development build off, IL2CPP, ARM64, ASTC). See Documentation/BuildGuide.md.
    /// Batch: -buildTarget Android -executeMethod RealDrive.EditorTools.AndroidBuild.BuildTestApk</summary>
    public static class AndroidBuild
    {
        public const string OutputPath = @"C:\Users\jeelj\Desktop\Unity Games\_apk\OpenCityTaxi_test.apk";

        [MenuItem("Real Drive/Build Android APK (test)")]
        public static void BuildTestApk()
        {
            bool ok = false;
            try { ok = Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Android build failed: " + e); }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Build()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android)) { Debug.LogError("[RealDrive] Android Build Support is not installed for this Unity version."); return false; }
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.development = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = OutputPath, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"[RealDrive] Android build {s.result}: {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime}, {OutputPath}");
            return s.result == BuildResult.Succeeded;
        }
    }
}
