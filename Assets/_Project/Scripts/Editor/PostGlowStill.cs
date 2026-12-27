using System.IO;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_43: a night still of a street sign beside a junction, before and after <see cref="PostGlowFix"/> (edit mode, no play). Batch: ...PostGlowStill.RunBatch (needs graphics).</summary>
    public static class PostGlowStill
    {
        public static void RunBatch()
        {
            ShaderUtil.allowAsyncCompilation = false;
            Shoot("Logs/signpost43_night_before.png");
            PostGlowFix.ApplyBatch();
            Shoot("Logs/signpost43_night.png");
        }

        static void Shoot(string path)
        {
            EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            var tod = Object.FindAnyObjectByType<TimeOfDaySystem>();
            var cam = Camera.main;
            tod.GetType().GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?.Invoke(tod, null);
            tod.SetHours(23f);
            Shader.SetGlobalFloat("_RDNight", 1f);
            var signals = GameObject.Find("SignalHeads").transform;

            // the street sign (a sign-face quad in a prop mesh) closest to a signalised junction
            Vector3 best = Vector3.zero, facing = Vector3.forward; float bestD = float.MaxValue;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (mesh == null || mr == null || !mesh.name.StartsWith("Props_")) continue;
                var verts = mesh.vertices; var normals = mesh.normals; var mats = mr.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mats[sub] == null || !mats[sub].name.EndsWith("Signs")) continue;
                    foreach (int i in mesh.GetTriangles(sub))
                    {
                        Vector3 w = mf.transform.TransformPoint(verts[i]);
                        if (w.y > 3.5f) continue;   // landmark signs sit higher
                        foreach (Transform j in signals)
                        foreach (Transform a in j)
                        {
                            float d = (a.position - w).sqrMagnitude;
                            if (d < bestD) { bestD = d; best = w; facing = mf.transform.TransformDirection(normals[i]); }
                        }
                    }
                }
            }
            cam.transform.position = new Vector3(best.x, 2.8f, best.z) + facing * 9f + Vector3.Cross(Vector3.up, facing) * 2f;
            cam.transform.LookAt(new Vector3(best.x, 1.8f, best.z));
            cam.fieldOfView = 55f;
            var lod = Object.FindAnyObjectByType<MapLodController>(); if (lod != null) lod.Apply();
            var instancer = Object.FindAnyObjectByType<PropInstancer>();
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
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
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
        }
    }
}
