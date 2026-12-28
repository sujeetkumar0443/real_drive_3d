using System;
using System.IO;
using System.Linq;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_77. Batch, with graphics: -executeMethod RealDrive.EditorTools.Prompt77Stills.Batch builds the Garage prefab and scene (catalog, car data and thumbnails are left alone),
    /// gives the driving HUD prefab the new message pill (nothing else in it changes) and takes Logs/p77_*.png. .Pictures only takes the pictures.
    /// </summary>
    public static class Prompt77Stills
    {
        const string HudPath = "Assets/_Project/Prefabs/UI/GameplayHud.prefab";

        public static void Batch() => Run(() => { Build(); Pictures_(); });
        public static void Pictures() => Run(Pictures_);

        static void Run(Action what)
        {
            int code = 0; try { what(); File.WriteAllText("Logs/p77_build.txt", "OK"); } catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/p77_build.txt", e.ToString()); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Build()
        {
            var theme = UITheme.Load();
            GarageBuilder.BuildPrefabAndScene(theme, CarCatalog.Load(), new System.Text.StringBuilder());
            HudToast(theme);
        }

        static void HudToast(UITheme theme)
        {
            var root = PrefabUtility.LoadPrefabContents(HudPath);
            try
            {
                var hud = root.GetComponent<GameplayHud>(); var old = hud.toast; var was = (RectTransform)old.transform;
                var toast = ToastView.Build(theme, was.parent); var now = (RectTransform)toast.transform;
                now.anchorMin = was.anchorMin; now.anchorMax = was.anchorMax; now.pivot = was.pivot; now.anchoredPosition = was.anchoredPosition;
                now.SetSiblingIndex(was.GetSiblingIndex());
                hud.toast = toast; UnityEngine.Object.DestroyImmediate(old.gameObject);
                PrefabUtility.SaveAsPrefabAsset(root, HudPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ------------------------------------------------------------------ pictures
        static void Pictures_()
        {
            ShaderUtil.allowAsyncCompilation = false;
            Still("p77_warmup", 640, 360, "urban", 90f); File.Delete("Logs/p77_warmup.png");
            string locked = CarCatalog.Load().cars.First(c => c.id == "lightbody_pickup").id;
            foreach (var (w, h, size) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9") })
            {
                Still($"p77_owned_{size}", w, h, "urban", 90f);
                Still($"p77_locked_{size}", w, h, locked, 30f);
            }
            Still("p77_turned_16x9", 1920, 1080, "urban", 205f);
            Still("p77_longest_turned_16x9", 1920, 1080, "patrol_73", 180f);
            Still("p77_smallest_16x9", 1920, 1080, "lasley_gt", 90f);
            Still("p77_message_16x9", 1920, 1080, "lightbody_pickup", 90f, s => s.toast.Show(GarageScreen.NotEnough));
            HudMessage();
            Sheet();
        }

        /// <summary>The driving HUD with its message pill open (on a plain background).</summary>
        static void HudMessage()
        {
            var rt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32);
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var camera = Camera.main; camera.targetTexture = rt; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.32f, 0.4f, 0.5f);
            var hud = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HudPath));
            var canvas = hud.GetComponentInChildren<Canvas>(true);
            if (canvas == null) { canvas = OnCamera(camera); hud.transform.SetParent(canvas.transform, false); }
            else { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f; }
            hud.SetActive(true); var toast = hud.GetComponent<GameplayHud>().toast; for (var p = toast.transform.parent; p != null; p = p.parent) p.gameObject.SetActive(true); toast.Show("WRONG WAY");
            Canvas.ForceUpdateCanvases(); camera.Render(); Canvas.ForceUpdateCanvases(); camera.Render();
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); Grab(rt, tex, 0, 0); File.WriteAllBytes("Logs/p77_hud_message.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); camera.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
        }

        static Camera Stage(out GarageCarViewer viewer, RenderTexture rt)
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Garage.unity", OpenSceneMode.Single);
            viewer = UnityEngine.Object.FindAnyObjectByType<GarageCarViewer>();
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (canvas.isRootCanvas) UnityEngine.Object.DestroyImmediate(canvas.gameObject);
            var camera = viewer.viewCamera; camera.targetTexture = rt; return camera;
        }

        static void Grab(RenderTexture rt, Texture2D into, int x, int y)
        {
            var previous = RenderTexture.active; RenderTexture.active = rt; into.ReadPixels(new Rect(0, 0, rt.width, rt.height), x, y); into.Apply(); RenderTexture.active = previous;
        }

        static Canvas OnCamera(Camera camera)
        {
            // the screen canvas is an overlay in the game; for the picture it is a camera canvas just in front of the camera
            var canvas = UiFactory.CreateCanvas("PictureCanvas", 1); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f; return canvas;
        }

        static void Still(string name, int w, int h, string car, float angle, Action<GarageScreen> then = null)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var camera = Stage(out var viewer, rt);
            var canvas = OnCamera(camera);
            var save = new MemorySave();
            var profiles = new ProfileService(save); profiles.Create("ALEX", 2, out _); profiles.Select(1); profiles.SetLook(1, Gender.Female, 2);
            save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450, levels = { new LevelRecord { id = "L1", stars = 3 }, new LevelRecord { id = "L2", stars = 2 }, new LevelRecord { id = "L3", stars = 1 } } });
            var catalog = CarCatalog.Load();
            var screen = GarageScreen.Build(UITheme.Load(), canvas.transform, catalog);
            UIShimmer.ResetForTests(); Canvas.ForceUpdateCanvases();
            screen.Bind(new CarService(catalog, save, profiles), profiles, null, viewer);
            camera.Render(); Canvas.ForceUpdateCanvases();
            screen.Preview(car, false); screen.Tick(1f); then?.Invoke(screen);
            screen.GetComponent<SlantFx>().Show(3.4f);
            viewer.Rotator.Reset(angle); screen.Relayout(); viewer.Apply();
            Canvas.ForceUpdateCanvases(); camera.Render(); Canvas.ForceUpdateCanvases(); camera.Render();
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); Grab(rt, tex, 0, 0);
            File.WriteAllBytes($"Logs/{name}.png", tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            camera.targetTexture = null; viewer.Clear(); RenderTexture.ReleaseTemporary(rt);
        }

        /// <summary>All cars from the side, seen from just above the turntable: a gap under a tyre or a sunk tyre shows. The number is the height of the lowest tyre point over the turntable, in mm (worst wheel).</summary>
        static void Sheet()
        {
            const int W = 480, H = 210, Columns = 5;
            var cars = CarCatalog.Load().cars; int rows = (cars.Count + Columns - 1) / Columns;
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var camera = Stage(out var viewer, rt);
            float top = viewer.turntable.position.y;
            camera.fieldOfView = 15f; camera.transform.position = new Vector3(0f, top + 0.95f, -11f); camera.transform.LookAt(new Vector3(0f, top + 0.6f, 0f));
            var canvas = OnCamera(camera);
            var label = SlantKit.Text(SlantArt.Need(), "Label", canvas.transform, "", SlantWeight.Black, 60f, Color.white, TextAlignmentOptions.Center);
            UiFactory.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(1500f, 110f));
            var sheet = new Texture2D(W * Columns, H * rows, TextureFormat.RGB24, false);
            var report = new System.Text.StringBuilder();
            for (int i = 0; i < cars.Count; i++)
            {
                viewer.Clear(); viewer.Show(cars[i], false); viewer.Rotator.Reset(90f); viewer.Apply();
                float worst = 0f;
                foreach (Transform wheel in viewer.Preview.transform.Find("Wheels"))
                {
                    float low = float.MaxValue;
                    foreach (var f in wheel.GetComponentsInChildren<MeshFilter>()) foreach (var v in f.sharedMesh.vertices) low = Mathf.Min(low, f.transform.TransformPoint(v).y);
                    if (Mathf.Abs(low - top) > Mathf.Abs(worst)) worst = low - top;
                }
                report.AppendLine($"{cars[i].id} {worst * 1000f:0.0} mm");
                label.text = $"{cars[i].displayName}  {worst * 1000f:0} MM";
                Canvas.ForceUpdateCanvases(); camera.Render(); camera.Render();
                Grab(rt, sheet, (i % Columns) * W, (rows - 1 - i / Columns) * H);
            }
            File.WriteAllBytes("Logs/p77_all_cars.png", sheet.EncodeToPNG()); File.WriteAllText("Logs/p77_wheels.txt", report.ToString());
            UnityEngine.Object.DestroyImmediate(sheet); camera.targetTexture = null; viewer.Clear(); RenderTexture.ReleaseTemporary(rt);
        }
    }
}
