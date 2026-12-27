using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Traffic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_39 contact sheets Logs/carlod39_sheet_N.png: six car models per sheet; per model three rows (full LOD0, LOD1, far), twelve columns
    /// (front, side, rear, above at 5 m, then at 15 m, then at 40 m). Batch (graphics): -executeMethod RealDrive.EditorTools.CarLodSheet.RunBatch
    /// </summary>
    public static class CarLodSheet
    {
        const int W = 220, H = 160, PerSheet = 6;

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CarLodSheet failed: " + e); EditorApplication.Exit(1); }
        }

        static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(45f, 35f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.6f);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.35f, 0.42f, 0.36f); cam.fieldOfView = 40f; cam.nearClipPlane = 0.2f;
            var rt = new RenderTexture(W, H, 24); cam.targetTexture = rt;
            var tile = new Texture2D(W, H, TextureFormat.RGB24, false);

            var paths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir })) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(System.StringComparer.Ordinal);
            var index = new StringBuilder();
            Texture2D sheet = null;
            var views = new[] { new Vector3(0f, 8f, 0f), new Vector3(0f, 8f, 90f), new Vector3(0f, 8f, 180f), new Vector3(0f, 65f, 35f) };   // -, pitch, yaw
            var distances = new[] { 5f, 15f, 40f };
            for (int i = 0; i < paths.Count; i++)
            {
                int slot = i % PerSheet;
                if (slot == 0) { sheet = new Texture2D(W * 12, H * 3 * PerSheet, TextureFormat.RGB24, false); sheet.SetPixels32(new Color32[sheet.width * sheet.height]); }
                var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]));
                var m = go.GetComponent<TrafficCarModel>();
                int colour = i % TrafficPaint.Palette.Length;
                index.AppendLine($"sheet {i / PerSheet + 1} rows {slot * 3 + 1}-{slot * 3 + 3}: {go.name} (colour {colour}); LOD0/LOD1/far {m.triangles}/{m.lod1Triangles}/{m.lod2Triangles}");
                var block = new MaterialPropertyBlock(); block.SetColor("_BaseColor", TrafficPaint.Palette[colour]);
                if (m.paint != null) m.paint.SetPropertyBlock(block);
                m.lod1.sharedMaterial = m.lodPaint[colour]; m.lod2.sharedMaterial = m.lodPaint[colour];
                var all = go.GetComponentsInChildren<Renderer>(true);
                for (int lod = 0; lod < 3; lod++)
                {
                    foreach (var r in all) r.enabled = lod == 0 ? r != m.lod1 && r != m.lod2 : r == (lod == 1 ? m.lod1 : m.lod2);
                    for (int d = 0; d < 3; d++)
                        for (int v = 0; v < 4; v++)
                        {
                            var rot = Quaternion.Euler(views[v].y, views[v].z + 180f, 0f);
                            var target = new Vector3(0f, 0.65f, 0f);
                            float dist = distances[d] + (d == 0 ? (v == 1 ? 2.2f : 1.2f) : 0f);
                            cam.transform.SetPositionAndRotation(target - rot * Vector3.forward * dist, rot);
                            cam.Render();
                            RenderTexture.active = rt; tile.ReadPixels(new Rect(0, 0, W, H), 0, 0); tile.Apply(); RenderTexture.active = null;
                            var px = tile.GetPixels32();
                            sheet.SetPixels32((d * 4 + v) * W, sheet.height - (slot * 3 + lod + 1) * H, W, H, px);
                        }
                }
                // model separator
                var line = new Color32[sheet.width * 3]; for (int k = 0; k < line.Length; k++) line[k] = new Color32(255, 255, 255, 255);
                sheet.SetPixels32(0, sheet.height - (slot * 3 + 3) * H, sheet.width, 3, line);
                Object.DestroyImmediate(go);
                if (slot == PerSheet - 1 || i == paths.Count - 1) { File.WriteAllBytes($"Logs/carlod39_sheet_{i / PerSheet + 1}.png", sheet.EncodeToPNG()); Object.DestroyImmediate(sheet); }
            }
            File.WriteAllText("Logs/carlod39_sheets.txt", index.ToString());
        }
    }
}
