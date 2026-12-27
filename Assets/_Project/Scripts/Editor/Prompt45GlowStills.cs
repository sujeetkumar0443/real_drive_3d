using System.IO;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_45 part A: a bus stop and a highway barrier at night and by day (edit mode), before and after <see cref="PostGlowFix.ClearAllBatch"/>.
    /// Each still is two views side by side (left the bus stop, right the barriers). Batch: ...Prompt45GlowStills.RunBatch (needs graphics).
    /// </summary>
    public static class Prompt45GlowStills
    {
        public static void RunBatch()
        {
            ShaderUtil.allowAsyncCompilation = false;
            Shoot("Logs/glow45_night_before.png", 23f, 1f);
            PostGlowFix.ClearAllBatch();
            Shoot("Logs/glow45_night.png", 23f, 1f);
            Shoot("Logs/glow45_day.png", 12f, 0f);
        }

        static void Shoot(string path, float hour, float night)
        {
            EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            var tod = Object.FindAnyObjectByType<TimeOfDaySystem>();
            var cam = Camera.main;
            tod.GetType().GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?.Invoke(tod, null);
            tod.SetHours(hour);
            Shader.SetGlobalFloat("_RDNight", night);

            // the same layout the map was generated from
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath);
            var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(MapGeneratorTool.SettingsPath);
            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            var road = RoadGeometryBuilder.Build(net, cfg, geo);
            var layout = MapLayoutGenerator.Generate(net, cfg, road, net.seed);

            var stop = layout.busStops[0];
            var fwd = Quaternion.Euler(0f, stop.yaw, 0f) * Vector3.forward;
            var side = Vector3.Cross(Vector3.up, fwd);
            var left = Render(cam, stop.pos + fwd * 6.5f + side * 3.5f + Vector3.up * 2.4f, stop.pos + Vector3.up * 1.2f);

            var run = layout.barriers[0];
            var dir = new Vector3(run.b.x - run.a.x, 0f, run.b.y - run.a.y).normalized;
            var mid = new Vector3((run.a.x + run.b.x) * 0.5f, run.y, (run.a.y + run.b.y) * 0.5f);
            var across = Vector3.Cross(Vector3.up, dir);
            float toRoad = -RoadNetworkFactory.RingHalf - mid.z;
            if (Mathf.Sign(across.z) != Mathf.Sign(toRoad)) across = -across;   // stand on the road side
            var right = Render(cam, mid + across * 5f - dir * 8f + Vector3.up * 2.4f, mid + dir * 4f + Vector3.up * 0.5f);

            var tex = new Texture2D(left.width * 2, left.height, TextureFormat.RGB24, false);
            tex.SetPixels32(0, 0, left.width, left.height, left.GetPixels32());
            tex.SetPixels32(left.width, 0, right.width, right.height, right.GetPixels32());
            tex.Apply();
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(left); Object.DestroyImmediate(right);
        }

        static Texture2D Render(Camera cam, Vector3 from, Vector3 at)
        {
            cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = 55f;
            var lod = Object.FindAnyObjectByType<MapLodController>(); if (lod != null) lod.Apply();
            var instancer = Object.FindAnyObjectByType<PropInstancer>();
            var rt = new RenderTexture(960, 720, 24, RenderTextureFormat.ARGB32);
            for (int pass = 0; pass < 2; pass++)
            {
                if (instancer != null) instancer.Draw(cam);
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            rt.Release(); Object.DestroyImmediate(rt);
            return tex;
        }
    }
}
