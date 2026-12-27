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
    /// PROMPT_41 contact sheets at real screen sizes (60 degree field of view on a 720 line screen): every tile shows the car 120, 80, 60, 45, 30 and 20 pixels high.
    /// Threshold: one car, rows full / LOD1 / far (Logs/carlod41_{prefix}threshold.png). All: five cars per sheet, rows LOD1 / far from the front quarter and LOD1 / far from the rear quarter
    /// (Logs/carlod41_sheet_N.png). Batch (graphics): -executeMethod RealDrive.EditorTools.CarLodSheet41.RunBatch ; RD_LOD41_PREFIX=before_ writes the threshold sheet only.
    /// </summary>
    public static class CarLodSheet41
    {
        static readonly int[] Heights = { 120, 80, 60, 45, 30, 20 };
        const int TileH = 160, PerSheet = 5, Screen = 720;
        const float Fov = 60f, Pitch = 8f;

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CarLodSheet41 failed: " + e); EditorApplication.Exit(1); }
        }

        static int TileW(int px) => px * 4 + 40;

        static void Run()
        {
            string prefix = System.Environment.GetEnvironmentVariable("RD_LOD41_PREFIX") ?? "";
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(45f, 35f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.6f);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.35f, 0.42f, 0.36f); cam.nearClipPlane = 0.2f;

            var paths = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir })) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(System.StringComparer.Ordinal);

            int sheetW = 0; foreach (var h in Heights) sheetW += TileW(h);

            void Car(string path, int colour, Texture2D sheet, int firstRow, int[] lods, float[] yaws)
            {
                var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                var m = go.GetComponent<TrafficCarModel>();
                var block = new MaterialPropertyBlock(); block.SetColor("_BaseColor", TrafficPaint.Palette[colour]);
                if (m.paint != null) m.paint.SetPropertyBlock(block);
                m.lod1.sharedMaterial = m.lodPaint[colour]; m.lod2.sharedMaterial = m.lodPaint[colour];
                var all = go.GetComponentsInChildren<Renderer>(true);
                int row = firstRow;
                foreach (var yaw in yaws)
                    foreach (var lod in lods)
                    {
                        foreach (var r in all) r.enabled = lod == 0 ? r != m.lod1 && r != m.lod2 : r == (lod == 1 ? m.lod1 : m.lod2);
                        int x = 0;
                        foreach (var px in Heights)
                        {
                            int w = TileW(px);
                            var rt = new RenderTexture(w, TileH, 24, RenderTextureFormat.ARGB32);
                            cam.targetTexture = rt;
                            float focal = Screen * 0.5f / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
                            cam.fieldOfView = 2f * Mathf.Atan(TileH * 0.5f / focal) * Mathf.Rad2Deg;
                            var rot = Quaternion.Euler(Pitch, yaw, 0f);
                            var target = new Vector3(0f, m.height * 0.5f, 0f);
                            cam.transform.SetPositionAndRotation(target - rot * Vector3.forward * (m.height * focal / px), rot);
                            cam.Render();
                            var tile = new Texture2D(w, TileH, TextureFormat.RGB24, false);
                            RenderTexture.active = rt; tile.ReadPixels(new Rect(0, 0, w, TileH), 0, 0); tile.Apply(); RenderTexture.active = null;
                            sheet.SetPixels32(x, sheet.height - (row + 1) * TileH, w, TileH, tile.GetPixels32());
                            cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tile);
                            x += w;
                        }
                        row++;
                    }
                var line = new Color32[sheet.width * 3]; for (int k = 0; k < line.Length; k++) line[k] = new Color32(255, 255, 255, 255);
                sheet.SetPixels32(0, sheet.height - row * TileH, sheet.width, 3, line);
                Object.DestroyImmediate(go);
            }

            Texture2D New(int rows) { var t = new Texture2D(sheetW, TileH * rows, TextureFormat.RGB24, false); t.SetPixels32(new Color32[t.width * t.height]); return t; }
            void Write(Texture2D t, string name) { t.Apply(); File.WriteAllBytes("Logs/" + name, t.EncodeToPNG()); Object.DestroyImmediate(t); }

            var one = paths.Find(p => p.EndsWith("/carter_sedan.prefab")) ?? paths[0];
            var th = New(3); Car(one, 4, th, 0, new[] { 0, 1, 2 }, new[] { 220f }); Write(th, $"carlod41_{prefix}threshold.png");
            if (prefix.Length > 0) return;

            var index = new StringBuilder("columns: car 120, 80, 60, 45, 30, 20 px high on a 1280x720 screen; rows per car: LOD1 front, far front, LOD1 rear, far rear\n");
            Texture2D sheet = null;
            for (int i = 0; i < paths.Count; i++)
            {
                int slot = i % PerSheet, rows = Mathf.Min(PerSheet, paths.Count - (i - slot)) * 4;
                if (slot == 0) sheet = New(rows);
                int colour = i % TrafficPaint.Palette.Length;
                var tm = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]).GetComponent<TrafficCarModel>();
                index.AppendLine($"sheet {i / PerSheet + 1} car {slot + 1}: {Path.GetFileNameWithoutExtension(paths[i])} (colour {colour}); LOD1/far {tm.lod1Triangles}/{tm.lod2Triangles}");
                Car(paths[i], colour, sheet, slot * 4, new[] { 1, 2 }, new[] { 220f, 35f });
                if (slot == PerSheet - 1 || i == paths.Count - 1) Write(sheet, $"carlod41_sheet_{i / PerSheet + 1}.png");
            }
            File.WriteAllText("Logs/carlod41_sheets.txt", index.ToString());
        }
    }
}
