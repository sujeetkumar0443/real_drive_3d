using System.IO;
using RealDrive.Crowd;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_45 Part C/E stills: a crowd of 12 at 6, 15 and 30 m, and walking filmstrips of one man and one woman (side and three-quarter view).
    /// Batch (needs a graphics device): -executeMethod RealDrive.EditorTools.Prompt45PedStills.RunBatch ; RD_WALK=tag is added to the walk file names.</summary>
    public static class Prompt45PedStills
    {
        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] Prompt45PedStills failed: " + e); EditorApplication.Exit(1); }
        }

        static void Run()
        {
            Directory.CreateDirectory("Logs");
            string tag = System.Environment.GetEnvironmentVariable("RD_WALK"); if (!string.IsNullOrEmpty(tag)) tag = "_" + tag;
            var paths = WalkDiagnostic.LoadPaths();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.64f, 0.68f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.shadows = LightShadows.None; sun.transform.rotation = Quaternion.Euler(35f, 25f, 0f);
            var cam = new GameObject("Cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.78f, 0.82f, 0.86f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 80f;
            var pipe = GraphicsSettings.currentRenderPipeline; var scaleProp = pipe != null ? pipe.GetType().GetProperty("renderScale") : null;
            object oldScale = scaleProp?.GetValue(pipe); scaleProp?.SetValue(pipe, 1f);
            ShaderUtil.allowAsyncCompilation = false;

            // ---- the crowd: men and women in turn, three loose rows, seen as on a 1600 x 720 phone (60 degree camera) ----
            var people = new GameObject[12];
            for (int i = 0; i < people.Length; i++)
            {
                int model = i % 2 == 0 ? 10 + i / 2 : i / 2;
                people[i] = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(model)));
            }
            const int W = 1600, H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.fieldOfView = 40f; cam.targetTexture = rt;
            foreach (int dist in new[] { 6, 15, 30 })
            {
                for (int i = 0; i < people.Length; i++)
                {
                    int row = i % 3, col = i / 3;
                    var p = people[i].GetComponent<CrowdPerson>();
                    people[i].transform.SetPositionAndRotation(new Vector3((col - 1.5f) * 1.35f + (row - 1) * 0.42f, 0f, dist + row * 1.3f), Quaternion.Euler(0f, 180f + (i % 3 - 1) * 25f, 0f));
                    p.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    p.Body.sharedMesh = (Mesh)new SerializedObject(p).FindProperty(dist <= 15 ? "mesh0" : "mesh1").objectReferenceValue;
                    p.Body.forceMatrixRecalculationPerRender = true;
                    p.Animator.Play("Walk", 0, 0.12f + 0.08f * i); p.Animator.Update(0.01f);
                }
                cam.transform.SetPositionAndRotation(new Vector3(0f, 1.5f, -0.6f), Quaternion.Euler(Mathf.Atan2(0.6f, dist + 1.9f) * Mathf.Rad2Deg, 0f, 0f));
                cam.Render(); cam.Render(); cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes($"Logs/ped45_crowd_{dist}m.png", tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            }
            cam.targetTexture = null; rt.Release();
            foreach (var p in people) Object.DestroyImmediate(p);

            // ---- walking filmstrips: the WalkDiagnostic strip, one man and one woman ----
            cam.orthographic = true; cam.orthographicSize = 1.02f;
            int chain = WalkDiagnostic.LongestStraight(paths, out float s0);
            paths.PointAt(chain, s0, out Vector2 origin, out Vector2 tan, out _);
            var fwd = new Vector3(tan.x, 0f, tan.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
            var dark = new Material(Shader.Find("Universal Render Pipeline/Unlit")); var light = new Material(dark);
            light.SetColor("_BaseColor", new Color(0.45f, 0.45f, 0.47f)); dark.SetColor("_BaseColor", new Color(0.2f, 0.2f, 0.22f));
            for (int i = -10; i < 30; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
                q.transform.SetPositionAndRotation(new Vector3(origin.x, paths.walkY - 0.02f, origin.y) + fwd * (i * 0.25f), Quaternion.LookRotation(fwd));
                q.transform.localScale = new Vector3(3f, 0.04f, 0.25f);
                q.GetComponent<MeshRenderer>().sharedMaterial = (i & 1) == 0 ? light : dark;
            }
            foreach (int model in new[] { 0, 10 })
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(model)));
                string who = model < 10 ? "man" : "woman";
                var person = go.GetComponent<CrowdPerson>();
                WalkDiagnostic.Strip(cam, person, paths, chain, s0, 0, true, 1.3f, fwd, right, $"Logs/ped45_walk_{who}{tag}.png");
                WalkDiagnostic.Strip(cam, person, paths, chain, s0, 0, true, 1.3f, fwd, (fwd + right).normalized, $"Logs/ped45_walk_{who}_34{tag}.png");
                Object.DestroyImmediate(go);
            }
            scaleProp?.SetValue(pipe, oldScale);
        }
    }
}
