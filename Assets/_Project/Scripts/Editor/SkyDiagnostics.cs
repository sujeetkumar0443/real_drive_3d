using System.IO;
using System.Reflection;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Developer diagnostic: opens World_Test (without saving), starts the sky system the way play mode would, puts the
    /// PlayerCar prefab at the spawn point, renders the main camera at several times of day and writes PNGs to Logs/.
    /// Menu: Real Drive/Diagnostics/Capture World_Test sky. Also runs if Temp/rd_capture_sky.flag exists.
    /// </summary>
    public static class SkyDiagnostics
    {
        const string Flag = "Temp/rd_capture_sky.flag";

        [InitializeOnLoadMethod]
        static void AutoRun()
        {
            if (!File.Exists(Flag)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag)) return;
                File.Delete(Flag);
                Capture();
            };
        }

        static void Call(object o, string method)
        {
            var m = o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            m?.Invoke(o, null);
        }

        static Texture2D Render(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            rt.Release(); Object.DestroyImmediate(rt);
            return tex;
        }

        [MenuItem("Real Drive/Diagnostics/Capture World_Test sky")]
        public static void Capture()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
            try
            {
                var tod = Object.FindAnyObjectByType<TimeOfDaySystem>();
                var cloud = Object.FindAnyObjectByType<CloudLayer>();
                var cam = Camera.main;
                if (tod == null || cam == null) { Debug.LogError("[RealDrive] Diagnostics: TimeOfDaySystem or main camera missing."); return; }

                Call(tod, "Awake");
                if (cloud != null) Call(cloud, "Awake");

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/PlayerCar.prefab");
                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                car.transform.position = new Vector3(0f, 0.3f, 0f);
                cam.transform.position = new Vector3(0f, 3.2f, -8f);
                cam.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
                cam.fieldOfView = 60f;

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"[RealDrive] Sky diagnostics. camera far {cam.farClipPlane}, clear {cam.clearFlags}, ground material shader/colour below.");
                var ground = GameObject.Find("PLACEHOLDER_Ground");
                if (ground != null)
                {
                    var gm = ground.GetComponent<Renderer>().sharedMaterial;
                    sb.AppendLine($"  ground: {gm.shader.name}, base {gm.GetColor("_BaseColor")}, smoothness {(gm.HasProperty("_Smoothness") ? gm.GetFloat("_Smoothness") : -1f)}");
                }

                foreach (var (name, hours) in new[] { ("noon", 12f), ("sunset", 18f), ("night", 0f), ("dawn", 6f) })
                {
                    tod.SetHours(hours);
                    if (cloud != null) Call(cloud, "LateUpdate");
                    Render(cam, 960, 540); // warm-up frame: the first render after a change can miss objects
                    sb.AppendLine($"  {name}: fog {RenderSettings.fog} {RenderSettings.fogMode} density {RenderSettings.fogDensity:0.0000} colour {RenderSettings.fogColor}, " +
                                  $"ambient sky {RenderSettings.ambientSkyColor} eq {RenderSettings.ambientEquatorColor}, sun {tod.Environment.SunIntensity:0.00} " +
                                  $"reflection {RenderSettings.reflectionIntensity:0.00}");
                    var tex = Render(cam, 960, 540);
                    sb.AppendLine($"    pixel ground(480,60)={tex.GetPixel(480, 60)} sky(480,500)={tex.GetPixel(480, 500)} centre(480,270)={tex.GetPixel(480, 270)}");
                    File.WriteAllBytes($"Logs/diag_{name}.png", tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                }
                Debug.Log(sb.ToString());
            }
            finally
            {
                // Discard everything this diagnostic created/changed in the scene.
                EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
            }
        }
    }
}
