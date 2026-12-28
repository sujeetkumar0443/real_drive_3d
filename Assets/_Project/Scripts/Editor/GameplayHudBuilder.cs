using System;
using System.IO;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Gameplay HUD: imports the gameplay icons (Sprite, no mipmaps, ASTC 6x6 on Android, max 512) and registers them in IconLibrary, picks up icon_horn.png when it exists, makes the parts of the map box and the digital speedometer from Documentation/Art64/kit,
    /// paints the HUD art (glass pads, shadow, rings, bars, world-marker ring and beam, placeholder horn) into Resources/GameplayHudArt.asset, adds the three minimap layers, saves the GameplayHud prefab and puts
    /// ONE instance (plus the driver and the live minimap) into World_Test, replacing older ones. Run it again after icon_horn.png is added. Batch: -executeMethod RealDrive.EditorTools.GameplayHudBuilder.BatchBuildPhase32.
    /// </summary>
    public static class GameplayHudBuilder
    {
        const string IconDir = "Assets/_Project/Art/Icons/Gameplay", ArtDir = "Assets/_Project/Art/UI/Hud", PrefabDir = "Assets/_Project/Prefabs/UI", Prefab = PrefabDir + "/GameplayHud.prefab";
        const string ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/GameplayHudArt.asset", LibPath = "Assets/_Project/Resources/IconLibrary.asset";
        const string WorldScene = "Assets/_Project/Scenes/World_Test.unity";

        [MenuItem("Real Drive/UI/Build Gameplay HUD")]
        static void Menu() => Build();

        public static void BatchBuildPhase32()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Gameplay HUD build failed: " + e); File.WriteAllText("Logs/ui_hud_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        // ================================================================ build
        static void Build()
        {
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory("Assets/_Project/Resources");
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new System.Collections.Generic.List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            var lib = AssetDatabase.LoadAssetAtPath<IconLibrary>(LibPath);
            if (lib == null) throw new Exception("Run Real Drive > UI > Build Menu Art first (IconLibrary).");

            ImportIcons(lib, log);
            var art = BuildArt(theme, lib, log);
            AddLayers(log);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();

            var hud = GameplayHudFactory.Build(theme, null, true);
            var prefab = PrefabUtility.SaveAsPrefabAsset(hud.gameObject, Prefab);
            UnityEngine.Object.DestroyImmediate(hud.gameObject);
            log.AppendLine("prefab: " + Prefab);

            var scene = EditorSceneManager.OpenScene(WorldScene, OpenSceneMode.Single);
            foreach (var old in UnityEngine.Object.FindObjectsByType<GameplayHud>(FindObjectsInactive.Include, FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            foreach (var old in UnityEngine.Object.FindObjectsByType<GameplayHudDriver>(FindObjectsInactive.Include, FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            foreach (var old in UnityEngine.Object.FindObjectsByType<HudMinimap>(FindObjectsInactive.Include, FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene); inst.name = "GameplayHud";
            var h = inst.GetComponent<GameplayHud>();
            var rig = new GameObject("GameplayHudDriver");
            var mapGo = new GameObject("HudMinimap"); mapGo.transform.SetParent(rig.transform, false);
            var map = mapGo.AddComponent<HudMinimap>(); map.Configure(h.minimap);
            var drv = rig.AddComponent<GameplayHudDriver>(); drv.Configure(h, inst.GetComponent<HudControls>(), map, UnityEngine.Object.FindAnyObjectByType<PlayerCarSpawner>());
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            log.AppendLine("World_Test: GameplayHud instance + GameplayHudDriver + HudMinimap (canvas sorting order " + GameplayHud.SortingOrder + ", below Pause 60 / Settings 70)");
            log.AppendLine("horn: " + (art.HasRealHorn ? "icon_horn.png" : "PLACEHOLDER megaphone until icon_horn.png"));
            File.WriteAllText("Logs/ui_hud_build.txt", log.ToString());
            Debug.Log("[RealDrive] Gameplay HUD built.\n" + log);
        }

        // ================================================================ icons
        static void ImportIcons(IconLibrary lib, System.Text.StringBuilder log)
        {
            int ok = 0, total = 0;
            foreach (IconId id in Enum.GetValues(typeof(IconId)))
            {
                if (!IconIds.IsGameplay(id)) continue;
                string path = $"{IconDir}/{IconIds.GameplayFile(id)}.png";
                if (!File.Exists(path)) { lib.Set(id, null); log.AppendLine((id == IconId.Horn ? "optional icon not there yet: " : "MISSING icon file ") + path); continue; }
                total++;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f;
                imp.alphaIsTransparency = true; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.isReadable = false;
                imp.maxTextureSize = 512; imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.npotScale = TextureImporterNPOTScale.None;
                imp.textureCompression = TextureImporterCompression.Compressed;
                imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
                imp.SaveAndReimport();
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                lib.Set(id, sp); if (sp != null) ok++;
            }
            EditorUtility.SetDirty(lib);
            log.AppendLine($"gameplay icons: {ok} of {total} files imported and registered in IconLibrary");
        }

        /// <summary>Re-imports the art and rewrites the GameplayHud prefab only; the World_Test instance follows the prefab (the scene is not touched). Batch: ...GameplayHudBuilder.BatchUpdatePrefab.</summary>
        public static void BatchUpdatePrefab()
        {
            var log = new System.Text.StringBuilder();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath); var lib = AssetDatabase.LoadAssetAtPath<IconLibrary>(LibPath);
            ImportIcons(lib, log); BuildArt(theme, lib, log); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            var hud = GameplayHudFactory.Build(theme, null, true);
            PrefabUtility.SaveAsPrefabAsset(hud.gameObject, Prefab);
            UnityEngine.Object.DestroyImmediate(hud.gameObject);
            Directory.CreateDirectory("Logs"); File.WriteAllText("Logs/ui_hud_build.txt", log + "prefab: " + Prefab + "\n");
        }

        /// <summary>PROMPT_53 in one Unity run: interface sounds into the library, HUD art and prefab, Settings prefab and scene, stills.</summary>
        public static void BatchBuildPhase53()
        {
            try { SfxSetup.Run(); BatchUpdatePrefab(); SettingsBuilder.BatchBuildPhase30(); UiStills.RenderPhase53(); File.WriteAllText("Logs/p53_build.txt", "OK"); }
            catch (Exception e) { Debug.LogError("[RealDrive] PROMPT_53 build failed: " + e); File.WriteAllText("Logs/p53_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        // ================================================================ painted art
        static Sprite Save(string name, Texture2D tex, int maxSize, Vector4 border)
        {
            string path = $"{ArtDir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true; imp.spriteBorder = border; imp.maxTextureSize = maxSize; imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        public const string WheelPath = ArtDir + "/steering_wheel.png", WheelSource = "Documentation/Art53/steering_wheel.png";

        /// <summary>PROMPT_53: the steering wheel picture as a UI sprite: no mipmaps, ASTC 6x6 on Android, max 768.</summary>
        static Sprite ImportWheel()
        {
            if (!File.Exists(WheelPath)) File.Copy(WheelSource, WheelPath);
            AssetDatabase.ImportAsset(WheelPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(WheelPath);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f;
            imp.alphaIsTransparency = true; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.isReadable = false;
            imp.maxTextureSize = 768; imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.npotScale = TextureImporterNPOTScale.None;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 768, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(WheelPath);
        }

        const string KitDir = "Documentation/Art64/kit";
        static Texture2D ReadPng(string path) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(File.ReadAllBytes(path)); return t; }
        /// <summary>A part of the approved kit at the size the HUD needs (the imported copy stays when the kit folder is gone).</summary>
        static Sprite Kit(string name, string file, int w, int h)
        {
            string from = $"{KitDir}/{file}.png"; if (!File.Exists(from)) return AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtDir}/{name}.png"); return Save(name, HudPaint.Scaled(ReadPng(from), w, h), 1024, Vector4.zero);
        }
        static Sprite NewUi(string name) => Save(name, ReadPng($"Documentation/NewUI/{name}.png"), 1024, Vector4.zero);
        /// <summary>The kit digits with their blue light turned white.</summary>
        static Texture2D White(Texture2D t)
        {
            var px = t.GetPixels32();
            for (int i = 0; i < px.Length; i++) { byte m = (byte)Mathf.Max(px[i].r, Mathf.Max(px[i].g, px[i].b)); px[i] = new Color32(m, m, m, px[i].a); }
            t.SetPixels32(px); t.Apply(); return t;
        }
        static Sprite Small(string name, IconId id, int w, int h) => Save(name, HudPaint.Scaled(ReadPng($"{IconDir}/{IconIds.GameplayFile(id)}.png"), w, h), 128, Vector4.zero);

        static GameplayHudArt BuildArt(UITheme theme, IconLibrary lib, System.Text.StringBuilder log)
        {
            var art = AssetDatabase.LoadAssetAtPath<GameplayHudArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<GameplayHudArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            art.pad = Save("hud_pad", HudPaint.Pad(128, 30f), 256, new Vector4(36, 36, 36, 36));
            art.padBig = Save("hud_pad_big", HudPaint.Pad(128, 34f), 256, new Vector4(40, 40, 40, 40));
            art.padShadow = Save("hud_pad_shadow", HudPaint.Shadow(128, 30f, 14f), 256, new Vector4(48, 48, 48, 48));
            art.padRing = Save("hud_pad_ring", HudPaint.Ring(128, 30f, 5f), 256, new Vector4(36, 36, 36, 36));
            art.pillDark = Save("hud_pill_dark", HudPaint.Pill(64, 32), 128, new Vector4(16, 15, 16, 15));
            art.moodTrack = Save("hud_mood_track", HudPaint.MoodTrack(64, 34), 128, new Vector4(17, 16, 17, 16));
            art.moodFill = Save("hud_mood_fill", HudPaint.MoodFill(64, 30), 128, new Vector4(15, 14, 15, 14));
            art.moodGloss = Save("hud_mood_gloss", HudPaint.MoodGloss(64, 30), 128, new Vector4(15, 14, 15, 14));
            art.groundRing = Save("hud_ground_ring", HudPaint.GroundRing(256), 256, Vector4.zero);
            art.beam = Save("hud_beam", HudPaint.Beam(128, 256), 256, Vector4.zero);
            art.distPlate = Save("hud_dist_plate", ReadPng("Documentation/NewUI/hud_dist_plate.png"), 512, Vector4.zero);
            art.distRing = Save("hud_dist_ring", ReadPng("Documentation/NewUI/hud_dist_ring.png"), 512, Vector4.zero);
            art.zoneDisc = Save("hud_zone_disc", HudPaint.ZoneDisc(198), 256, Vector4.zero);
            art.zoneRing = Save("hud_zone_ring", HudPaint.ZoneRing(198), 256, Vector4.zero);
            art.zonePerson = Save("hud_zone_person", HudPaint.Person(128), 128, Vector4.zero);
            art.zoneFlag = Save("hud_zone_flag", HudPaint.Flag(128), 128, Vector4.zero);
            art.zonePlate = Save("hud_zone_plate", HudPaint.Slanted(404, 62, 17f, 0f), 512, Vector4.zero);
            art.zonePlateRing = Save("hud_zone_plate_ring", HudPaint.Slanted(404, 62, 17f, 4f), 512, Vector4.zero);
            art.hornPlaceholder = Save("hud_horn_placeholder", HudPaint.HornPlaceholder(128), 256, Vector4.zero);   // PLACEHOLDER until icon_horn.png
            art.wheelRim = Save("hud_wheel_rim", HudPaint.WheelRim(512), 512, Vector4.zero);
            art.tiltIcon = Save("hud_tilt_icon", HudPaint.TiltIcon(128), 256, Vector4.zero);
            art.wheel = ImportWheel();
            art.horn = lib.Sprite(IconId.Horn);                  // icon_horn.png when it exists (the HUD switches to it by itself)
            // PROMPT_64: map box (1.5 x screen size for the frame, 2 x for the small parts) and digital speedometer
            art.mapFrame = Save("hud_map_frame", ReadPng("Documentation/NewUI/hud_map_frame.png"), 1024, Vector4.zero); art.mapPlate = Save("hud_map_plate", ReadPng("Documentation/NewUI/hud_map_plate.png"), 1024, Vector4.zero); art.turnRight = Save("hud_turn_right", ReadPng("Documentation/NewUI/hud_turn_right.png"), 128, Vector4.zero); art.turnStraight = Save("hud_turn_straight", ReadPng("Documentation/NewUI/hud_turn_straight.png"), 128, Vector4.zero);
            art.mapCar = Kit("hud_map_car", "map_car_arrow", 144, 112); art.compassDisc = Kit("hud_compass_disc", "compass_disc", 96, 96); art.compassNeedle = Kit("hud_compass_needle", "compass_needle", 96, 96);
            art.mapPinPickup = Small("hud_map_pin_pickup", IconId.PinPickup, 84, 124); art.mapPinDropoff = Small("hud_map_pin_dropoff", IconId.PinDropoff, 84, 124);
            art.mapPlaces = new Sprite[(int)MapPlaceKind.Count]; for (int i = 0; i < art.mapPlaces.Length; i++) art.mapPlaces[i] = Save("hud_map_place_" + ((MapPlaceKind)i).ToString().ToLowerInvariant(), HudPaint.PlaceIcon(60, (MapPlaceKind)i), 128, Vector4.zero);
            var digits = Path.Combine(KitDir, "digits_0_9.png"); if (File.Exists(digits)) art.speedDigits = Save("hud_speed_digits", White(HudPaint.Digits(ReadPng(digits))), 1024, Vector4.zero);
            art.speedBlock = Save("hud_speed_block", HudPaint.SpeedBlock(56, 64), 128, Vector4.zero); art.speedShade = NewUi("hud_speed_dome"); art.gearBox = Save("hud_gear_box", HudPaint.GearBox(72, 68), 128, Vector4.zero);
            // PROMPT_78: the approved round buttons, pedals, symbols and dark panels
            art.roundButton = NewUi("hud_button"); art.pedalBrake = NewUi("hud_pedal_brake"); art.pedalGas = NewUi("hud_pedal_gas");
            art.symPause = NewUi("hud_sym_pause"); art.symCam = NewUi("hud_sym_cam"); art.symLight = NewUi("hud_sym_light"); art.symHorn = NewUi("hud_sym_horn"); art.symBrk = NewUi("hud_sym_brk"); art.symLeft = NewUi("hud_sym_left"); art.symRight = NewUi("hud_sym_right");
            art.panelCoins = NewUi("hud_panel_coins"); art.panelTimer = NewUi("hud_panel_timer"); art.panelCard = NewUi("hud_panel_card"); art.panelBanner = NewUi("hud_panel_banner");
            art.buttonGlow = NewUi("hud_glow"); art.shadeCorner = NewUi("hud_shade_corner"); art.shadeBottom = NewUi("hud_shade_bottom");
            var pages = AtlasPages(theme, lib, art); art.atlas = HudAtlasBuilder.Build(pages, log); log.AppendLine(HudAtlasBuilder.Check(pages, art.atlas));
            EditorUtility.SetDirty(art); EditorUtility.SetDirty(lib);
            log.AppendLine("hud art painted: pad, pad_big, shadow, ring, pill, bar fill, ground ring, beam, horn placeholder");
            return art;
        }

        /// <summary>Which picture is on which atlas page: 0 = on screen in every drive, 1 = mission parts, steering arrows and rare faces, 2 = map box and speedometer. The steering wheel keeps its own texture (768 px, drawn only in WHEEL).</summary>
        static Sprite[][] AtlasPages(UITheme theme, IconLibrary lib, GameplayHudArt art)
        {
            Sprite[] Icons(params IconId[] ids) => Array.ConvertAll(ids, lib.Sprite);
            var page0 = new System.Collections.Generic.List<Sprite>(Icons(IconId.Coin, IconId.RouteArrow));   // PROMPT_78 replaced the other button icons (NewArt)
            page0.AddRange(new[] { art.pad, art.padBig, art.padShadow, art.padRing, art.pillDark, art.moodTrack, art.moodFill, art.moodGloss, art.tiltIcon, art.HornSprite, theme.coinPill, theme.panel, theme.circle, theme.blue_.normal });
            page0.AddRange(new[] { art.distPlate, art.distRing, art.zoneDisc, art.zoneRing, art.zonePerson, art.zoneFlag, art.zonePlate, art.zonePlateRing });
            var page2 = new System.Collections.Generic.List<Sprite> { art.mapFrame, art.mapPlate, art.turnRight, art.turnStraight, art.mapCar, art.compassDisc, art.compassNeedle, art.mapPinPickup, art.mapPinDropoff, art.speedDigits, art.speedBlock, art.gearBox }; page2.AddRange(art.mapPlaces);
            page0.AddRange(art.NewArt); page0.Add(art.speedShade);
            return new[] { page0.ToArray(), Icons(IconId.Stopwatch, IconId.Star, IconId.MoodHappy, IconId.MoodNeutral, IconId.MoodAngry, IconId.SteerLeft, IconId.SteerRight), page2.ToArray() };
        }

        /// <summary>PROMPT_53 follow-up (HUD SetPass): atlas, prefab and the HUD stills in one Unity run.</summary>
        public static void BatchHudSetPass()
        {
            try { BatchUpdatePrefab(); UiStills.RenderPhase53(); File.WriteAllText("Logs/p53b_build.txt", "OK"); }
            catch (Exception e) { Debug.LogError("[RealDrive] HUD atlas build failed: " + e); File.WriteAllText("Logs/p53b_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        // ================================================================ layers
        static void AddLayers(System.Text.StringBuilder log)
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            foreach (var name in new[] { HudMinimap.RoadLayer, HudMinimap.BuildingLayer, HudMinimap.OnlyLayer })
            {
                bool have = false; int free = -1;
                for (int i = 8; i < layers.arraySize; i++)
                {
                    string v = layers.GetArrayElementAtIndex(i).stringValue;
                    if (v == name) { have = true; break; }
                    if (free < 0 && string.IsNullOrEmpty(v)) free = i;
                }
                if (have) continue;
                if (free < 0) throw new Exception("No free user layer for " + name);
                layers.GetArrayElementAtIndex(free).stringValue = name; log.AppendLine("layer " + free + " = " + name);
            }
            tm.ApplyModifiedProperties();
        }
    }
}
