using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Press Play in any scene and the game still starts from the first screen: sets EditorSceneManager.playModeStartScene to Bootstrap.unity (Bootstrap -> Splash -> Loading -> first screen).
    /// Menu: Real Drive > Play From Bootstrap (checked = on, default ON, remembered in EditorPrefs). When off, Play starts the open scene as normal.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromBootstrap
    {
        const string MenuPath = "Real Drive/Play From Bootstrap", PrefKey = "RealDrive.PlayFromBootstrap", BootstrapPath = "Assets/_Project/Scenes/Bootstrap.unity";

        public static bool Enabled { get => EditorPrefs.GetBool(PrefKey, true); set { EditorPrefs.SetBool(PrefKey, value); Apply(); } }

        static PlayFromBootstrap() { EditorApplication.delayCall += Apply; }

        /// <summary>Sets or clears the play mode start scene from the current preference.</summary>
        public static void Apply()
        {
            if (Enabled)
            {
                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootstrapPath);
                if (scene == null) { Debug.LogWarning("[RealDrive] Play From Bootstrap: " + BootstrapPath + " not found; Play starts the open scene."); EditorSceneManager.playModeStartScene = null; return; }
                if (EditorSceneManager.playModeStartScene != scene) EditorSceneManager.playModeStartScene = scene;
            }
            else if (EditorSceneManager.playModeStartScene != null && AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == BootstrapPath)
                EditorSceneManager.playModeStartScene = null;   // only undo our own setting
        }

        [MenuItem(MenuPath)] static void Toggle() => Enabled = !Enabled;
        [MenuItem(MenuPath, true)] static bool ToggleValidate() { Menu.SetChecked(MenuPath, Enabled); return true; }
    }
}
