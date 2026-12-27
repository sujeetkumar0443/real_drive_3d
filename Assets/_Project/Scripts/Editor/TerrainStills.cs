using System.Collections.Generic;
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
    /// Developer tool (PROMPT_33): opens World_Test WITHOUT saving, starts the sky system the way play mode would and renders the terrain stills
    /// (Logs/map33_*.png) at day light, no play mode. Batch: -executeMethod RealDrive.EditorTools.TerrainStills.RenderBatch (needs a graphics device, no -nographics).
    /// Instanced props (trees, lamps) are submitted by hand before each render; traffic and the player car are not part of these stills.
    /// </summary>
    public static class TerrainStills
    {
        struct Shot { public string name; public Vector3 pos, target; public float fov; public float hour; public int w, h; }

        static void Call(object o, string method)
        {
            var m = o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            m?.Invoke(o, null);
        }

        public static void RenderBatch()
        {
            try { Render(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] TerrainStills failed: " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Diagnostics/Render terrain stills (PROMPT_33)")]
        public static void Render()
        {
            Directory.CreateDirectory("Logs");
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
            try
            {
                var tod = Object.FindAnyObjectByType<TimeOfDaySystem>();
                var cloud = Object.FindAnyObjectByType<CloudLayer>();
                var cam = Camera.main;
                var instancer = Object.FindAnyObjectByType<PropInstancer>();
                var lod = Object.FindAnyObjectByType<MapLodController>();
                if (tod == null || cam == null) throw new System.Exception("TimeOfDaySystem or main camera missing");
                Call(tod, "Awake"); if (cloud != null) Call(cloud, "Awake");

                var shots = new List<Shot>
                {
                    new Shot { name = "overview", pos = new Vector3(20, 250, -690), target = new Vector3(20, 0, -300), fov = 70, hour = 12, w = 1920, h = 1080 },
                    new Shot { name = "overview_ne", pos = new Vector3(60, 230, 40), target = new Vector3(520, 0, 520), fov = 66, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "river_bridge", pos = new Vector3(-72, 9, -288), target = new Vector3(-120, 0, -339), fov = 62, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "river_pier", pos = new Vector3(-62, 3.5f, -352), target = new Vector3(-120, -2, -339), fov = 62, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "highway_bridge", pos = new Vector3(118, 5.5f, -392), target = new Vector3(200, 1, -402), fov = 64, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "highway_bridge_side", pos = new Vector3(150, 16, -330), target = new Vector3(190, -1, -400), fov = 64, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "ring_bridge", pos = new Vector3(-430, 14, -250), target = new Vector3(-391, 0, -313), fov = 66, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "mountains", pos = new Vector3(0, 14, 420), target = new Vector3(40, 70, 900), fov = 62, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "mountains_east", pos = new Vector3(420, 14, -40), target = new Vector3(900, 70, 120), fov = 62, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "lake", pos = new Vector3(372, 12, 372), target = new Vector3(470, -2, 480), fov = 66, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "coast", pos = new Vector3(-432, 9, -60), target = new Vector3(-540, -2, -60), fov = 66, hour = 12, w = 1600, h = 900 },
                    new Shot { name = "downtown", pos = new Vector3(-8, 14, 12), target = Vector3.zero, fov = 70, hour = 12, w = 1600, h = 900 },
                };
                var log = new System.Text.StringBuilder();
                foreach (var s in shots)
                {
                    tod.SetHours(s.hour);
                    if (cloud != null) Call(cloud, "LateUpdate");
                    cam.transform.position = s.pos;
                    if (s.name == "downtown") cam.transform.rotation = Quaternion.Euler(14, 22, 0); else cam.transform.LookAt(s.target);
                    cam.fieldOfView = s.fov;
                    if (lod != null) lod.Apply();
                    for (int pass = 0; pass < 2; pass++)
                    {
                        if (instancer != null) instancer.Draw(cam);
                        var tex = Shoot(cam, s.w, s.h);
                        if (pass == 1)
                        {
                            File.WriteAllBytes($"Logs/map33_{s.name}.png", tex.EncodeToPNG());
                            log.AppendLine($"{s.name}: instanced draws {(instancer != null ? instancer.LastDrawCalls : -1)}");
                        }
                        Object.DestroyImmediate(tex);
                    }
                }
                Debug.Log("[RealDrive] Terrain stills written to Logs/map33_*.png\n" + log);
            }
            finally { EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single); }
        }

        static Texture2D Shoot(Camera cam, int w, int h)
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
    }
}
