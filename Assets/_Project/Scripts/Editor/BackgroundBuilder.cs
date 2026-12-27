using System;
using System.IO;
using RealDrive.Core;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Backgrounds (flag Logs/rd_backgrounds.flag): sets the import settings of the six background images (Sprite, sRGB, no mipmaps, not readable, max 2048, Android ASTC 6x6, bilinear, clamp),
    /// draws the soft vignette texture and fills Resources/BackgroundLibrary.asset. Report: Logs/ui_backgrounds.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class BackgroundBuilder
    {
        public const string Dir = "Assets/_Project/Art/Backgrounds";
        public const string VignettePath = Dir + "/vignette.png";
        public const string LibraryPath = "Assets/_Project/Resources/BackgroundLibrary.asset";
        static double _next;

        public static string FilePath(BackgroundId id)
        {
            switch (id)
            {
                case BackgroundId.SharedRoad: return Dir + "/bg_shared_road.png";
                case BackgroundId.MenuHero: return Dir + "/bg_menu_hero.png";
                case BackgroundId.LevelSelect: return Dir + "/bg_level_select.png";
                case BackgroundId.Garage: return Dir + "/bg_garage.png";
                case BackgroundId.LevelComplete: return Dir + "/bg_level_complete.png";
                default: return Dir + "/bg_level_failed.png";
            }
        }

        static BackgroundBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_backgrounds.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Build(); } catch (Exception e) { Debug.LogError("[RealDrive] Background build failed: " + e); File.WriteAllText("Logs/ui_backgrounds.txt", "FAILED: " + e); }
        }

        [MenuItem("Real Drive/UI/Build Backgrounds")]
        public static void Build()
        {
            var log = new System.Text.StringBuilder();
            foreach (BackgroundId id in Enum.GetValues(typeof(BackgroundId))) { ConfigureSprite(FilePath(id), false); log.AppendLine("import settings: " + FilePath(id)); }
            if (!File.Exists(VignettePath)) { File.WriteAllBytes(VignettePath, DrawVignette()); AssetDatabase.ImportAsset(VignettePath); }
            ConfigureSprite(VignettePath, true);

            Directory.CreateDirectory("Assets/_Project/Resources");
            var lib = AssetDatabase.LoadAssetAtPath<BackgroundLibrary>(LibraryPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<BackgroundLibrary>(); AssetDatabase.CreateAsset(lib, LibraryPath); }
            lib.sharedRoad = Load(BackgroundId.SharedRoad); lib.menuHero = Load(BackgroundId.MenuHero); lib.levelSelect = Load(BackgroundId.LevelSelect);
            lib.garage = Load(BackgroundId.Garage); lib.levelComplete = Load(BackgroundId.LevelComplete); lib.levelFailed = Load(BackgroundId.LevelFailed);
            lib.vignette = AssetDatabase.LoadAssetAtPath<Sprite>(VignettePath);
            EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
            foreach (BackgroundId id in Enum.GetValues(typeof(BackgroundId))) log.AppendLine($"{id}: {(lib.Sprite(id) != null ? lib.Sprite(id).name : "MISSING")}");
            log.AppendLine("vignette: " + (lib.vignette != null));
            File.WriteAllText("Logs/ui_backgrounds.txt", log.ToString());
            Debug.Log("[RealDrive] Backgrounds built.\n" + log);
        }

        static Sprite Load(BackgroundId id) => AssetDatabase.LoadAssetAtPath<Sprite>(FilePath(id));

        static void ConfigureSprite(string path, bool vignette)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) throw new Exception("missing image: " + path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.isReadable = false;
            imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = 2048;
            imp.alphaIsTransparency = vignette; imp.spritePixelsToUnits = 100; imp.spriteBorder = Vector4.zero;
            var def = imp.GetDefaultPlatformTextureSettings(); def.maxTextureSize = 2048; imp.SetPlatformTextureSettings(def);
            imp.textureCompression = vignette ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            if (!vignette) imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
            imp.SaveAndReimport();
        }

        /// <summary>256x144 black texture whose alpha grows towards the edges (clear in the middle, about 0.65 at the corners).</summary>
        static byte[] DrawVignette()
        {
            const int W = 256, H = 144;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x + 0.5f) / W * 2f - 1f, dy = (y + 0.5f) / H * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;   // 0 centre .. 1 corner
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, r)) * 0.65f;
                    px[y * W + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
                }
            tex.SetPixels32(px); tex.Apply();
            var png = tex.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(tex); return png;
        }
    }
}
