using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Country Screen. (1) Sets the import settings of the 50 flag PNGs (Sprite, no mipmaps, max 256, ASTC on Android, no alpha), (2) paints the country art with <see cref="UiKitPaint"/>,
    /// (3) fills Resources/FlagLibrary.asset and Resources/CountryArt.asset, (4) saves the CountryScreen prefab and the Country scene and puts it in the build settings between Loading and Profile.
    /// Flag: Logs/rd_country.flag (the open editor picks it up). Batch: -executeMethod RealDrive.EditorTools.CountryBuilder.BatchBuildPhase23 (also rebuilds the Gender screen, which got ad slots).
    /// </summary>
    [InitializeOnLoad]
    public static class CountryBuilder
    {
        public const string FlagDir = "Assets/_Project/Art/Flags", ArtDir = "Assets/_Project/Art/UI/Country", ResourcesDir = "Assets/_Project/Resources";
        const string PrefabDir = "Assets/_Project/Prefabs/UI", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset";
        static double _next;

        static CountryBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_country.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { BuildPhase23(); } catch (Exception e) { Debug.LogError("[RealDrive] Country build failed: " + e); File.WriteAllText("Logs/ui_country_build.txt", "FAILED: " + e); }
        }

        [MenuItem("Real Drive/UI/Build Country Screen")]
        static void Menu() => BuildPhase23();

        public static void BatchBuildPhase23()
        {
            try { BuildPhase23(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Country build failed: " + e); File.WriteAllText("Logs/ui_country_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        static void BuildPhase23()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            ImportFlags(log);
            var art = BuildArt(log);
            BuildFlagLibrary(log);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();

            BuildCountry(theme, log);
            UiKitBuilder.BuildGender(theme, log);   // the Gender screen got its ad slot (section 7)
            UiKitBuilder.SetBuildScenes();
            File.WriteAllText("Logs/ui_country_build.txt", log.ToString());
            Debug.Log("[RealDrive] Country screen built.\n" + log);
        }

        // ------------------------------------------------------------------ flags
        static void ImportFlags(System.Text.StringBuilder log)
        {
            int changed = 0;
            foreach (var c in CountryData.All)
            {
                string path = $"{FlagDir}/flag_{c.code}.png";
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) throw new Exception("flag missing: " + path);
                var android = imp.GetPlatformTextureSettings("Android");
                bool ok = imp.textureType == TextureImporterType.Sprite && imp.spriteImportMode == SpriteImportMode.Single && !imp.mipmapEnabled && imp.maxTextureSize == 256
                    && imp.alphaSource == TextureImporterAlphaSource.None && !imp.alphaIsTransparency && android.overridden && android.format == TextureImporterFormat.ASTC_6x6 && android.maxTextureSize == 256;
                if (ok) continue;
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f;
                imp.mipmapEnabled = false; imp.maxTextureSize = 256; imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp;
                imp.alphaSource = TextureImporterAlphaSource.None; imp.alphaIsTransparency = false;   // the flags are opaque: no alpha channel stored
                imp.textureCompression = TextureImporterCompression.Compressed;
                var def = imp.GetDefaultPlatformTextureSettings(); def.maxTextureSize = 256; imp.SetPlatformTextureSettings(def);
                imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 256, format = TextureImporterFormat.ASTC_6x6, textureCompression = TextureImporterCompression.Compressed, compressionQuality = 50 });
                imp.SaveAndReimport(); changed++;
            }
            log.AppendLine($"flags: {CountryData.Count} checked, {changed} import settings changed (Sprite, no mipmaps, max 256, Android ASTC 6x6, no alpha)");
        }

        // ------------------------------------------------------------------ art
        static Sprite SaveSprite(string name, Texture2D tex, Vector4 border)
        {
            string path = $"{ArtDir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false; imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true;
            imp.spriteBorder = border; imp.maxTextureSize = 512;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static CountryArt BuildArt(System.Text.StringBuilder log)
        {
            const int Tile = 300;   // 2x of the 150 px tile
            const float Radius = 36f;
            var panelStyle = new UiKitPaint.Style
            {
                outline = 4, rim = 7, inner = 3,
                rimA = UiKitPaint.Hex("#D6FBFF"), rimB = UiKitPaint.Hex("#27C3F5"), rimC = UiKitPaint.Hex("#0B6FB8"), rimMid = 0.35f,
                innerA = UiKitPaint.Black, innerB = UiKitPaint.Black,
                faceA = UiKitPaint.Hex("#1B4E92"), faceB = UiKitPaint.Hex("#12356E"), faceC = UiKitPaint.Hex("#0A2150"), faceMid = 0.5f,
                stripeAlpha = 0.05f, stripeOn = 16, stripeOff = 16, stripeDeg = 135,
            };
            var trackStyle = new UiKitPaint.Style
            {
                outline = 2, rim = 2, inner = 0, rimA = UiKitPaint.Hex("#9ADCFF"), rimB = UiKitPaint.Hex("#3C8ED0"), rimC = UiKitPaint.Hex("#1A5A9A"), rimMid = 0.4f,
                faceA = UiKitPaint.Hex("#02050C"), faceB = UiKitPaint.Hex("#061326"), faceC = UiKitPaint.Hex("#0A1A33"), faceMid = 0.5f,
            };
            var handleStyle = new UiKitPaint.Style
            {
                outline = 2, rim = 2, inner = 0, rimA = Color.white, rimB = UiKitPaint.Hex("#9CF6FF"), rimC = UiKitPaint.Hex("#3CC8EE"), rimMid = 0.4f,
                faceA = UiKitPaint.Hex("#8DF2FF"), faceB = UiKitPaint.Hex("#27C3F5"), faceC = UiKitPaint.Hex("#0B86C8"), faceMid = 0.5f,
            };
            var art = AssetDatabase.LoadAssetAtPath<CountryArt>($"{ResourcesDir}/CountryArt.asset");
            if (art == null) { art = ScriptableObject.CreateInstance<CountryArt>(); AssetDatabase.CreateAsset(art, $"{ResourcesDir}/CountryArt.asset"); }
            art.panel = SaveSprite("country_panel", UiKitPaint.CutFrame(256, 256, 22f, panelStyle), new Vector4(64, 64, 64, 64));
            art.flagFrame = SaveSprite("flag_frame", UiKitPaint.FlagRing(Tile, Radius, false), Vector4.zero);
            art.flagFrameSelected = SaveSprite("flag_frame_selected", UiKitPaint.FlagRing(Tile, Radius, true), Vector4.zero);
            art.flagGloss = SaveSprite("flag_gloss", UiKitPaint.FlagGloss(Tile, Radius, 14f), Vector4.zero);
            art.scrollTrack = SaveSprite("scroll_track", UiKitPaint.RoundFrame(28, 64, 14f, trackStyle), new Vector4(13, 13, 13, 13));
            art.scrollHandle = SaveSprite("scroll_handle", UiKitPaint.RoundFrame(28, 64, 14f, handleStyle), new Vector4(13, 13, 13, 13));
            EditorUtility.SetDirty(art);
            log.AppendLine("country art: panel, flag frame (normal / selected), gloss, scrollbar track + handle (UiKitPaint, no outside images)");
            return art;
        }

        static void BuildFlagLibrary(System.Text.StringBuilder log)
        {
            string path = $"{ResourcesDir}/FlagLibrary.asset";
            var lib = AssetDatabase.LoadAssetAtPath<FlagLibrary>(path);
            if (lib == null) { lib = ScriptableObject.CreateInstance<FlagLibrary>(); AssetDatabase.CreateAsset(lib, path); }
            lib.flags.Clear();
            foreach (var c in CountryData.All) lib.Set(c.code, AssetDatabase.LoadAssetAtPath<Sprite>($"{FlagDir}/flag_{c.code}.png"));
            EditorUtility.SetDirty(lib);
            log.AppendLine($"flag library: {lib.flags.Count} sprites");
        }

        // ------------------------------------------------------------------ prefab + scene
        internal static void BuildCountry(UITheme theme, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = CountryScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/CountryScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("CountryCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Country}.unity");
            log.AppendLine("country screen: prefab " + prefabPath + " and scene Country (build settings: Loading, Country, Profile)");
        }
    }
}
