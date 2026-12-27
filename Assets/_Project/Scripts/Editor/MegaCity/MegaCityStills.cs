using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_55 developer stills of World_MegaCity in edit mode. Poses come from Logs/p55_shots.txt, one per line: name|x,y,z|target x,y,z|fov|hour|width|height|options (all = no distance culling, nofog, lanes = draw the lanes).
    /// Writes Logs/&lt;name&gt;.png; the scene is not saved. Batch: -executeMethod RealDrive.EditorTools.MegaCityStills.RenderBatch</summary>
    public static class MegaCityStills
    {
        public const string ShotFile = "Logs/p55_shots.txt";
        public static void RenderBatch() { try { Render(); EditorApplication.Exit(0); } catch (Exception e) { Debug.LogError("[RealDrive] stills failed: " + e); EditorApplication.Exit(1); } }
        static void Call(object o, string m) => o.GetType().GetMethod(m, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)?.Invoke(o, null);
        static Vector3 V(string s) { var p = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return new Vector3(p[0], p[1], p[2]); }

        public static void Render()
        {
            var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single);
            var tod = UnityEngine.Object.FindAnyObjectByType<TimeOfDaySystem>(); var cloud = UnityEngine.Object.FindAnyObjectByType<CloudLayer>(); var cam = Camera.main; var lod = UnityEngine.Object.FindAnyObjectByType<CityLod>();
            var light = UnityEngine.Object.FindAnyObjectByType<StreetLightingController>();
            Call(tod, "Awake"); if (cloud != null) Call(cloud, "Awake"); if (light != null) Call(light, "Awake");
            var night = UnityEngine.Object.FindAnyObjectByType<CityNightLighting>(); if (night != null) night.Apply();
            float far = cam.farClipPlane; bool fog = RenderSettings.fog; GameObject lanes = null;
            foreach (var line in File.ReadAllLines(ShotFile))
            {
                var f = line.Split('|'); if (f.Length < 7 || line.StartsWith("#")) continue; string opt = f.Length > 7 ? f[7] : ""; float hour = float.Parse(f[4], CultureInfo.InvariantCulture);
                cam.transform.position = V(f[1]); cam.transform.LookAt(V(f[2])); cam.fieldOfView = float.Parse(f[3], CultureInfo.InvariantCulture);
                bool all = opt.Contains("all"); cam.farClipPlane = all ? 4000f : far; tod.SetHours(hour); RenderSettings.fog = fog && !opt.Contains("nofog"); if (cloud != null) { foreach (var r in cloud.GetComponentsInChildren<Renderer>(true)) r.enabled = !all; Call(cloud, "LateUpdate"); }
                if (all) foreach (var c in lod.Cells) c.renderer.enabled = !c.shadowOnly; else lod.Apply(cam.transform.position);
                if (light != null) light.Tick(1f, true); else Shader.SetGlobalFloat("_RDNight", tod.Darkness01);
                if (night != null) night.RefreshGlow();
                if (opt.Contains("lanes")) lanes ??= DrawLanes(); if (lanes != null) lanes.SetActive(opt.Contains("lanes"));
                int w = int.Parse(f[5]), h = int.Parse(f[6]);
                Shoot(cam, w, h, null); Shoot(cam, w, h, $"Logs/{f[0]}.png");
            }
            EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single);
        }

        /// <summary>Lane centre lines as thin ribbons (green road lanes, orange connectors), for the still that checks that cars drive inside the painted lanes.</summary>
        static GameObject DrawLanes()
        {
            var root = new GameObject("LaneCheck"); var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); g.Prepare(); var sh = Shader.Find("Universal Render Pipeline/Unlit");
            var mats = new[] { new Material(sh) { color = Color.green }, new Material(sh) { color = new Color(1f, 0.5f, 0f) } };
            foreach (var l in g.lanes)
            {
                var go = new GameObject("l"); go.transform.SetParent(root.transform); var lr = go.AddComponent<LineRenderer>(); lr.sharedMaterial = mats[l.isConnector ? 1 : 0]; lr.widthMultiplier = 0.35f; lr.alignment = LineAlignment.TransformZ; go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                lr.positionCount = l.points.Length; for (int i = 0; i < l.points.Length; i++) lr.SetPosition(i, new Vector3(l.points[i].x, l.heights[i] + 0.12f, l.points[i].y));
            }
            return root;
        }

        public static void Shoot(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); var rq = new RenderPipeline.StandardRequest { destination = rt }; RenderPipeline.SubmitRenderRequest(cam, rq);
            if (path != null)
            {
                var prev = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); RenderTexture.active = prev;
                File.WriteAllBytes(path, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
            }
            rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
