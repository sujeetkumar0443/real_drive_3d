using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealDrive.Vehicles;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_80: one sheet per lamp state for all player cars, Logs/p80_all_*.png, and readable pages in Logs/p80/. Batch with graphics:
    /// -executeMethod RealDrive.EditorTools.Prompt80Stills.Batch</summary>
    public static class Prompt80Stills
    {
        const int W = 520, H = 320;
        static Camera _cam; static Light _sun; static TextMeshPro _label;

        public static void Batch()
        {
            int code = 0;
            try { Pictures(); } catch (Exception e) { Debug.LogException(e); code = 1; }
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
            _label = new GameObject("Label").AddComponent<TextMeshPro>();
            _label.fontSize = 1f; _label.color = Color.white; _label.alignment = TextAlignmentOptions.TopLeft; _label.rectTransform.sizeDelta = new Vector2(2f, 0.3f);

            var ids = PlayerCarBuilder.CatalogSpecs().Select(s => s.id).ToList();
            Sheet("warmup", ids.Take(2).ToList(), false, 0, 0, 0, 0); File.Delete("Logs/p80_all_warmup.png");
            Sheet("off", ids, false, 0, 0, 0, 0);
            Sheet("head", ids, true, 2, 1, 0, 0);
            Sheet("brake", ids, true, 0, 2, 0, 0);
            Sheet("reverse", ids, false, 0, 0, 2, 0);
            Sheet("indicator", ids, false, 0, 0, 0, 2);
            Sheet("interior", ids, false, 0, 0, 0, 0);
            QualitySettings.renderPipeline = oldPipeline;
        }

        static Color32[] Shoot(Vector3 pos, Vector3 look, float fov, string label)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            _cam.fieldOfView = fov; _cam.aspect = (float)W / H; _cam.transform.position = pos; _cam.transform.LookAt(look);
            _label.gameObject.SetActive(label != null);
            if (label != null)
            {
                float d = 1f, half = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * d, size = half / 0.27f;
                _label.transform.localScale = Vector3.one * size;
                _label.text = label; _label.transform.rotation = _cam.transform.rotation;
                _label.transform.position = pos + _cam.transform.forward * d + _cam.transform.up * (half * 0.96f - 0.15f * size) - _cam.transform.right * (half * W / H * 0.97f - size);
                _label.ForceMeshUpdate();
            }
            _cam.targetTexture = rt; _cam.Render(); _cam.targetTexture = null;
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32(); UnityEngine.Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>One cell per car (two views side by side), `cols` cells a row.</summary>
        static void Write(string path, List<Color32[][]> cells, int cols)
        {
            int rows = (cells.Count + cols - 1) / cols;
            var tex = new Texture2D(cols * W * 2, rows * H, TextureFormat.RGB24, false);
            tex.SetPixels32(new Color32[tex.width * tex.height]);
            for (int i = 0; i < cells.Count; i++)
                for (int k = 0; k < 2; k++) tex.SetPixels32(i % cols * W * 2 + k * W + 0, (rows - 1 - i / cols) * H, W, H, cells[i][k]);
            File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
        }

        static void Sheet(string name, List<string> ids, bool dusk, int head, int brake, int reverse, int indicator)
        {
            _sun.intensity = dusk ? 0.25f : 1.2f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = dusk ? new Color(0.18f, 0.2f, 0.26f) : new Color(0.55f, 0.57f, 0.62f);
            _cam.backgroundColor = dusk ? new Color(0.05f, 0.07f, 0.12f) : new Color(0.5f, 0.62f, 0.75f);
            var cells = new List<Color32[][]>();
            foreach (var id in ids)
            {
                var car = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerCarBuilder.OutDir}/{id}.prefab"));
                try
                {
                    var info = car.GetComponent<PlayerCarInfo>(); info.SetPaint(info.paintColour);
                    var v = car.GetComponent<VehicleLights>(); v.ApplyLook();
                    v.Headlights.Set(head); v.BrakeLights.Set(brake); v.ReverseLights.Set(reverse); v.LeftIndicators.Set(indicator); v.RightIndicators.Set(indicator);
                    foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
                    float len = info.length, hgt = info.height;
                    var at = new Vector3(0f, hgt * 0.42f, 0f);
                    if (name == "interior")
                    {
                        // through the windscreen from the front, and from just behind the driver's head
                        var eye = new Vector3(-0.3f, hgt * 0.92f, car.name.StartsWith("apex_gt") ? 0f : -0.3f);
                        var glass = car.transform.Find("Model/Glass"); if (glass != null) glass.gameObject.SetActive(false);
                        var paint = car.transform.Find("Model/Paint");
                        var through = Shoot(new Vector3(-1.6f, hgt + 1.3f, len * 0.5f + 1.6f), new Vector3(0f, hgt * 0.6f, 0f), 30f, id);
                        if (paint != null) paint.gameObject.SetActive(false);
                        var body = car.transform.Find("Model/Body"); if (body != null) body.gameObject.SetActive(false);
                        cells.Add(new[] { through, Shoot(eye, new Vector3(-0.2f, hgt * 0.45f, 0.75f), 70f, null) });
                    }
                    else
                        cells.Add(new[]
                        {
                            Shoot(at + new Vector3(-0.42f, 0.2f, 1f).normalized * (len * 1.02f), at, 34f, id),
                            Shoot(at + new Vector3(0.42f, 0.2f, -1f).normalized * (len * 1.02f), at, 34f, null),
                        });
                }
                finally { UnityEngine.Object.DestroyImmediate(car); }
            }
            Write($"Logs/p80_all_{name}.png", cells, 3);
            for (int i = 0; i < cells.Count; i += 12) Write($"Logs/p80/{name}_{i / 12 + 1}.png", cells.Skip(i).Take(12).ToList(), 2);
        }
    }
}
