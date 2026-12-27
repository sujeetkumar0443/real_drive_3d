using System;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_69: prefab and scene of the privacy popup, and its stills. Batch, with graphics: -executeMethod RealDrive.EditorTools.PrivacyBuilder.Batch</summary>
    public static class PrivacyBuilder
    {
        const string Prefab = "Assets/_Project/Prefabs/UI/PrivacyScreen.prefab", SceneDir = "Assets/_Project/Scenes";
        /// <summary>Mode of <see cref="UiStills"/>: the popup; one more = with the toast of a page that did not open.</summary>
        public const int Still = 6900;

        /// <summary>The kit font with a dark edge and a short dark shadow. A TextMesh Pro preset of the same font atlas: no new picture.</summary>
        internal static Material Edge(UITheme theme)
        {
            const string path = "Assets/_Project/Materials/UI/RussoOne_Edge.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m == null) { Directory.CreateDirectory(Path.GetDirectoryName(path)); m = new Material(theme.font.material) { name = "RussoOne_Edge" }; AssetDatabase.CreateAsset(m, path); }
            m.EnableKeyword("OUTLINE_ON"); m.EnableKeyword("UNDERLAY_ON"); m.SetColor("_OutlineColor", theme.textOutline); m.SetFloat("_OutlineWidth", 0.2f); m.SetFloat("_FaceDilate", 0.2f);
            m.SetColor("_UnderlayColor", theme.textOutline); m.SetFloat("_UnderlayOffsetX", 0.1f); m.SetFloat("_UnderlayOffsetY", -0.6f); m.SetFloat("_UnderlayDilate", 0.3f); m.SetFloat("_UnderlaySoftness", 0f);
            EditorUtility.SetDirty(m); AssetDatabase.SaveAssets(); return m;
        }

        [MenuItem("Real Drive/UI/Build Privacy Popup")]
        public static void Build()
        {
            var theme = UITheme.Load(); if (theme == null) throw new Exception("UITheme missing: run Real Drive > UI > Build UI Kit first");
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(PrivacyScreen.Build(theme, host.transform, Edge(theme)).gameObject, Prefab); UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PrefabUtility.InstantiatePrefab(prefab, UiFactory.CreateCanvas("PrivacyCanvas", 0).transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Privacy}.unity");
            UiKitBuilder.SetBuildScenes(); AssetDatabase.SaveAssets();
        }

        public static void Batch()
        {
            try
            {
                Build();
                UiStills.BeforeShot = canvas => { foreach (var f in canvas.GetComponentsInChildren<DesignFit>()) f.Apply(); Canvas.ForceUpdateCanvases(); foreach (var bg in canvas.GetComponentsInChildren<UIBackground>()) bg.Apply(); };
                foreach (var (w, h, name) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9"), (1440, 1080, "4x3") }) UiStills.Render(Still, $"Logs/p69_{name}.png", w, h);
                UiStills.Render(Still + 1, "Logs/p69_no_page.png", 1920, 1080);
#if !RD_RELEASE
                AdsStills65.Compare("Documentation/Art69/privacy_popup.jpg", "Logs/p69_16x9.png", "Logs/p69_compare.png");
#endif
                File.WriteAllText("Logs/p69_build.txt", "OK"); EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/p69_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
            finally { UiStills.BeforeShot = null; }
        }
    }
}