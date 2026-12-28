using System;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_70: the OPEN CITY TAXI logo: import settings, UITheme.logo, the Loading prefab, and the stills. Batch, with graphics: -executeMethod RealDrive.EditorTools.BrandBuilder.Batch</summary>
    public static class BrandBuilder
    {
        public const string LogoPath = "Assets/_Project/Art/UI/Brand/logo_open_city_taxi.png";

        internal static Sprite ImportLogo()
        {
            var imp = AssetImporter.GetAtPath(LogoPath) as TextureImporter; if (imp == null) throw new Exception("missing image: " + LogoPath);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.spriteBorder = Vector4.zero;
            imp.sRGBTexture = true; imp.alphaIsTransparency = true; imp.mipmapEnabled = false; imp.isReadable = false; imp.npotScale = TextureImporterNPOTScale.None;
            imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = 2048; imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_4x4, compressionQuality = 100 });
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
        }

        [MenuItem("Real Drive/UI/Build Logo")]
        public static void Build()
        {
            var theme = UITheme.Load(); if (theme == null) throw new Exception("UITheme missing: run Real Drive > UI > Build UI Kit first");
            theme.logo = ImportLogo(); EditorUtility.SetDirty(theme); AssetDatabase.SaveAssets();
            UiKitBuilder.BuildLoadingOnly(); AssetDatabase.SaveAssets();
        }

        public static void Batch()
        {
            int code = 0;
            try
            {
                Build();
                float splash = 0f;
                UiStills.BeforeShot = canvas =>
                {
                    foreach (var f in canvas.GetComponentsInChildren<DesignFit>()) f.Apply();
                    var s = canvas.GetComponentInChildren<SplashView>(); if (s != null) s.Evaluate(splash);
                    var l = canvas.GetComponentInChildren<LoadingScreen>(); if (l != null) l.Preview(0.23f * 0.9f, 1f);
                    Canvas.ForceUpdateCanvases(); foreach (var bg in canvas.GetComponentsInChildren<UIBackground>()) bg.Apply();
                };
                foreach (var (w, h, name) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9"), (1440, 1080, "4x3") })
                {
                    splash = 2.1f; UiStills.Render(1, $"Logs/p70_splash_{name}.png", w, h);   // after the light sweep, before the fade-out
                    UiStills.Render(2, $"Logs/p70_loading_{name}.png", w, h);
                    UiStills.Render(PrivacyBuilder.Still, $"Logs/p70_popup_{name}.png", w, h);
                }
                splash = 1.35f; UiStills.Render(1, "Logs/p70_splash_sweep.png", 1920, 1080);
#if !RD_RELEASE
                AdsStills65.Compare("Documentation/Art70/splash_new_logo.jpg", "Logs/p70_splash_16x9.png", "Logs/p70_compare_a.png");
                AdsStills65.Compare("Documentation/Art70/loading_new_logo.jpg", "Logs/p70_loading_16x9.png", "Logs/p70_compare_b.png");
                Stack("Logs/p70_compare_a.png", "Logs/p70_compare_b.png", "Logs/p70_compare.png");
#endif
                File.WriteAllText("Logs/p70_build.txt", "OK");
            }
            catch (Exception e) { code = 1; Debug.LogException(e); File.WriteAllText("Logs/p70_build.txt", "FAILED: " + e); }
            finally { UiStills.BeforeShot = null; }
            EditorApplication.Exit(code);
        }

        /// <summary>Two pictures of the same width, one above the other; the two parts are removed.</summary>
        static void Stack(string top, string bottom, string output)
        {
            var a = new Texture2D(2, 2); a.LoadImage(File.ReadAllBytes(top)); var b = new Texture2D(2, 2); b.LoadImage(File.ReadAllBytes(bottom));
            var all = new Texture2D(a.width, a.height + b.height + 12, TextureFormat.RGB24, false); all.SetPixels(new Color[all.width * all.height]);
            all.SetPixels(0, b.height + 12, a.width, a.height, a.GetPixels()); all.SetPixels(0, 0, b.width, b.height, b.GetPixels()); all.Apply(); File.WriteAllBytes(output, all.EncodeToPNG());
            foreach (var t in new[] { a, b, all }) UnityEngine.Object.DestroyImmediate(t); File.Delete(top); File.Delete(bottom);
        }
    }
}
