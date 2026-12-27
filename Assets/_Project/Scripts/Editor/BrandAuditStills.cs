using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_44 brand audit pictures: Logs/brand_badges44_*.png (only the meshes named "badge" of every car model, front and rear) and Logs/brand_cars44_*.png (front and rear of every player car prefab).
    /// Batch: -executeMethod RealDrive.EditorTools.BrandAuditStills.Run</summary>
    public static class BrandAuditStills
    {
        const int W = 400, H = 230, PerSheet = 8;

        [MenuItem("Real Drive/Diagnostics/Brand audit stills")]
        public static void Run()
        {
            Directory.CreateDirectory("Logs");
            var ids = Directory.GetDirectories("Assets/_Project/Art/TrafficCars").Select(Path.GetFileName).OrderBy(s => s).ToArray();
            var log = new System.Text.StringBuilder();
            foreach (bool badges in new[] { true, false })
                for (int s = 0; s * PerSheet < ids.Length; s++)
                    Sheet(ids.Skip(s * PerSheet).Take(PerSheet).ToArray(), badges, $"Logs/brand_{(badges ? "badges" : "cars")}44_{s}.png", log);
            File.WriteAllText("Logs/brand_stills44.txt", log.ToString());
        }

        static void Sheet(string[] ids, bool badges, string path, System.Text.StringBuilder log)
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f;
                sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f); SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
                var cam = new GameObject("Cam").AddComponent<Camera>(); SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
                cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.25f, 0.3f, 0.4f); cam.orthographic = true; cam.nearClipPlane = 0.1f;
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.7f, 0.7f, 0.72f);
                var sheet = new Texture2D(W * 4, H * ids.Length, TextureFormat.RGB24, false);
                for (int i = 0; i < ids.Length; i++)
                {
                    string file = badges ? $"Assets/_Project/Art/TrafficCars/{ids[i]}/{ids[i]}.fbx" : $"Assets/_Project/Prefabs/PlayerCars/{ids[i]}.prefab";
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(file);
                    if (asset == null) { log.AppendLine("missing " + file); continue; }
                    var car = Object.Instantiate(asset); car.SetActive(true); SceneManager.MoveGameObjectToScene(car, scene);
                    var all = car.GetComponentsInChildren<Renderer>();
                    var whole = all[0].bounds; foreach (var r in all) whole.Encapsulate(r.bounds);
                    var shown = all.Where(r => !badges || r.name.ToLowerInvariant().Contains("badge")).ToArray();
                    foreach (var r in all) r.enabled = shown.Contains(r);
                    if (badges) log.AppendLine($"{ids[i]} row {i} of {Path.GetFileName(path)}: {string.Join(", ", shown.Select(r => r.name))}");
                    Vector3 axis = whole.size.z >= whole.size.x ? Vector3.forward : Vector3.right;
                    for (int view = 0; view < 4; view++)
                    {
                        // views 0 / 1: the whole end of the car from each side; views 2 / 3: the same, zoomed on the middle (where an emblem sits)
                        Vector3 dir = view % 2 == 0 ? axis : -axis;
                        cam.transform.position = whole.center + dir * 10f; cam.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                        cam.orthographicSize = view < 2 ? 0.75f : 0.28f;
                        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
                        var req = new RenderPipeline.StandardRequest { destination = rt };
                        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        sheet.ReadPixels(new Rect(0, 0, W, H), view * W, (ids.Length - 1 - i) * H);
                        RenderTexture.active = prev; rt.Release(); Object.DestroyImmediate(rt);
                    }
                    Object.DestroyImmediate(car);
                }
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); ShaderUtil.allowAsyncCompilation = true; }
        }
    }
}
