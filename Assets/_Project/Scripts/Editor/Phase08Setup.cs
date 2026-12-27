using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Android project settings for Phase 08 (no build): ASTC, managed stripping Medium, engine stripping, ARM64 + IL2CPP, Vulkan then GLES3, linear colour.
    /// Menu: Real Drive > Setup Phase 08 (Android settings). Also runs when Logs/rd_phase08.flag exists (polled).</summary>
    [InitializeOnLoad]
    public static class Phase08Setup
    {
        static double _next;
        static Phase08Setup() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            if (!File.Exists("Logs/rd_phase08.flag")) return;
            File.Delete("Logs/rd_phase08.flag");
            Run();
        }

        [MenuItem("Real Drive/Setup Phase 08 (Android settings)")]
        public static void Run()
        {
            var t = NamedBuildTarget.Android;
            PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.Medium);
            PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan, UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            AssetDatabase.SaveAssets();
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            string report = $"strip {PlayerSettings.GetManagedStrippingLevel(t)}, backend {PlayerSettings.GetScriptingBackend(t)}, arch {PlayerSettings.Android.targetArchitectures}, " +
                            $"engineStrip {PlayerSettings.stripEngineCode}, colour {PlayerSettings.colorSpace}, apis {string.Join(">", apis)}, textures {EditorUserBuildSettings.androidBuildSubtarget}, " +
                            $"minSdk {PlayerSettings.Android.minSdkVersion}, package {PlayerSettings.GetApplicationIdentifier(t)}";
            File.WriteAllText("Logs/phase08_settings.txt", report);
            Debug.Log("[RealDrive] Phase 08 Android settings: " + report);
        }
    }
}
