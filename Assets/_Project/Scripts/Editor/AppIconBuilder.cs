using System;
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_71: the app icon. Puts the owner's pictures (Documentation/Art71, copied to Assets/_Project/Art/AppIcon) into every Android icon size of the Player Settings and into the default icon. The iPhone icons are not touched.
    /// Nothing in a scene or in Resources may refer to these pictures: they are only for the build. Batch, with graphics: -executeMethod RealDrive.EditorTools.AppIconBuilder.Batch
    /// </summary>
    public static class AppIconBuilder
    {
        public const string Folder = "Assets/_Project/Art/AppIcon/";
        public const string MainPath = Folder + "icon_main_1024.png", BackgroundPath = Folder + "icon_adaptive_background.png", ForegroundPath = Folder + "icon_adaptive_foreground_empty.png";
        /// <summary>Of the 108 units of an adaptive icon the phone shows the middle 72.</summary>
        public const float Visible = 72f / 108f;

        [MenuItem("Real Drive/Build/Set App Icon")]
        public static void Build()
        {
            Texture2D main = Import(MainPath, false), background = Import(BackgroundPath, false), foreground = Import(ForegroundPath, true);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { main }, IconKind.Any);
            Fill(AndroidPlatformIconKind.Adaptive, background, foreground);   // Unity 6000.6 has no Round and Legacy icons any more (compile error); the game needs Android 8, where every icon is adaptive
            AssetDatabase.SaveAssets();
        }

        static void Fill(PlatformIconKind kind, params Texture2D[] layers)
        {
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind); if (icons.Length == 0) throw new Exception("no Android icon sizes for " + kind);
            foreach (var icon in icons) icon.SetTextures(layers);
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
        }

        static Texture2D Read(string path) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (!t.LoadImage(File.ReadAllBytes(path))) throw new Exception("not a picture: " + path); return t; }

        static Texture2D Import(string path, bool transparent)
        {
            AssetDatabase.ImportAsset(path); var imp = AssetImporter.GetAtPath(path) as TextureImporter; if (imp == null) throw new Exception("missing image: " + path);
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.isReadable = false; imp.wrapMode = TextureWrapMode.Clamp; imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = 1024; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.alphaIsTransparency = transparent; imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Logs/p71_icon.png, made from the pictures the Player Settings really hold: the adaptive icon under a round and a rounded square mask, and the default icon.</summary>
        static void Preview()
        {
            const int S = 512, Gap = 48; var sheet = new Texture2D(3 * S + 4 * Gap, S + 2 * Gap, TextureFormat.RGB24, false); var px = new Color[sheet.width * sheet.height]; for (int i = 0; i < px.Length; i++) px[i] = new Color(0.86f, 0.89f, 0.93f);
            Texture2D Held(PlatformIconKind kind, int layer) => Read(AssetDatabase.GetAssetPath(PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind)[0].GetTexture(layer)));
            Texture2D bg = Held(AndroidPlatformIconKind.Adaptive, 0), fg = Held(AndroidPlatformIconKind.Adaptive, 1), main = Read(AssetDatabase.GetAssetPath(PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any)[0]));
            void Draw(int slot, Func<float, float, Color> colour, float corner)
            {
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    float h = S / 2f, r = corner * S, dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - h) - (h - r)), dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - h) - (h - r)), a = r <= 0f ? 1f : Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    int at = (y + Gap) * sheet.width + Gap + slot * (S + Gap) + x; px[at] = Color.Lerp(px[at], colour((x + 0.5f) / S, (y + 0.5f) / S), a);
                }
            }
            Color Adaptive(float u, float v) { u = 0.5f + (u - 0.5f) * Visible; v = 0.5f + (v - 0.5f) * Visible; Color b = bg.GetPixelBilinear(u, v), f = fg.GetPixelBilinear(u, v); return Color.Lerp(b, f, f.a); }
            Draw(0, Adaptive, 0.5f); Draw(1, Adaptive, 0.22f); Draw(2, (u, v) => main.GetPixelBilinear(u, v), 0f);
            sheet.SetPixels(px); sheet.Apply(); File.WriteAllBytes("Logs/p71_icon.png", sheet.EncodeToPNG());
        }

        public static void Batch()
        {
            int code = 0;
            try
            {
                Build(); Preview();
                foreach (var (w, h, name) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9"), (1440, 1080, "4x3") })
                {
                    UiStills.Render(7, $"Logs/p71_menu_{name}.png", w, h);
                    UiStills.BeforeShot = canvas => { var menu = canvas.GetComponentInChildren<RealDrive.UI.MainMenuScreen>(); if (menu != null) menu.toast.Show(RealDrive.UI.SettingsFlow.StoreNotOpened); Canvas.ForceUpdateCanvases(); };
                    try { UiStills.Render(7, $"Logs/p71_menu_toast_{name}.png", w, h); } finally { UiStills.BeforeShot = null; }
                }
                File.WriteAllText("Logs/p71_build.txt", "OK");
            }
            catch (Exception e) { Debug.LogError("[RealDrive] " + e); File.WriteAllText("Logs/p71_build.txt", "FAILED " + e); code = 1; }
            EditorApplication.Exit(code);
        }
    }
}
