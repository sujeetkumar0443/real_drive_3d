using System.IO;
using RealDrive.Crowd;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_38 stills outside play mode: the character sheet (all 20 crowd characters, front and back, LOD0 and LOD1). Batch (needs a graphics device): -executeMethod RealDrive.EditorTools.CrowdStills.SheetBatch</summary>
    public static class CrowdStills
    {
        public static void SheetBatch()
        {
            try { Sheet(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CrowdStills failed: " + e); File.WriteAllText("Logs/crowd_stills_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Diagnostics/Render crowd sheet (PROMPT_38)")]
        public static void Sheet()
        {
            Directory.CreateDirectory("Logs");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.64f, 0.68f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f); sun.shadows = LightShadows.None;
            var camGo = new GameObject("Cam"); var cam = camGo.AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.78f, 0.82f, 0.86f);
            cam.orthographic = true; cam.orthographicSize = 1.05f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 30f;
            var people = new CrowdPerson[CrowdRules.ModelCount];
            for (int i = 0; i < people.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(i));
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = new Vector3((i % 10 - 4.5f) * 1.1f, 0f, i < 10 ? 0f : 0f);
                people[i] = go.GetComponent<CrowdPerson>();
                people[i].Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                people[i].Animator.Play("Walk", 0, 0.12f + 0.03f * i);
            }
            var pipe = GraphicsSettings.currentRenderPipeline; var scaleProp = pipe != null ? pipe.GetType().GetProperty("renderScale") : null;
            object oldScale = scaleProp?.GetValue(pipe);
            scaleProp?.SetValue(pipe, 1f);
            var log = new System.Text.StringBuilder();
            log.AppendLine($"pipeline {(pipe != null ? pipe.name : "none")}, render scale {oldScale} -> 1 for the sheet");
            foreach (int lod in new[] { 0, 1 })
            {
                for (int i = 0; i < people.Length; i++) { var p = people[i]; p.gameObject.SetActive(true); p.Body.sharedMesh = (Mesh)new SerializedObject(p).FindProperty(lod == 0 ? "mesh0" : "mesh1").objectReferenceValue; p.Animator.Play("Walk", 0, 0.12f + 0.03f * i); p.Animator.Update(0.2f); }
                const int W = 2400, H = 420;
                var sheet = new Texture2D(W, H * 4, TextureFormat.RGB24, false);
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
                int row = 0;
                // the first render of a batch run comes out unlit (shader variants still loading): throw two away
                ShaderUtil.allowAsyncCompilation = false;
                cam.transform.SetPositionAndRotation(new Vector3(0f, 0.9f, -6f), Quaternion.identity); cam.targetTexture = rt; cam.Render(); cam.Render();
                foreach (bool back in new[] { false, true })
                    foreach (bool female in new[] { false, true })
                    {
                        for (int i = 0; i < people.Length; i++) people[i].gameObject.SetActive((i >= 10) == female);
                        // camera and sun stay put (the sun shines from the camera's side); the characters turn round for the back rows
                        cam.transform.SetPositionAndRotation(new Vector3(0f, 0.9f, -6f), Quaternion.identity);
                        sun.transform.rotation = Quaternion.Euler(30f, 20f, 0f);
                        foreach (var p in people) p.transform.rotation = Quaternion.Euler(0f, back ? 0f : 180f, 0f);
                        cam.orthographicSize = 1.05f; cam.targetTexture = rt; cam.Render();
                        RenderTexture.active = rt;
                        sheet.ReadPixels(new Rect(0, 0, W, H), 0, (3 - row) * H); sheet.Apply();
                        RenderTexture.active = null; row++;
                    }
                File.WriteAllBytes(lod == 0 ? "Logs/crowd38_sheet.png" : "Logs/crowd38_sheet_lod1.png", sheet.EncodeToPNG());
                log.AppendLine($"sheet lod{lod} written");
                Object.DestroyImmediate(sheet); cam.targetTexture = null; rt.Release();
            }
            // close-ups: four pages of five characters, rows = front, side, back (LOD0, about what a 3 m view shows)
            {
                const int CW = 420, CH = 800;
                var rt = new RenderTexture(CW, CH, 24, RenderTextureFormat.ARGB32);
                foreach (var p in people) { p.Body.sharedMesh = (Mesh)new SerializedObject(p).FindProperty("mesh0").objectReferenceValue; p.gameObject.SetActive(false); }
                for (int page = 0; page < 4; page++)
                {
                    var tex = new Texture2D(CW * 5, CH * 3, TextureFormat.RGB24, false);
                    for (int col = 0; col < 5; col++)
                    {
                        var p = people[page * 5 + col]; p.gameObject.SetActive(true);
                        p.Animator.Play("Walk", 0, 0.12f + 0.03f * (page * 5 + col)); p.Animator.Update(0.2f);
                        for (int view = 0; view < 3; view++)
                        {
                            p.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 180f - 90f * view, 0f));
                            cam.transform.SetPositionAndRotation(new Vector3(0f, 0.9f, -6f), Quaternion.identity); cam.orthographicSize = 0.98f; cam.targetTexture = rt; cam.Render();
                            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, CW, CH), col * CW, (2 - view) * CH); RenderTexture.active = null;
                        }
                        p.gameObject.SetActive(false);
                    }
                    tex.Apply(); File.WriteAllBytes($"Logs/crowd38_close_{page + 1}.png", tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                }
                cam.targetTexture = null; rt.Release();
            }
            scaleProp?.SetValue(pipe, oldScale);
            File.WriteAllText("Logs/crowd38_sheet.txt", log.ToString());
        }
    }
}
