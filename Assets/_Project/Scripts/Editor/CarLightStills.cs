using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealDrive.Traffic;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_48: contact sheets of the car lamps in an empty scene (Mobile pipeline asset).
    /// lights48_car_&lt;id&gt;.png: rows = headlights, braking, left, right, hazard; columns = front-side day, behind day, front-side night, behind night.
    /// lights48_all_*.png: every car with everything lit. lights48_far.png: traffic cars at LOD 1 / LOD 2 with the same lamps.
    /// Batch: -executeMethod RealDrive.EditorTools.CarLightStills.RunBatch  (env RD_LIGHT_CARS = ids for the per-car sheets)
    /// </summary>
    public static class CarLightStills
    {
        const int W = 480, H = 300;
        const string Detail = "carter_sedan,urban,enforcer,lightbody_pickup,nevada,patrol_73,canyon_rod,murphy_cruiser,strada_s,phoenix_retro,triello,cheetah,lasley_gt";

        static Camera _cam; static Light _sun; static RenderTexture _rt;

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] CarLightStills failed: " + e); EditorApplication.Exit(1); }
        }

        static void Run()
        {
            Directory.CreateDirectory("Logs");
            ShaderUtil.allowAsyncCompilation = false;
            var oldPipeline = QualitySettings.renderPipeline;
            var mobile = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _cam = new GameObject("Cam").AddComponent<Camera>(); _cam.clearFlags = CameraClearFlags.SolidColor; _cam.fieldOfView = 32f; _cam.nearClipPlane = 0.1f;
            _sun = new GameObject("Sun").AddComponent<Light>(); _sun.type = LightType.Directional; _sun.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 6f;
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.22f, 0.22f, 0.23f)); gm.SetFloat("_Smoothness", 0.05f);
            ground.GetComponent<Renderer>().sharedMaterial = gm;
            _rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };

            var ids = AssetDatabase.FindAssets("t:Prefab", new[] { TrafficLodBuilder.PlayerDir }).Select(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))).OrderBy(s => s, StringComparer.Ordinal).ToList();
            string env = Environment.GetEnvironmentVariable("RD_LIGHT_CARS");
            var detail = (string.IsNullOrEmpty(env) ? Detail : env).Split(',').Where(ids.Contains).ToList();

            // warm-up so the first tile is not drawn with uncompiled shaders
            Tile(ids[0], Views(true)[0], true, All());

            foreach (var id in detail)
            {
                var tiles = new List<Color32[]>();
                var states = new[]
                {
                    new LampState { head = true }, new LampState { brake = true }, new LampState { indicatorLeft = true },
                    new LampState { indicatorRight = true }, new LampState { indicatorLeft = true, indicatorRight = true },
                };
                foreach (var s in states)
                    foreach (bool night in new[] { false, true })
                    { var v = Views(s.indicatorRight && !s.indicatorLeft); tiles.Add(Tile(id, v[0], night, s)); tiles.Add(Tile(id, v[1], night, s)); }
                Sheet($"Logs/lights48_car_{id}.png", tiles, 4);
            }
            foreach (bool night in new[] { false, true })
                for (int page = 0; page * 11 < ids.Count; page++)
                {
                    var tiles = new List<Color32[]>();
                    foreach (var id in ids.Skip(page * 11).Take(11)) { var v = Views(false); tiles.Add(Tile(id, v[0], night, All())); tiles.Add(Tile(id, v[1], night, All())); }
                    Sheet($"Logs/lights48_all_{(night ? "night" : "day")}_{page + 1}.png", tiles, 4);
                }
            FarSheet(detail.Take(6).ToList());

            _rt.Release(); UnityEngine.Object.DestroyImmediate(_rt);
            QualitySettings.renderPipeline = oldPipeline;
            var b = CarLampBatcher.Current; if (b != null) UnityEngine.Object.DestroyImmediate(b.gameObject);
            Debug.Log("[RealDrive] Car light stills written.");
        }

        static LampState All() => new LampState { head = true, brake = true, reverse = true, indicatorLeft = true, indicatorRight = true };

        /// <summary>Front-side and behind, from the left (or from the right for the right indicator). Positions for a car of length 4.5 m.</summary>
        static (Vector3 pos, Vector3 look)[] Views(bool fromRight)
        {
            float s = fromRight ? 1f : -1f;
            return new[] { (new Vector3(s * 4.9f, 1.75f, 4.7f), new Vector3(0f, 0.65f, 0f)), (new Vector3(s * 2.75f, 1.85f, -6.2f), new Vector3(0f, 0.7f, 0f)) };
        }

        static void Night(bool night)
        {
            _sun.intensity = night ? 0.05f : 1.2f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = night ? new Color(0.07f, 0.08f, 0.12f) : new Color(0.55f, 0.57f, 0.62f);
            _cam.backgroundColor = night ? new Color(0.015f, 0.02f, 0.045f) : new Color(0.5f, 0.62f, 0.75f);
            Shader.SetGlobalFloat("_RDNight", night ? 1f : 0f);
        }

        static Color32[] Tile(string id, (Vector3 pos, Vector3 look) view, bool night, LampState state)
        {
            Night(night);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrafficLodBuilder.PlayerDir}/{id}.prefab");
            var car = UnityEngine.Object.Instantiate(prefab);
            try
            {
                foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
                var info = car.GetComponent<PlayerCarInfo>(); if (info != null) info.SendMessage("Awake", SendMessageOptions.DontRequireReceiver);
                var lights = car.GetComponent<VehicleLights>();
                lights.BrakeLights.emissionOn = CarLampLogic.LensBrake; lights.BrakeLights.emissionDim = CarLampLogic.LensTail;
                lights.Headlights.Set(state.head ? 2 : 0);
                lights.BrakeLights.Set(state.brake ? 2 : (state.head ? 1 : 0));
                var layout = CarLightCatalog.Find(id);
                CarLampBatcher.Instance.Add(layout, car.transform.localToWorldMatrix, state);
                return Shoot(view.pos, view.look);
            }
            finally { UnityEngine.Object.DestroyImmediate(car); }
        }

        static Color32[] Shoot(Vector3 pos, Vector3 look)
        {
            _cam.transform.position = pos; _cam.transform.LookAt(look);
            CarLampBatcher.Instance.Flush();
            _cam.targetTexture = _rt; _cam.Render(); _cam.targetTexture = null;
            var prev = RenderTexture.active; RenderTexture.active = _rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            var px = tex.GetPixels32(); UnityEngine.Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>Traffic prefabs shown with their LOD 1 and far mesh: the lamps do not depend on the car's renderers.</summary>
        static void FarSheet(List<string> ids)
        {
            var tiles = new List<Color32[]>();
            foreach (var id in ids)
                foreach (int lod in new[] { 1, 2 })
                    foreach (int view in new[] { 0, 1 })
                    {
                        Night(true);
                        var car = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{TrafficCarBuilder.PrefabDir}/{id}.prefab"));
                        try
                        {
                            var tc = car.GetComponent<TrafficCar>(); tc.Init(); tc.SetLod(lod); tc.SetShadows(false);
                            var v = Views(false)[view];
                            CarLampBatcher.Instance.Add(tc.Layout, car.transform.localToWorldMatrix, All(), v.pos, TrafficLamps.FarPull);
                            tiles.Add(Shoot(v.pos, v.look));
                        }
                        finally { UnityEngine.Object.DestroyImmediate(car); }
                    }
            Sheet("Logs/lights48_far.png", tiles, 4);
        }

        static void Sheet(string path, List<Color32[]> tiles, int columns)
        {
            int rows = (tiles.Count + columns - 1) / columns;
            var tex = new Texture2D(columns * W, rows * H, TextureFormat.RGB24, false);
            tex.SetPixels32(new Color32[columns * W * rows * H]);
            for (int i = 0; i < tiles.Count; i++) tex.SetPixels32(i % columns * W, (rows - 1 - i / columns) * H, W, H, tiles[i]);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
