using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RealDrive.Gameplay;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_56: the light of World_MegaCity: its own TimeOfDayProfile (World_Test keeps the shared one), the baked lamp map, the glowing lamp heads, the headlight beam, the dithered fade of props and trees, and the view distance.
    /// Runs at the end of MegaCityBuilder.Build and alone with -executeMethod RealDrive.EditorTools.MegaCityNight.InstallBatch. Report: Logs/p56_install.txt.
    /// </summary>
    public static class MegaCityNight
    {
        public const string ProfilePath = "Assets/_Project/Data/World/TimeOfDayProfile_MegaCity.asset", SharedProfile = "Assets/_Project/Data/World/TimeOfDayProfile.asset", LampMapPath = "Assets/_Project/Art/Generated/MegaCity/LampMap.png",
            GlowMeshPath = "Assets/_Project/Art/Generated/MegaCity/LampGlow.asset", GlowMaterialPath = "Assets/_Project/Materials/MegaCity/LampGlow.mat", GlowName = "LampGlow";
        /// <summary>Everything of the city stays in view: with the thin fog a tower that vanished at 1000 m would be seen vanishing.</summary>
        public const float FarClip = 3200f, PoolRadius = 17f, RaisedGround = 1.5f;
        public const int MapPixels = 2048; public const float MapMetres = 2048f;

        /// <summary>Places where the automatic driver touched a post or a lane was too close to one: what stands there goes into the report.</summary>
        static readonly Vector3[] WatchedCorners = { new Vector3(-795.8f, 0f, 393.4f), new Vector3(-644.9f, 0f, -462.6f), new Vector3(-1044.9f, 0f, -56.5f), new Vector3(-859.1f, 0f, 134f) };

        /// <summary>Only looks: the watched corners and the stills of Logs/p55_shots.txt, nothing is saved.</summary>
        public static void LookBatch() { EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); File.WriteAllLines("Logs/p56_look.txt", WatchedCorners.Select(p => $"({p.x:0.0}, {p.z:0.0}): {MegaCityRoads.SolidsNear(p, 5f)}")); File.AppendAllText("Logs/p56_look.txt", Probe(new Vector3(-864.7f, 0f, 128.7f)) + Probe(new Vector3(-642.7f, 0f, -462.3f))); EditorApplication.Exit(0); }

        /// <summary>Text map of the ground heights (every 0.5 m, first hit from 3 m) and of everything a car body could touch round a point.</summary>
        static string Probe(Vector3 c)
        {
            var t = new System.Text.StringBuilder($"PROBE ({c.x:0.0}, {c.z:0.0}), heights in cm, rows from +z to -z, columns from -x to +x, step 0.5 m\n");
            for (float z = 4f; z >= -4f; z -= 0.5f) { for (float x = -4f; x <= 4f; x += 0.5f) t.Append(Physics.Raycast(c + new Vector3(x, 3f, z), Vector3.down, out var h, 8f, ~0, QueryTriggerInteraction.Ignore) ? $"{h.point.y * 100f,5:0}" : "    -"); t.AppendLine(); }
            foreach (float y in new[] { 0.2f, 0.5f, 1.2f }) foreach (var o in Physics.OverlapSphere(c + Vector3.up * y, 0.35f, ~0, QueryTriggerInteraction.Collide)) t.AppendLine($"  at height {y}: {o.name} layer {LayerMask.LayerToName(o.gameObject.layer)} trigger {o.isTrigger}, bounds {o.bounds.min:0.0} to {o.bounds.max:0.0}");
            for (int k = 0; k < 24; k++) { float a = k * Mathf.PI / 12f; foreach (float y in new[] { 0.35f, 1.2f }) if (Physics.Raycast(c + new Vector3(Mathf.Sin(a) * 3f, y, Mathf.Cos(a) * 3f), new Vector3(-Mathf.Sin(a), 0f, -Mathf.Cos(a)), out var h, 3f, ~0, QueryTriggerInteraction.Ignore)) t.AppendLine($"  from {k * 15} deg, height {y}: {h.collider.name} at {h.point:0.00} normal {h.normal:0.0}"); }
            return t.ToString();
        }

        public static void InstallBatch()
        {
            try
            {
                var log = new StringBuilder(); var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
                Install(log); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); File.WriteAllText("Logs/p56_install.txt", log.ToString());
                if (File.Exists(MegaCityStills.ShotFile)) MegaCityStills.Render();
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] Mega city night failed: " + e); File.WriteAllText("Logs/p56_install.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        /// <summary>The HUD prefab, the lanes with everything that hangs on them, and the light, in one start of Unity; the stills of Logs/p55_shots.txt at the end.</summary>
        public static void AllBatch()
        {
            try
            {
                var log = new StringBuilder(); GameplayHudBuilder.BatchUpdatePrefab(); MegaCityRoads.BuildAssets(log); var scene = EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); MegaCityRoads.Verify(log);
                Lamps(scene); Install(log); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); File.WriteAllText("Logs/p56_install.txt", log.ToString());
                MegaCitySystems.RunAll(); EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] Mega city night failed: " + e); File.WriteAllText("Logs/p56_install.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        public static void Install(StringBuilder log)
        {
            var root = UnityEngine.Object.FindAnyObjectByType<MapRoot>(); var tod = UnityEngine.Object.FindAnyObjectByType<TimeOfDaySystem>(); var lod = UnityEngine.Object.FindAnyObjectByType<CityLod>(); var cam = Camera.main; var sys = lod.gameObject;
            var profile = Profile(); var so = new SerializedObject(tod); so.FindProperty("profile").objectReferenceValue = profile; so.ApplyModifiedPropertiesWithoutUndo();
            cam.farClipPlane = FarClip;
            ProbeHorizon(profile, cam, (Material)so.FindProperty("skyMaterial").objectReferenceValue, log);
            FadeMaterials(lod, log); lod.Configure(lod.Cells, MegaCityBuilder.Distances, 75f); EditorUtility.SetDirty(lod);

            var lamps = root.LampHeads.ToArray(); var ground = lamps.Select(GroundUnder).ToArray(); Vector2 min = (MegaCityBuilder.RectMin + MegaCityBuilder.RectMax) * 0.5f - Vector2.one * MapMetres * 0.5f;
            var map = BakeMap(lamps, ground, min); var glow = Glow(root.transform, lamps);
            var night = sys.GetComponent<CityNightLighting>(); if (night == null) night = sys.AddComponent<CityNightLighting>(); night.Configure(map, min, MapMetres, glow); EditorUtility.SetDirty(night);
            if (sys.GetComponent<PlayerHeadlightBeam>() == null) sys.AddComponent<PlayerHeadlightBeam>();
            log.AppendLine($"lamps {lamps.Length}, on raised ground {ground.Count(y => y > RaisedGround)}: {string.Join(" ", lamps.Zip(ground, (l, y) => (l, y)).Where(p => p.y > 0.6f).Select(p => $"({p.l.x:0},{p.l.z:0}) ground {p.y:0.0} head {p.l.y:0.0};"))}; head above ground {lamps.Zip(ground, (l, y) => l.y - y).Min():0.0}..{lamps.Zip(ground, (l, y) => l.y - y).Max():0.0} m");
            foreach (var g in lod.Cells.GroupBy(c => c.layer)) log.AppendLine($"  {g.Key}: {g.Count()} cells, x {g.Min(c => c.min.x):0}..{g.Max(c => c.max.x):0}, y {g.Min(c => c.min.y):0}..{g.Max(c => c.max.y):0}, z {g.Min(c => c.min.z):0}..{g.Max(c => c.max.z):0}");
            foreach (var p in WatchedCorners) log.AppendLine($"SOLIDS near ({p.x:0.0}, {p.z:0.0}): {MegaCityRoads.SolidsNear(p, 5f)}");
        }

        // ---------------------------------------------------------------- the look of the hours
        static TimeOfDayProfile Profile()
        {
            var p = AssetDatabase.LoadAssetAtPath<TimeOfDayProfile>(ProfilePath);
            if (p == null) { AssetDatabase.CopyAsset(SharedProfile, ProfilePath); p = AssetDatabase.LoadAssetAtPath<TimeOfDayProfile>(ProfilePath); }
            p.fogFollowsSky = true;
            p.day.fogDensity = 0.00055f; p.sunset.fogDensity = 0.0008f; p.night.fogDensity = 0.0008f;
            p.night.ambientSky = new Color(0.40f, 0.46f, 0.62f); p.night.ambientEquator = new Color(0.30f, 0.35f, 0.50f); p.night.ambientGround = new Color(0.16f, 0.18f, 0.26f);
            p.sunset.ambientSky = new Color(0.50f, 0.46f, 0.56f); p.sunset.ambientEquator = new Color(0.52f, 0.41f, 0.38f); p.sunset.ambientGround = new Color(0.24f, 0.20f, 0.20f);   // the sun is gone before the moon is up: the sky carries this hour
            p.moonColor = new Color(0.66f, 0.76f, 1f); p.moonIntensity = 0.5f; p.night.exposure = 0.026f; p.nightSkyTint = new Color(0.55f, 0.78f, 1.45f);
            EditorUtility.SetDirty(p); return p;
        }

        /// <summary>Mean colour of the three sky pictures 1 to 7 degrees above the horizon, all round, drawn with the game's sky shader (so rotation, format and colour space are the real ones).</summary>
        static void ProbeHorizon(TimeOfDayProfile p, Camera main, Material sky, StringBuilder log)
        {
            var old = RenderSettings.skybox; var m = new Material(sky); RenderSettings.skybox = m; var go = new GameObject("Probe"); var cam = go.AddComponent<Camera>(); cam.cullingMask = 0; cam.clearFlags = CameraClearFlags.Skybox; cam.fieldOfView = 6f; cam.aspect = 5f; cam.farClipPlane = 1000f;
            var rt = new RenderTexture(160, 32, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var tex = new Texture2D(160, 32, TextureFormat.RGB24, false); var result = new Color[3];
            float[] exposure = { 0.5f, 0.25f, 0.05f };   // low enough that nothing clips
            for (int k = 0; k < 3; k++)
            {
                m.SetVector("_Weights", new Vector4(k == 0 ? 1 : 0, k == 1 ? 1 : 0, k == 2 ? 1 : 0, 0)); m.SetFloat("_Exposure", exposure[k]); Vector3 sum = Vector3.zero; int n = 0;
                for (int a = 0; a < 12; a++)
                {
                    go.transform.rotation = Quaternion.Euler(-4f, a * 30f, 0f); for (int twice = 0; twice < 2; twice++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                    var was = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 160, 32), 0, 0); RenderTexture.active = was;
                    foreach (var c in tex.GetPixels()) { var l = c.linear; sum += new Vector3(l.r, l.g, l.b); n++; }
                }
                sum /= n * exposure[k]; result[k] = new Color(sum.x, sum.y, sum.z, 1f); log.AppendLine($"sky {k} at the horizon (linear, before exposure): {sum:0.000}");
            }
            p.dayHorizon = result[0]; p.sunsetHorizon = result[1]; p.nightHorizon = result[2]; EditorUtility.SetDirty(p);
            RenderSettings.skybox = old; UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(m); rt.Release(); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
        }

        // ---------------------------------------------------------------- lamps
        /// <summary>The lamp positions again from the pack's scene (PROMPT_55 had put them on top of the pole instead of the end of the arm).</summary>
        static void Lamps(UnityEngine.SceneManagement.Scene game)
        {
            var day = MegaCityBuilder.OpenDay(OpenSceneMode.Additive); var heads = MegaCityBuilder.Collect(day).Where(i => i.model.StartsWith("Street_Light")).Select(MegaCityBuilder.LampHead).ToArray(); EditorSceneManager.CloseScene(day.scene, true); EditorSceneManager.SetActiveScene(game);
            var so = new SerializedObject(UnityEngine.Object.FindAnyObjectByType<MapRoot>()); var list = so.FindProperty("lampHeads"); list.arraySize = heads.Length; for (int i = 0; i < heads.Length; i++) list.GetArrayElementAtIndex(i).vector3Value = heads[i]; so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Height of the ground or road deck under a lamp head.</summary>
        public static float GroundUnder(Vector3 head)
        {
            float best = 0f, bd = float.MaxValue;
            foreach (var h in Physics.RaycastAll(head + Vector3.down * 0.6f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore)) if (h.normal.y > 0.7f && h.distance > 2f && h.distance < bd) { bd = h.distance; best = h.point.y; }
            return best;
        }

        /// <summary>Light of one lamp on the ground at distance d: a round pool without an edge.</summary>
        public static float Pool(float d) { float x = Mathf.Clamp01(1f - d * d / (PoolRadius * PoolRadius)); return x * x; }

        static Texture2D BakeMap(Vector3[] lamps, float[] ground, Vector2 min)
        {
            var light = new Vector2[MapPixels * MapPixels]; float step = MapMetres / MapPixels; int reach = Mathf.CeilToInt(PoolRadius / step) + 1;
            for (int i = 0; i < lamps.Length; i++)
            {
                int cx = Mathf.FloorToInt((lamps[i].x - min.x) / step), cz = Mathf.FloorToInt((lamps[i].z - min.y) / step); bool raised = ground[i] > RaisedGround;
                for (int z = Mathf.Max(1, cz - reach); z <= Mathf.Min(MapPixels - 2, cz + reach); z++)
                    for (int x = Mathf.Max(1, cx - reach); x <= Mathf.Min(MapPixels - 2, cx + reach); x++)
                    {
                        float v = Pool(Vector2.Distance(new Vector2(min.x + (x + 0.5f) * step, min.y + (z + 0.5f) * step), new Vector2(lamps[i].x, lamps[i].z))); ref var l = ref light[z * MapPixels + x];
                        if (raised) l.y = 1f - (1f - l.y) * (1f - v); else l.x = 1f - (1f - l.x) * (1f - v);   // two lamps side by side add up softly
                    }
            }
            var tex = new Texture2D(MapPixels, MapPixels, TextureFormat.RGB24, false, true); tex.SetPixels(light.Select(l => new Color(l.x, l.y, 0f)).ToArray()); File.WriteAllBytes(LampMapPath, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(LampMapPath, ImportAssetOptions.ForceUpdate); var ti = (TextureImporter)AssetImporter.GetAtPath(LampMapPath);
            ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.isReadable = false; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear; ti.maxTextureSize = MapPixels; ti.alphaSource = TextureImporterAlphaSource.None; ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = MapPixels, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 100 }); ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(LampMapPath);
        }

        static Renderer Glow(Transform root, Vector3[] lamps)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var size = new List<Vector2>(); var t = new List<int>(); var c = new List<Color>(); var n = new List<Vector3>();
            foreach (var l in lamps) { int b = v.Count; foreach (var q in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) }) { v.Add(l + Vector3.up * 0.05f); uv.Add(q); size.Add(new Vector2(1.15f, 0f)); c.Add(Color.white); n.Add(Vector3.up); } t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(GlowMeshPath); if (mesh == null) { mesh = new Mesh { name = GlowName }; AssetDatabase.CreateAsset(mesh, GlowMeshPath); }
            mesh.Clear(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, size); mesh.SetColors(c); mesh.SetTriangles(t, 0); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterialPath); if (mat == null) { mat = new Material(Shader.Find("RealDrive/Glow")); AssetDatabase.CreateAsset(mat, GlowMaterialPath); }
            mat.SetColor("_BaseColor", new Color(1f, 0.84f, 0.58f)); mat.SetFloat("_DayStrength", 0f); mat.SetFloat("_NightStrength", 2.2f); mat.SetFloat("_Forward", 0.35f); mat.SetFloat("_OneSided", 0f); EditorUtility.SetDirty(mat);
            var old = root.Find(GlowName); if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(GlowName); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; return r;
        }

        // ---------------------------------------------------------------- props that fade instead of popping
        /// <summary>Opaque prop materials get a copy with the alpha-clip shader (never clipped by its texture, back faces hidden as before), because only that shader can fade. Buildings and roads keep the cheaper opaque one.</summary>
        static void FadeMaterials(CityLod lod, StringBuilder log)
        {
            var sh = Shader.Find("RealDrive/CityCutout"); int n = 0;
            foreach (var g in lod.Cells.Where(c => (c.layer == CityLayer.Prop || c.layer == CityLayer.Tree) && c.renderer != null).GroupBy(c => c.renderer.sharedMaterial))
            {
                if (g.Key.shader == sh) continue; string path = $"{MegaCityMaterials.Dir}/{g.Key.name}_Fade.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m == null) { m = new Material(g.Key); AssetDatabase.CreateAsset(m, path); }
                m.CopyPropertiesFromMaterial(g.Key); m.shader = sh; m.SetFloat("_Cutoff", -1f); m.SetFloat("_Cull", (float)CullMode.Back); m.renderQueue = 2455;   // PROMPT_58: before the two-sided cards, so the cull state changes once
                EditorUtility.SetDirty(m); n++;
                foreach (var c in g) { c.renderer.sharedMaterial = m; EditorUtility.SetDirty(c.renderer); }
            }
            log.AppendLine($"prop materials with a fading copy: {n}");
        }
    }
}
