using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.UI;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_79: applies the urban original parts and takes Logs/p79_urban_*.png. Batch with graphics: -executeMethod RealDrive.EditorTools.Prompt79Stills.Batch</summary>
    public static class Prompt79Stills
    {
        const int W = 800, H = 500;
        static Camera _cam; static Light _sun;

        public static void Batch()
        {
            int code = 0;
            try { UrbanOriginalParts.Run(); Pictures(); } catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static void Pictures()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var oldPipeline = QualitySettings.renderPipeline;
            var mobile = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _cam = new GameObject("Cam").AddComponent<Camera>(); _cam.clearFlags = CameraClearFlags.SolidColor; _cam.nearClipPlane = 0.05f;
            _sun = new GameObject("Sun").AddComponent<Light>(); _sun.type = LightType.Directional; _sun.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 6f;
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.22f, 0.22f, 0.23f)); gm.SetFloat("_Smoothness", 0.05f);
            ground.GetComponent<Renderer>().sharedMaterial = gm;

            Sheet("warmup", true, 0, 0, 0, 0, 0); File.Delete("Logs/p79_urban_warmup.png");
            Sheet("off", false, 0, 0, 0, 0, 0);
            Sheet("head", true, 2, 1, 0, 0, 0);     // headlights: tail lamps dim
            Sheet("brake", true, 0, 2, 0, 0, 0);
            Sheet("reverse", true, 0, 0, 2, 0, 0);
            Sheet("left", true, 0, 0, 0, 2, 0);
            Sheet("right", true, 0, 0, 0, 0, 2);
            Interior();
            Garage();
            QualitySettings.renderPipeline = oldPipeline;
        }

        static void Light(bool dusk)
        {
            _sun.intensity = dusk ? 0.25f : 1.2f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = dusk ? new Color(0.18f, 0.2f, 0.26f) : new Color(0.55f, 0.57f, 0.62f);
            _cam.backgroundColor = dusk ? new Color(0.05f, 0.07f, 0.12f) : new Color(0.5f, 0.62f, 0.75f);
        }

        static GameObject Car() => UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerCarBuilder.OutDir}/urban.prefab"));

        static Color32[] Shoot(Vector3 pos, Vector3 look, float fov, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            _cam.fieldOfView = fov; _cam.transform.position = pos; _cam.transform.LookAt(look);
            _cam.targetTexture = rt; _cam.Render(); _cam.targetTexture = null;
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32(); UnityEngine.Object.DestroyImmediate(tex);
            return px;
        }

        static void Write(string name, List<Color32[]> tiles)
        {
            int rows = (tiles.Count + 1) / 2;
            var tex = new Texture2D(2 * W, rows * H, TextureFormat.RGB24, false);
            for (int i = 0; i < tiles.Count; i++) tex.SetPixels32(i % 2 * W, (rows - 1 - i / 2) * H, W, H, tiles[i]);
            File.WriteAllBytes($"Logs/p79_urban_{name}.png", tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
        }

        /// <summary>Front, rear, left side and right side.</summary>
        static void Sheet(string name, bool dusk, int head, int brake, int reverse, int left, int right)
        {
            Light(dusk);
            var car = Car();
            try
            {
                foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
                var v = car.GetComponent<VehicleLights>();
                v.Headlights.Set(head); foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
                v.BrakeLights.Set(brake); v.ReverseLights.Set(reverse); v.LeftIndicators.Set(left); v.RightIndicators.Set(right);
                var at = new Vector3(0f, 0.7f, 0f);
                float s = right > 0 ? 1f : -1f;
                Write(name, new List<Color32[]>
                {
                    Shoot(new Vector3(s * 2.2f, 1.3f, 5.6f), at, 30f, W, H), Shoot(new Vector3(s * 2.2f, 1.3f, -5.6f), at, 30f, W, H),
                    Shoot(new Vector3(0f, 1f, 6f), at, 24f, W, H), Shoot(new Vector3(0f, 1f, -6f), at, 24f, W, H),
                    Shoot(new Vector3(-7.5f, 1.4f, 0f), at, 34f, W, H), Shoot(new Vector3(7.5f, 1.4f, 0f), at, 34f, W, H),
                });
            }
            finally { UnityEngine.Object.DestroyImmediate(car); }
        }

        /// <summary>Through the glass from outside, and from the cockpit camera anchor (the camera's own field of view and near plane).</summary>
        static void Interior()
        {
            Light(false);
            var car = Car();
            try
            {
                var anchor = car.transform.Find("CameraAnchors/CameraAnchor_Cockpit");
                var tiles = new List<Color32[]>
                {
                    Shoot(new Vector3(-1.2f, 2.1f, 3.4f), new Vector3(0f, 1f, 0f), 30f, W, H), Shoot(new Vector3(-3.6f, 1.7f, -0.2f), new Vector3(0f, 0.95f, -0.2f), 30f, W, H),
                    Shoot(anchor.position, anchor.position + anchor.forward, 76f, W, H), Shoot(anchor.position, anchor.position + new Vector3(-0.35f, -0.35f, 1f), 76f, W, H),
                };
                Write("interior", tiles);
            }
            finally { UnityEngine.Object.DestroyImmediate(car); }
        }

        static void Garage()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Garage.unity", OpenSceneMode.Single);
            var viewer = UnityEngine.Object.FindAnyObjectByType<GarageCarViewer>();
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (canvas.isRootCanvas) UnityEngine.Object.DestroyImmediate(canvas.gameObject);
            _cam = viewer.viewCamera;
            var cars = RealDrive.Levels.CarCatalog.Load().cars;
            var urban = cars[0]; foreach (var c in cars) if (c.id == "urban") urban = c;
            viewer.Show(urban, false);
            var tiles = new List<Color32[]>();
            var pos = _cam.transform.position; var rot = _cam.transform.rotation; float fov = _cam.fieldOfView;
            foreach (float angle in new[] { 30f, 90f, 205f, 180f })
            {
                viewer.Rotator.Reset(angle); viewer.Apply();
                var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
                _cam.targetTexture = rt; _cam.Render(); _cam.Render(); _cam.targetTexture = null;
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                tiles.Add(tex.GetPixels32()); UnityEngine.Object.DestroyImmediate(tex);
            }
            Write("garage", tiles);
            viewer.Clear();
        }
    }
}
