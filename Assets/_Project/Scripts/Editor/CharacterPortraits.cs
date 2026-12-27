using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RealDrive.EditorTools
{
    /// <summary>Editor-only: bakes a 512 x 640 transparent bust portrait of every driver (idle pose, key + rim light) and builds the contact sheet. Nothing is left in a scene.</summary>
    public static class CharacterPortraits
    {
        public const int Rev = 7; const int W = 512, H = 640, SS = 2;   // rendered at 2x and averaged down for smooth edges

        [MenuItem("Real Drive/Characters/Bake Portraits")]
        public static void Bake()
        {
            Directory.CreateDirectory(CharacterLibraryBuilder.PortraitDir);
            var log = new StringBuilder();
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var key = NewLight("Key", scene, new Vector3(-1.4f, 0.9f, 2.0f), 1.25f, new Color(1f, 0.96f, 0.9f));       // front-right of the viewer
                var rim = NewLight("Rim", scene, new Vector3(1.6f, 0.7f, -1.6f), 1.1f, new Color(0.75f, 0.88f, 1f));     // behind, viewer's left
                var camGo = new GameObject("Cam"); var cam = camGo.AddComponent<Camera>(); SceneManager.MoveGameObjectToScene(camGo, scene);
                cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0); cam.fieldOfView = 16f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 20f; cam.allowHDR = false;
                var prevAmbientMode = RenderSettings.ambientMode; var prevAmbient = RenderSettings.ambientLight;
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.46f, 0.48f, 0.54f);

                foreach (var g in new[] { Gender.Male, Gender.Female })
                    for (int i = 0; i < CharacterLibrary.LooksPerGender; i++)
                    {
                        string fbx = CharacterLibraryBuilder.FbxPath(g, i);
                        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                        var go = Object.Instantiate(model); SceneManager.MoveGameObjectToScene(go, scene);
                        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        string clipName = Pose(go, fbx);
                        var b = Bounds(go);
                        float stature = b.size.y, headTop = b.max.y;
                        bool fem = g == Gender.Female;   // the female models have a smaller head: tighter frame, and the bounds top sits above the hair
                        float viewH = stature * (fem ? 0.30f : 0.38f);
                        float dist = (viewH * 0.5f) / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                        var centre = new Vector3(b.center.x, headTop + (fem ? 0.05f : 0.05f) - viewH * 0.5f, 0f);
                        camGo.transform.position = centre + new Vector3(0, 0, dist); camGo.transform.rotation = Quaternion.Euler(0, 180, 0);
                        key.transform.position = centre + new Vector3(-1.4f, 0.9f, 2.0f); key.transform.rotation = Quaternion.LookRotation(centre - key.transform.position);
                        rim.transform.position = centre + new Vector3(1.6f, 0.7f, -1.6f); rim.transform.rotation = Quaternion.LookRotation(centre - rim.transform.position);

                        var tex = Render(cam);
                        string path = CharacterLibraryBuilder.PortraitPath(g, i);
                        File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                        Object.DestroyImmediate(go);
                        log.AppendLine($"{path} clip={clipName} stature={stature:F2} headTop={headTop:F2}");
                    }
                RenderSettings.ambientMode = prevAmbientMode; RenderSettings.ambientLight = prevAmbient;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); ShaderUtil.allowAsyncCompilation = true; }

            AssetDatabase.Refresh();
            foreach (var g in new[] { Gender.Male, Gender.Female })
                for (int i = 0; i < CharacterLibrary.LooksPerGender; i++)
                {
                    string path = CharacterLibraryBuilder.PortraitPath(g, i);
                    var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                    ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.mipmapEnabled = false; ti.alphaIsTransparency = true;
                    ti.maxTextureSize = 512; ti.textureCompression = TextureImporterCompression.Compressed; ti.npotScale = TextureImporterNPOTScale.None; ti.filterMode = FilterMode.Bilinear;
                    var android = ti.GetPlatformTextureSettings("Android"); android.overridden = true; android.maxTextureSize = 512; android.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(android);
                    ti.SaveAndReimport();
                }
            CharacterLibraryBuilder.LinkPortraits();
            File.WriteAllText("Logs/characters_bake.txt", log.ToString());
        }

        static Light NewLight(string name, Scene scene, Vector3 pos, float intensity, Color c)
        {
            var go = new GameObject(name); var l = go.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = intensity; l.color = c; l.shadows = LightShadows.None;
            SceneManager.MoveGameObjectToScene(go, scene); return l;
        }

        /// <summary>Idle pose: samples the Idle clip of the FBX (first frame). Falls back to the bind pose.</summary>
        static string Pose(GameObject go, string fbx)
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
            var idle = clips.FirstOrDefault(c => c.name.IndexOf("idle", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (idle != null) { idle.SampleAnimation(go, 0.3f); return idle.name; }
            return "none(" + string.Join(",", clips.Select(c => c.name)) + ")";
        }

        static Bounds Bounds(GameObject go)
        {
            Bounds? b = null;
            var verts = new System.Collections.Generic.List<Vector3>();
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = new Mesh(); r.BakeMesh(m, true);   // posed vertices at world scale, relative to the renderer's transform (rotation not applied)
                m.GetVertices(verts);
                foreach (var v in verts)
                {
                    var w = r.transform.position + r.transform.rotation * v;
                    if (b == null) b = new Bounds(w, Vector3.zero); else { var t = b.Value; t.Encapsulate(w); b = t; }
                }
                Object.DestroyImmediate(m);
            }
            return b ?? new Bounds(Vector3.up, Vector3.one);
        }

        static Texture2D Render(Camera cam)
        {
            var rt = new RenderTexture(W * SS, H * SS, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var big = new Texture2D(W * SS, H * SS, TextureFormat.RGBA32, false); big.ReadPixels(new Rect(0, 0, W * SS, H * SS), 0, 0); big.Apply();
            RenderTexture.active = prev; rt.Release(); Object.DestroyImmediate(rt);
            var src = big.GetPixels32(); var dst = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float r = 0, g = 0, bl = 0, a = 0;   // premultiplied average so transparent pixels do not bleed black
                    for (int dy = 0; dy < SS; dy++) for (int dx = 0; dx < SS; dx++) { var p = src[(y * SS + dy) * W * SS + x * SS + dx]; float pa = p.a / 255f; r += p.r * pa; g += p.g * pa; bl += p.b * pa; a += pa; }
                    if (a > 0f) dst[y * W + x] = new Color32((byte)(r / a), (byte)(g / a), (byte)(bl / a), (byte)(a / (SS * SS) * 255f)); else dst[y * W + x] = new Color32(0, 0, 0, 0);
                }
            Object.DestroyImmediate(big);
            for (int y = 0; y < H; y++)   // soft fade at the bottom and the sides, so the bust does not end in a hard line on the card
                for (int x = 0; x < W; x++)
                {
                    float fy = Mathf.SmoothStep(0f, 1f, y / (H * 0.18f)), fx = Mathf.SmoothStep(0f, 1f, Mathf.Min(x, W - 1 - x) / (W * 0.05f));
                    var c = dst[y * W + x]; c.a = (byte)(c.a * fy * fx); dst[y * W + x] = c;
                }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false); tex.SetPixels32(dst); tex.Apply();
            return tex;
        }

        [MenuItem("Real Drive/Characters/Contact Sheet")]
        public static void ContactSheet()
        {
            const int cw = 256, ch = 320, cols = 5, rows = 4;
            var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGB24, false);
            var bg = new Color32(14, 26, 52, 255); var fill = new Color32[sheet.width * sheet.height]; for (int i = 0; i < fill.Length; i++) fill[i] = bg; sheet.SetPixels32(fill);
            int n = 0;
            foreach (var g in new[] { Gender.Male, Gender.Female })
                for (int i = 0; i < CharacterLibrary.LooksPerGender; i++, n++)
                {
                    var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(CharacterLibraryBuilder.PortraitPath(g, i)));
                    int cx = (n % cols) * cw, cy = (rows - 1 - n / cols) * ch;
                    for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++)
                    {
                        var p = t.GetPixelBilinear((x + 0.5f) / cw, (y + 0.5f) / ch); var d = (Color)bg;
                        sheet.SetPixel(cx + x, cy + y, Color.Lerp(d, new Color(p.r, p.g, p.b, 1f), p.a));
                    }
                    Object.DestroyImmediate(t);
                }
            sheet.Apply(); File.WriteAllBytes("Logs/characters_sheet.png", sheet.EncodeToPNG()); Object.DestroyImmediate(sheet);
        }
    }
}
