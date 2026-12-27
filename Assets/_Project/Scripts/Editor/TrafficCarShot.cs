using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RealDrive.EditorTools
{
    /// <summary>Dev diagnostic: renders a contact sheet of traffic car PREFABS in an isolated preview scene (no play mode, does not touch open scenes).
    /// Flag: Logs/rd_traffic_shot.flag containing car ids; output Logs/traffic_sheet.png.</summary>
    [InitializeOnLoad]
    public static class TrafficCarShot
    {
        static double _next;
        static TrafficCarShot() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_traffic_shot.flag";
            if (!File.Exists(flag)) return;
            var ids = File.ReadAllText(flag).Trim().Split(' ');
            File.Delete(flag);
            try { Render(ids); } catch (System.Exception e) { Debug.LogError("[RealDrive] traffic shot failed: " + e); }
        }

        static void Render(string[] ids)
        {
            ShaderUtil.allowAsyncCompilation = false;
            bool all = ids.Length == 1 && ids[0] == "ALL";
            if (all)
            {
                var list = new System.Collections.Generic.List<string>();
                foreach (var f in Directory.GetFiles("Assets/_Project/Prefabs/Traffic", "*.prefab")) list.Add(Path.GetFileNameWithoutExtension(f));
                list.Sort(); ids = list.ToArray();
            }
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var lightGo = new GameObject("Sun"); var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.3f;
                lightGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
                SceneManager.MoveGameObjectToScene(lightGo, scene);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = new Vector3(3, 1, 3);
                floor.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Map/PLACEHOLDER_Asphalt.mat");
                SceneManager.MoveGameObjectToScene(floor, scene);
                var camGo = new GameObject("Cam"); var cam = camGo.AddComponent<Camera>();
                cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f); cam.fieldOfView = 35f; cam.nearClipPlane = 0.1f;
                SceneManager.MoveGameObjectToScene(camGo, scene);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.6f, 0.62f, 0.66f);

                // non-ALL: per car a SIDE view and a REAR view, two cars per row (4 tiles per row)
                int w = all ? 320 : 400, h = all ? 210 : 260;
                int cols = all ? 6 : 4, rows = all ? (ids.Length + 5) / 6 : (ids.Length + 1) / 2, views = all ? 1 : 2;
                var draws = new System.Text.StringBuilder("car  renderers  drawcalls(submeshes)  materials\n");
                var sheet = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
                for (int warm = 0; warm < 2; warm++) { var rt0 = new RenderTexture(64, 64, 24); cam.transform.position = new Vector3(-6f, 2f, -7f); cam.transform.LookAt(Vector3.zero); var rq = new RenderPipeline.StandardRequest { destination = rt0 }; if (RenderPipeline.SupportsRenderRequest(cam, rq)) RenderPipeline.SubmitRenderRequest(cam, rq); rt0.Release(); }
                for (int i = 0; i < ids.Length; i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Traffic/{ids[i]}.prefab");
                    if (prefab == null) continue;
                    var car = Object.Instantiate(prefab); car.SetActive(true);
                    SceneManager.MoveGameObjectToScene(car, scene);
                    int nr = 0, nd = 0; var mats = new System.Collections.Generic.HashSet<Material>();
                    foreach (var r in car.GetComponentsInChildren<Renderer>(false)) { nr++; nd += r.sharedMaterials.Length; foreach (var m in r.sharedMaterials) if (m) mats.Add(m); }
                    draws.AppendLine($"{ids[i]}  {nr}  {nd}  {mats.Count}");
                    for (int view = 0; view < views; view++)
                    {
                        car.transform.rotation = Quaternion.identity;
                        if (all) { cam.transform.position = new Vector3(-6.5f, 2.2f, -7.5f); cam.transform.LookAt(new Vector3(0f, 0.6f, 0f)); }
                        else if (view == 0) { cam.transform.position = new Vector3(7.5f, 0.9f, 0f); cam.transform.LookAt(new Vector3(0f, 0.55f, 0f)); }
                        else { cam.transform.position = new Vector3(0f, 1.0f, -7.0f); cam.transform.LookAt(new Vector3(0f, 0.6f, 0f)); }
                        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                        var req = new RenderPipeline.StandardRequest { destination = rt };
                        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        int tile = i * views + view;
                    int cx = tile % cols, cy = rows - 1 - tile / cols;
                        sheet.ReadPixels(new Rect(0, 0, w, h), cx * w, cy * h);
                        RenderTexture.active = prev; rt.Release(); Object.DestroyImmediate(rt);
                    }
                    Object.DestroyImmediate(car);
                }
                File.WriteAllBytes(all ? "Logs/traffic_sheet.png" : "Logs/traffic_sheet_side_rear.png", sheet.EncodeToPNG());
                File.WriteAllText("Logs/traffic_draws.txt", draws.ToString());
                Object.DestroyImmediate(sheet);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); ShaderUtil.allowAsyncCompilation = true; }
        }
    }
}
