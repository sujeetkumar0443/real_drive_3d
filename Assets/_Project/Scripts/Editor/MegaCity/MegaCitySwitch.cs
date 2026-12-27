using RealDrive.Core;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_55: writes the build list for the world chosen by SceneNames.UseMegaCity. Only the game world is built; the other world stays in the project.</summary>
    public static class MegaCitySwitch
    {
        [MenuItem("Real Drive/Mega City/Apply world switch to build list")]
        public static void Apply() { UiKitBuilder.SetBuildScenes(); AssetDatabase.SaveAssets(); Debug.Log($"[MegaCity] Build list written, game world: {SceneNames.GameWorld}"); }
        public static void ApplyBatch() { Apply(); MegaCityStills.RenderBatch(); }
    }
}
