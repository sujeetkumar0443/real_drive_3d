using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Garage Screen: paints the garage art, writes the car catalog (one CarInfo per built player car, with a rendered thumbnail), saves the GarageScreen prefab and the Garage scene
    /// (camera, lights, turntable, background canvas behind the car) and sets the build settings.
    /// Batch: -executeMethod RealDrive.EditorTools.GarageBuilder.BatchBuild. Stills (needs graphics): GarageBuilder.BatchStills.
    /// </summary>
    public static class GarageBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Garage", ThumbDir = "Assets/_Project/Art/UI/Garage/Thumbnails", DataDir = "Assets/_Project/Data/Vehicles/Garage";
        const string ArtPath = "Assets/_Project/Resources/GarageArt.asset", CatalogPath = "Assets/_Project/Resources/CarCatalog.asset";
        const string PrefabPath = "Assets/_Project/Prefabs/UI/GarageScreen.prefab", ScenePath = "Assets/_Project/Scenes/Garage.unity";
        const string ContactMatPath = "Assets/_Project/Materials/Garage_ContactShadow.mat";
        const float TurntableTop = 0.01f;
        const string TaxiId = "urban";   // the car the taxi missions have used so far

        [MenuItem("Real Drive/UI/Build Garage Screen")]
        static void Menu() => Build();

        public static void BatchBuild()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Garage build failed: " + e); File.WriteAllText("Logs/ui_garage_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        static Sprite Save(string dir, string name, Texture2D tex, Vector4 border = default, int maxSize = 1024)
        {
            string path = $"{dir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true; imp.spriteBorder = border; imp.maxTextureSize = maxSize;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void Build()
        {
            var theme = UITheme.Load();
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            if (IconLibrary.Get(IconId.Coin) == null) throw new Exception("Run Real Drive > UI > Build Menu Art first.");
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(ThumbDir); Directory.CreateDirectory(DataDir);
            var log = new StringBuilder();

            BuildArt();
            var catalog = BuildCatalog(log);
            BuildPrefabAndScene(theme, catalog, log);
            File.WriteAllText("Logs/ui_garage_build.txt", log.ToString());
            Debug.Log("[RealDrive] Garage screen built.\n" + log);
        }

        // ------------------------------------------------------------------ art

        static Texture2D Box(int w, int h, float slant, string variant, int state = 0, float k = 0.8f, float band = 7f) => UiKitPaint.Button(w, h, slant, variant, state, k, band);

        static void BuildArt()
        {
            var art = AssetDatabase.LoadAssetAtPath<GarageArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<GarageArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            art.back = Save(ArtDir, "back", Box(130, 76, 14, "red"));
            art.plus = Save(ArtDir, "plus", Box(90, 70, 10, "green"));
            art.coinPill = Save(ArtDir, "coin_pill", Box(280, 70, 14, "indigo", 0, 0.7f, 5f));
            art.chip = Save(ArtDir, "level_chip", UiKitPaint.RoundFrame(250, 38, 4f, new UiKitPaint.Style
            {
                outline = 0, rim = 2, inner = 0, rimA = UiKitPaint.Hex("#6FD0FF"), rimB = UiKitPaint.Hex("#3C9CF0"), rimC = UiKitPaint.Hex("#2A6AC0"),
                faceA = UiKitPaint.Hex("#1E7FD6"), faceB = UiKitPaint.Hex("#1668BC"), faceC = UiKitPaint.Hex("#10549E"),
            }));
            art.portraitFrame = Save(ArtDir, "portrait_frame", UiKitPaint.RoundFrame(84, 84, 6f, new UiKitPaint.Style
            {
                outline = 1, rim = 3, inner = 0, rimA = UiKitPaint.Hex("#BFF4FF"), rimB = UiKitPaint.Hex("#4CD0FF"), rimC = UiKitPaint.Hex("#2A8CD0"),
                faceA = UiKitPaint.Hex("#12305E"), faceB = UiKitPaint.Hex("#0C2246"), faceC = UiKitPaint.Hex("#081630"),
            }));
            art.specPanel = Save(ArtDir, "spec_panel", UiKitPaint.RoundFrame(330, 330, 10f, new UiKitPaint.Style
            {
                outline = 2, rim = 3, inner = 0, rimA = UiKitPaint.Hex("#8FE0FF"), rimB = UiKitPaint.Hex("#3C9CF0"), rimC = UiKitPaint.Hex("#2A6AC0"),
                faceA = Alpha("#132C5E", 0.86f), faceB = Alpha("#0E2248", 0.86f), faceC = Alpha("#0A1834", 0.86f),
            }));
            art.specTab = Save(ArtDir, "spec_tab", Box(272, 54, 18, "purple", 0, 0.7f, 4f));
            art.barTrack = Save(ArtDir, "bar_track", UiKitPaint.SliderTrack(96, 14), new Vector4(8, 6, 8, 6));
            art.barFill = Save(ArtDir, "bar_fill", UiKitPaint.RoundFrame(64, 10, 5f, new UiKitPaint.Style
            {
                outline = 0, rim = 0, inner = 0, faceA = UiKitPaint.Hex("#FFE65A"), faceB = UiKitPaint.Hex("#FFC400"), faceC = UiKitPaint.Hex("#E89A00"),
            }), new Vector4(5, 4, 5, 4));
            art.buy = Save(ArtDir, "buy", Box(480, 110, 34, "gold", 0, 1f, 8f));
            art.buyPressed = Save(ArtDir, "buy_pressed", Box(480, 110, 34, "gold", 1, 1f, 8f));
            art.select = Save(ArtDir, "select", Box(480, 110, 34, "green", 0, 1f, 8f));
            art.selectPressed = Save(ArtDir, "select_pressed", Box(480, 110, 34, "green", 1, 1f, 8f));
            art.selected = Save(ArtDir, "selected", Box(480, 110, 34, "greygreen", 0, 1f, 8f));
            art.cardSelected = Save(ArtDir, "card_selected", Box(286, 140, 4, "green", 0, 0.8f, 0f));
            art.cardOwned = Save(ArtDir, "card_owned", Box(286, 140, 4, "gold", 0, 0.8f, 0f));
            art.cardLocked = Save(ArtDir, "card_locked", Box(286, 140, 4, "red", 0, 0.8f, 0f));
            art.cardGlow = Save(ArtDir, "card_glow", Glow(314, 168, 14f, new Color(0.25f, 1f, 0.7f)));
            art.padlock = Save(ArtDir, "padlock", Padlock(80, 96));
            Save(ArtDir, "showroom", Showroom(1280, 576), default, 2048);
            Save(ArtDir, "pedestal", Pedestal(512), default, 512);
            Save(ArtDir, "pedestal_base", PedestalBase(512), default, 512);
            Save(ArtDir, "contact_shadow", ContactShadow(128), default, 128);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets();
        }

        static Color Alpha(string hex, float a) { var c = UiKitPaint.Hex(hex); c.a = a; return c; }

        static Texture2D Glow(int w, int h, float width, Color colour) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float dx = Mathf.Max(0f, Mathf.Max(width - x, x - (w - width))), dy = Mathf.Max(0f, Mathf.Max(width - y, y - (h - width)));
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            var c = colour; c.a = Mathf.Clamp01(1f - d / width) * 0.85f;
            return c;
        });

        static Texture2D Padlock(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>   // y = 0 is the bottom
        {
            bool body = x > w * 0.08f && x < w * 0.92f && y > h * 0.04f && y < h * 0.58f;
            float r = Vector2.Distance(new Vector2(x, y), new Vector2(w * 0.5f, h * 0.66f));
            bool shackle = (y >= h * 0.66f && r < w * 0.34f && r > w * 0.19f) || (y >= h * 0.55f && y < h * 0.66f && Mathf.Abs(x - w * 0.5f) < w * 0.34f && Mathf.Abs(x - w * 0.5f) > w * 0.19f);
            bool hole = Vector2.Distance(new Vector2(x, y), new Vector2(w * 0.5f, h * 0.36f)) < w * 0.1f || (Mathf.Abs(x - w * 0.5f) < w * 0.04f && y > h * 0.18f && y < h * 0.36f);
            return (body && !hole) || shackle ? Color.white : UiKitPaint.Clear;
        });

        static Color Rgb(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);

        /// <summary>The showroom behind the car (our own painting): navy wall with soft light columns, a blue horizon line, a floor with faint perspective lines and a pool of light, vignette. y = 0 is the bottom.</summary>
        static Texture2D Showroom(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float u = x / w, v = y / h, aspect = (float)w / h;
            const float horizon = 0.485f;
            float Bell(float d, float width) => Mathf.Exp(-d * d / (width * width));
            Color c;
            if (v >= horizon)
            {
                float k = Mathf.Clamp01((v - horizon) / (1f - horizon));
                c = Color.Lerp(Rgb(16, 36, 88), Rgb(7, 15, 40), Mathf.Sqrt(k));
                float column = 0f;
                foreach (float cx in new[] { 0.29f, 0.42f, 0.58f, 0.71f }) column += Bell(u - cx, 0.016f);
                c += Rgb(24, 62, 150) * (column * Mathf.Pow(1f - k, 1.6f) * 0.75f);
            }
            else
            {
                float k = Mathf.Clamp01((horizon - v) / horizon);
                c = Color.Lerp(Rgb(13, 30, 72), Rgb(5, 10, 28), k);
                float depth = horizon + 0.035f - v;                       // distance below the vanishing point
                float across = (u - 0.5f) * aspect / depth / 0.55f, along = 0.55f / depth;
                float Line(float t, float px) { float d = Mathf.Abs(t - Mathf.Round(t)); return Mathf.Clamp01(1f - d / px); }
                float grid = Mathf.Max(Line(across, 0.0022f / depth), Line(along, 0.004f / (depth * depth) * 0.55f));
                c += Rgb(40, 100, 210) * (grid * 0.22f * Mathf.Clamp01(k * 4f));
                float ex = (u - 0.5f) / 0.30f, ey = (v - 0.29f) / 0.17f;
                c += Rgb(22, 52, 120) * (Mathf.Exp(-(ex * ex + ey * ey)) * 0.6f);
            }
            float side = Bell(u - 0.5f, 0.55f);
            c += Rgb(60, 140, 255) * ((Bell(v - horizon, 0.0035f) * 0.8f + Bell(v - horizon, 0.03f) * 0.18f) * side);
            float vx = (u - 0.5f) / 0.68f, vy = (v - 0.5f) / 0.75f;
            c *= Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(vx * vx + vy * vy - 0.25f));
            c.a = 1f;
            return c;
        });

        static float DiscRadius(float x, float y, int s) => Vector2.Distance(new Vector2(x, y), new Vector2(s * 0.5f, s * 0.5f)) / (s * 0.5f);

        /// <summary>Top of the turntable: a lit navy disc with a faint inner ring and a glowing blue rim.</summary>
        static Texture2D Pedestal(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float r = DiscRadius(x, y, s);
            if (r >= 1f) return UiKitPaint.Clear;
            if (r > 0.945f) return Rgb(80, 180, 255, Mathf.Clamp01((1f - r) / 0.055f) * 0.4f);   // halo outside the rim
            if (r > 0.915f) return Rgb(92, 196, 255);
            var c = Color.Lerp(Rgb(58, 100, 172), Rgb(10, 22, 52), Mathf.SmoothStep(0f, 1f, r / 0.9f));
            if (r > 0.66f && r < 0.672f) c = Color.Lerp(c, Rgb(110, 90, 230), 0.7f);
            if (r > 0.87f) c = Color.Lerp(c, Rgb(40, 110, 220), (r - 0.87f) / 0.045f * 0.5f);
            return c;
        });

        /// <summary>The same disc a little lower: what shows of it under the top is the side of the turntable.</summary>
        static Texture2D PedestalBase(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float r = DiscRadius(x, y, s);
            if (r >= 0.945f) return UiKitPaint.Clear;
            return r > 0.915f ? Rgb(26, 70, 150) : Rgb(6, 14, 36);
        });

        /// <summary>Round soft black blob; the viewer stretches it under the body and repeats it under each wheel (one mesh).</summary>
        static Texture2D ContactShadow(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float r = DiscRadius(x, y, s);
            return r >= 1f ? UiKitPaint.Clear : new Color(0f, 0f, 0f, 0.8f * Mathf.SmoothStep(0f, 1f, (1f - r) / 0.65f));
        });

        // ------------------------------------------------------------------ catalog

        static CarCatalog BuildCatalog(StringBuilder log)
        {
            var specs = PlayerCarBuilder.CatalogSpecs().Where(s => File.Exists($"{PlayerCarBuilder.OutDir}/{s.id}.prefab")).ToList();
            if (specs.Count == 0) throw new Exception("No player car prefabs: run Real Drive > Vehicles > Build player cars.");
            float minSpeed = specs.Min(s => s.speed), maxSpeed = specs.Max(s => s.speed), minTorque = specs.Min(s => s.torque), maxTorque = specs.Max(s => s.torque);
            float minAccel = specs.Min(s => s.torque / s.mass), maxAccel = specs.Max(s => s.torque / s.mass);
            float Handle(float mass, float grip) => grip * 2f - mass / 2100f;
            float minHandle = specs.Min(s => Handle(s.mass, s.grip)), maxHandle = specs.Max(s => Handle(s.mass, s.grip));
            float Stat(float v, float lo, float hi) => Mathf.Round(Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(lo, hi, v)) * 100f) / 100f;

            var scene = EditorSceneManager.NewPreviewScene();
            var cars = new List<CarInfo>();
            try
            {
                var sun = new GameObject("Sun", typeof(Light)); SceneManager.MoveGameObjectToScene(sun, scene);
                var l = sun.GetComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.5f; sun.transform.rotation = Quaternion.Euler(40f, -25f, 0f);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.7f, 0.72f, 0.76f);
                ShaderUtil.allowAsyncCompilation = false;
                GarageCarViewer.Snapshot(AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerCarBuilder.OutDir}/{specs[0].id}.prefab"), 64, 40, scene);   // warm-up: the first batch render comes out unlit
                foreach (var s in specs)
                {
                    string path = $"{DataDir}/{s.id}.asset";
                    var car = AssetDatabase.LoadAssetAtPath<CarInfo>(path);
                    if (car == null) { car = ScriptableObject.CreateInstance<CarInfo>(); AssetDatabase.CreateAsset(car, path); }
                    car.id = s.id;
                    car.displayName = s.id == TaxiId ? "City Taxi" : s.name;
                    car.previewPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerCarBuilder.OutDir}/{s.id}.prefab");
                    car.ownedByDefault = s.id == TaxiId;
                    car.speed = Stat(s.speed, minSpeed, maxSpeed); car.power = Stat(s.torque, minTorque, maxTorque);
                    car.handling = Stat(Handle(s.mass, s.grip), minHandle, maxHandle); car.acceleration = Stat(s.torque / s.mass, minAccel, maxAccel);
                    float score = Mathf.InverseLerp(0.3f, 1f, (car.speed + car.power + car.handling + car.acceleration) * 0.25f);
                    car.price = car.ownedByDefault ? 0 : Mathf.RoundToInt(Mathf.Lerp(10000f, 150000f, score * score) / 500f) * 500;
                    car.thumbnail = Save(ThumbDir, s.id, GarageCarViewer.Snapshot(car.previewPrefab, 256, 160, scene), default, 256);
                    EditorUtility.SetDirty(car);
                    cars.Add(car);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }

            var catalog = AssetDatabase.LoadAssetAtPath<CarCatalog>(CatalogPath);
            if (catalog == null) { catalog = ScriptableObject.CreateInstance<CarCatalog>(); AssetDatabase.CreateAsset(catalog, CatalogPath); }
            catalog.cars = cars.OrderBy(c => c.ownedByDefault ? 0 : 1).ThenBy(c => c.price).ThenBy(c => c.id, StringComparer.Ordinal).ToList();
            var gift = catalog.cars.FirstOrDefault(c => !c.ownedByDefault);
            catalog.dailyGiftCarId = gift != null ? gift.id : "";
            EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssets();
            log.AppendLine($"catalog: {cars.Count} real cars, Day 7 gift: {catalog.dailyGiftCarId}");
            foreach (var c in catalog.cars) log.AppendLine($"  {c.id,-18} {c.displayName,-18} price {c.price,7}  spd {c.speed:0.00} pow {c.power:0.00} hnd {c.handling:0.00} acc {c.acceleration:0.00}");
            return catalog;
        }

        // ------------------------------------------------------------------ prefab + scene

        static Material Flat(string path, string texture, int queue)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArtDir}/{texture}.png"));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = queue;   // above the background canvas (3000): base, then top, then the car shadow
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Camera, lights and the 3D showroom with its turntable (PROMPT_77, numbers of layout_11).</summary>
        internal static GarageCarViewer BuildStage(out Camera camera)
        {
            var camGo = new GameObject("GarageCamera", typeof(Camera)); camGo.tag = "MainCamera";
            camera = camGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = GarageShowroom.Back; camera.fieldOfView = 30f; camera.nearClipPlane = 0.5f; camera.farClipPlane = 60f;
            camGo.transform.position = new Vector3(0f, TurntableTop + 2.3f, -9.4f);
            camGo.transform.LookAt(new Vector3(0f, TurntableTop + 0.52f, 0f));

            var stage = GarageShowroom.Build(TurntableTop);
            Light Make(string name, LightType type, float intensity, Color colour, Vector3 at, Vector3 euler)
            {
                var l = new GameObject(name, typeof(Light)).GetComponent<Light>(); l.type = type; l.intensity = intensity; l.color = colour; l.shadows = LightShadows.None; l.range = 15f;
                l.transform.position = at; l.transform.rotation = Quaternion.Euler(euler); return l;
            }
            RenderSettings.sun = Make("KeyLight", LightType.Directional, 1.05f, new Color(1f, 0.945f, 0.86f), Vector3.zero, new Vector3(52f, -22f, 0f));
            Make("RimLight", LightType.Directional, 0.55f, new Color(0.72f, 0.82f, 1f), Vector3.zero, new Vector3(20f, 140f, 0f));
            Make("BlueLight", LightType.Point, 11f, new Color(0.44f, 0.66f, 1f), new Vector3(-6.5f, 3.6f, 4f), Vector3.zero);
            Make("OrangeLight", LightType.Point, 9f, new Color(1f, 0.65f, 0.25f), new Vector3(6.5f, 3.2f, 4f), Vector3.zero);

            var turntable = new GameObject("Turntable").transform;
            turntable.position = new Vector3(0f, TurntableTop, 0f);   // wheels, shadow and disc share one plane
            var viewer = new GameObject("GarageCarViewer").AddComponent<GarageCarViewer>();
            viewer.viewCamera = camera; viewer.turntable = turntable; viewer.pedestal = stage;
            viewer.shadowMaterial = Flat(ContactMatPath, "contact_shadow", 3003);
            return viewer;
        }

        internal static void BuildPrefabAndScene(UITheme theme, CarCatalog catalog, StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = GarageScreen.Build(theme, host.transform, catalog);
            var coins = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GetCoinsScreen.prefab");
            if (coins == null) throw new Exception("Run Real Drive > UI > Build Main Menu Screen first.");
            screen.getCoinsPrefab = coins.GetComponent<GetCoinsScreen>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, PrefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var viewer = BuildStage(out _);
            var canvas = UiFactory.CreateCanvas("GarageCanvas", 1);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            var placed = instance.GetComponent<GarageScreen>();
            placed.viewer = viewer; placed.dragArea.viewer = viewer;
            EditorUtility.SetDirty(placed); EditorUtility.SetDirty(placed.dragArea);
            PrefabUtility.RecordPrefabInstancePropertyModifications(placed);
            PrefabUtility.RecordPrefabInstancePropertyModifications(placed.dragArea);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            UiKitBuilder.SetBuildScenes();
            log.AppendLine("prefab " + PrefabPath + ", scene " + ScenePath);
        }
    }
}
