using UnityEditor;
using UnityEditor.SceneManagement;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_59: starts the game at Bootstrap in play mode; FlowRig59 (RD_FLOW59=1) plays it and ends the editor. Batch, with graphics and without -quit: -executeMethod RealDrive.EditorTools.FlowCheck59.Run</summary>
    public static class FlowCheck59
    {
        public static void Run()
        {
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Bootstrap.unity"); EditorApplication.isPlaying = true;
        }
    }
}