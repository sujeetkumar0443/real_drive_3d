using System;
using System.IO;
using RealDrive.Gameplay;
using RealDrive.UI;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_64: several steps in one Unity start. RD_P64_STEPS = any of model,hud,map,seats (comma separated).</summary>
    public static class Prompt64Stills
    {
        public static void Batch()
        {
            try
            {
                var steps = (Environment.GetEnvironmentVariable("RD_P64_STEPS") ?? "model,hud,map").Split(','); var watch = System.Diagnostics.Stopwatch.StartNew(); var log = new System.Text.StringBuilder();
                foreach (var step in steps) { if (step == "model") MapBoxModelBuilder.Build(); else if (step == "hud") GameplayHudBuilder.BatchUpdatePrefab(); else if (step == "map") MapPreview(); else if (step == "bake") PassengerSeatFitter.Bake(); else if (step == "seats") { PassengerSeatFitter.Stills(); } log.AppendLine($"{step} done at {watch.Elapsed.TotalSeconds:0} s"); }
                File.WriteAllText("Logs/p64_steps.txt", log.ToString()); EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] " + e); File.WriteAllText("Logs/p64_steps.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        /// <summary>Logs/p64_mapsheet.png: the map alone at known places, large.</summary>
        static void MapPreview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); var model = AssetDatabase.LoadAssetAtPath<MapBoxModel>("Assets/_Project/Resources/MapBoxModel_MegaCity.asset"); foreach (var m in model.pieces) { var g = new GameObject(m.name); g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = model.material; }
            const int W = 672, H = 480; var rt = new RenderTexture(W, H, 24); var cam = new GameObject("cam").AddComponent<Camera>(); cam.fieldOfView = MapBoxMath.Fov; cam.nearClipPlane = 50f; cam.farClipPlane = 420f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color32(86, 128, 68, 255); cam.targetTexture = rt; cam.aspect = 1.4f;
            var poses = new[] { new Vector3(-245, -396, 90), new Vector3(-40, 60, 0), new Vector3(-846, 280, 0), new Vector3(-650, -200, 180), new Vector3(150, -300, 60), new Vector3(-1100, -420, 200), new Vector3(-338, 440, 20), new Vector3(300, -100, 0), new Vector3(-950, -80, 300) }; var sheet = new Texture2D(W * 3, H * 3, TextureFormat.RGB24, false);
            for (int i = 0; i < poses.Length; i++)
            {
                var car = new Vector3(poses[i].x, 0f, poses[i].y); var turn = Quaternion.Euler(0f, poses[i].z, 0f); cam.transform.SetPositionAndRotation(car + turn * new Vector3(0f, MapBoxMath.CameraHeight, -MapBoxMath.CameraBack), turn * Quaternion.Euler(MapBoxMath.Pitch, 0f, 0f)); Shader.SetGlobalFloat("_MapNight", i == 8 ? 1f : 0f); cam.Render(); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), i % 3 * W, (2 - i / 3) * H); RenderTexture.active = null;
            }
            sheet.Apply(); File.WriteAllBytes("Logs/p64_mapsheet.png", sheet.EncodeToPNG());
        }
    }
}