using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Traffic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Dev diagnostic (no play mode): still sheets of car PREFABS in an isolated preview scene. Flag Logs/rd_car_stills.flag = "name kind:id kind:id ..." (kind = player | traffic).
    /// One row per car, four views: side, rear, front, cabin (driver seat through the glass). Output Logs/stills_name.png. "stats" as the name writes Logs/car_lod_stats.txt
    /// (triangles and draw calls of every traffic prefab per LOD, and of every player prefab).
    /// </summary>
    [InitializeOnLoad]
    public static class CarStills
    {
        static double _next;
        static CarStills() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_car_stills.flag";
            if (!File.Exists(flag)) return;
            var tok = File.ReadAllText(flag).Trim().Split(' ');
            File.Delete(flag);
            try { if (tok[0] == "stats") Stats(); else Render(tok[0], tok); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] car stills failed: " + e); }
        }

        /// <summary>PROMPT_35: one row per traffic car, three columns LOD0 / LOD1 / LOD2 (3/4 front view) with paint colours from the palette. Batch: -executeMethod RealDrive.EditorTools.CarStills.LodSheetBatch</summary>
        public static void LodSheetBatch()
        {
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var ids = new List<string> { "apex_gt", "carter_sedan", "lolita", "tipo_400", "urban", "lightbody_pickup" };
                var scene = EditorSceneManager.NewPreviewScene();
                var lightGo = new GameObject("Sun"); var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.3f;
                lightGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f); SceneManager.MoveGameObjectToScene(lightGo, scene);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = new Vector3(3, 1, 3);
                floor.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Map/PLACEHOLDER_Asphalt.mat");
                SceneManager.MoveGameObjectToScene(floor, scene);
                var camGo = new GameObject("Cam"); var cam = camGo.AddComponent<Camera>();
                cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f); cam.fieldOfView = 35f;
                SceneManager.MoveGameObjectToScene(camGo, scene);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.6f, 0.62f, 0.66f);
                const int w = 500, h = 300;
                var sheet = new Texture2D(w * 3, h * ids.Count, TextureFormat.RGB24, false);
                for (int i = 0; i < ids.Count; i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf("traffic", ids[i])); if (prefab == null) continue;
                    var car = Object.Instantiate(prefab); car.SetActive(true); SceneManager.MoveGameObjectToScene(car, scene);
                    var tc = car.GetComponent<TrafficCar>(); tc.Init(); tc.SetPaint(TrafficPaint.Palette[(i * 3 + 1) % TrafficPaint.Palette.Length]);
                    for (int lod = 0; lod < 3; lod++)
                    {
                        tc.SetLod(lod);
                        cam.transform.position = new Vector3(-5.2f, 2.0f, 6.0f); cam.transform.LookAt(new Vector3(0f, 0.6f, 0f));
                        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                        var req = new RenderPipeline.StandardRequest { destination = rt };
                        for (int pass = 0; pass < 2; pass++) { if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; } }
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        sheet.ReadPixels(new Rect(0, 0, w, h), lod * w, (ids.Count - 1 - i) * h);
                        RenderTexture.active = prev; rt.Release(); Object.DestroyImmediate(rt);
                    }
                    Object.DestroyImmediate(car);
                }
                File.WriteAllBytes("Logs/stills_lods35.png", sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
                EditorSceneManager.ClosePreviewScene(scene);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError("[RealDrive] LodSheetBatch failed: " + e); EditorApplication.Exit(1); }
        }

        static string PathOf(string kind, string id) => kind == "player" ? $"Assets/_Project/Prefabs/PlayerCars/{id}.prefab" : $"Assets/_Project/Prefabs/Traffic/{id}.prefab";

        static void Render(string name, string[] tok)
        {
            ShaderUtil.allowAsyncCompilation = false;
            var items = new List<string>(); for (int i = 1; i < tok.Length; i++) items.Add(tok[i]);
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var lightGo = new GameObject("Sun"); var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.3f;
                lightGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f); SceneManager.MoveGameObjectToScene(lightGo, scene);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = new Vector3(3, 1, 3);
                floor.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Map/PLACEHOLDER_Asphalt.mat");
                SceneManager.MoveGameObjectToScene(floor, scene);
                var camGo = new GameObject("Cam"); var cam = camGo.AddComponent<Camera>();
                cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.9f); cam.fieldOfView = 35f; cam.nearClipPlane = 0.1f;
                SceneManager.MoveGameObjectToScene(camGo, scene);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.6f, 0.62f, 0.66f);

                const int w = 400, h = 260;
                var sheet = new Texture2D(w * 4, h * items.Count, TextureFormat.RGB24, false);
                for (int warm = 0; warm < 2; warm++) { var rt0 = new RenderTexture(64, 64, 24); cam.transform.position = new Vector3(-6f, 2f, -7f); cam.transform.LookAt(Vector3.zero); var rq = new RenderPipeline.StandardRequest { destination = rt0 }; if (RenderPipeline.SupportsRenderRequest(cam, rq)) RenderPipeline.SubmitRenderRequest(cam, rq); rt0.Release(); }
                Vector3[] pos = { new Vector3(7.5f, 0.9f, 0f), new Vector3(0f, 1.0f, -7.0f), new Vector3(0f, 1.1f, 7.0f), new Vector3(-3.4f, 1.9f, 1.6f) };
                Vector3[] look = { new Vector3(0f, 0.55f, 0f), new Vector3(0f, 0.6f, 0f), new Vector3(0f, 0.6f, 0f), new Vector3(0f, 0.95f, -0.1f) };
                for (int i = 0; i < items.Count; i++)
                {
                    var kv = items[i].Split(':');
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf(kv[0], kv[1]));
                    if (prefab == null) { Debug.LogWarning("no prefab " + items[i]); continue; }
                    var car = Object.Instantiate(prefab); car.SetActive(true); SceneManager.MoveGameObjectToScene(car, scene);
                    var tc = car.GetComponent<TrafficCar>(); if (tc != null) tc.SetLod(0);
                    for (int view = 0; view < 4; view++)
                    {
                        cam.transform.position = pos[view]; cam.transform.LookAt(look[view]);
                        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                        var req = new RenderPipeline.StandardRequest { destination = rt };
                        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                        var prev = RenderTexture.active; RenderTexture.active = rt;
                        sheet.ReadPixels(new Rect(0, 0, w, h), view * w, (items.Count - 1 - i) * h);
                        RenderTexture.active = prev; rt.Release(); Object.DestroyImmediate(rt);
                    }
                    Object.DestroyImmediate(car);
                }
                File.WriteAllBytes($"Logs/stills_{name}.png", sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); ShaderUtil.allowAsyncCompilation = true; }
        }

        static void Count(IEnumerable<Renderer> rs, out int tris, out int draws)
        {
            tris = 0; draws = 0;
            foreach (var r in rs)
            {
                if (r == null || !r.enabled) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh;
                for (int s = 0; s < m.subMeshCount; s++) tris += (int)(m.GetIndexCount(s) / 3);
                draws += Mathf.Max(1, r.sharedMaterials.Length);
            }
        }

        static void Stats()
        {
            var sb = new StringBuilder("TRAFFIC (triangles / draw calls per LOD):\ncar               LOD0 tris  draws | LOD1 tris draws | LOD2 tris draws\n");
            long near12 = 0, far8 = 0; int n = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                var car = Object.Instantiate(prefab); var tc = car.GetComponent<TrafficCar>();
                try
                {
                    var rs = car.GetComponentsInChildren<Renderer>(true);
                    tc.SetLod(0); Count(rs, out int t0, out int d0);
                    tc.SetLod(1); Count(rs, out int t1, out int d1);
                    tc.SetLod(2); Count(rs, out int t2, out int d2);
                    sb.AppendLine($"{prefab.name,-17} {t0,8} {d0,6} | {t1,8} {d1,5} | {t2,8} {d2,5}");
                    near12 += d0; far8 += d2; n++;
                }
                finally { Object.DestroyImmediate(car); }
            }
            if (n > 0) sb.AppendLine($"average draws: LOD0 {near12 / (float)n:0.0}, LOD2 {far8 / (float)n:0.0}; scene estimate with 20 cars (12 full + 8 far) = {12 * near12 / (float)n + 8 * far8 / (float)n:0} draws for the cars");
            sb.AppendLine("\nPLAYER (triangles / draw calls, all renderers):\n");
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/PlayerCars" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                Count(prefab.GetComponentsInChildren<Renderer>(true), out int t, out int d);
                var info = prefab.GetComponent<RealDrive.Vehicles.PlayerCarInfo>();
                sb.AppendLine($"{prefab.name,-17} {(info != null ? info.triangles : t),8} tris {(info != null ? info.drawCalls : d),4} draws");
            }
            File.WriteAllText("Logs/car_lod_stats.txt", sb.ToString());
        }
    }
}
