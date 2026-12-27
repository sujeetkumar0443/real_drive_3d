using System.IO;
using RealDrive.Gameplay;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Phase 06 set-up (idempotent): sky HDRI import settings, procedural cloud texture (PLACEHOLDER), sky/cloud/bird
    /// materials, sun/moon direction probing, TimeOfDayProfile asset, World_Test sky objects and headlight tuning.
    /// Menu: Real Drive > Setup Phase 06 (Sky + Time Of Day). Also runs once if Temp/rd_build_phase06.flag exists.
    /// </summary>
    public static class Phase06Builder
    {
        const string Flag = "Temp/rd_build_phase06.flag";
        const string SkyDir = "Assets/_Project/Art/Sky";
        const string DayPath = SkyDir + "/kloofendal_48d_partly_cloudy_puresky_4k.exr";
        const string SunsetPath = SkyDir + "/qwantani_sunset_puresky_4k.exr";
        const string NightPath = SkyDir + "/qwantani_night_puresky_4k.exr";
        const string CloudTexPath = SkyDir + "/PLACEHOLDER_CloudNoise.png";
        const string MaterialDir = "Assets/_Project/Materials/Sky";
        const string ProfilePath = "Assets/_Project/Data/World/TimeOfDayProfile.asset";
        const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";
        const string PrefabPath = "Assets/_Project/Prefabs/PlayerCar.prefab";

        [InitializeOnLoadMethod]
        static void AutoRun()
        {
            if (!File.Exists(Flag)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag)) return;
                File.Delete(Flag);
                Run();
            };
        }

        [MenuItem("Real Drive/Setup Phase 06 (Sky + Time Of Day)")]
        public static void Run()
        {
            Directory.CreateDirectory(MaterialDir);
            Directory.CreateDirectory("Assets/_Project/Data/World");

            ConfigureHdri(DayPath); ConfigureHdri(SunsetPath); ConfigureHdri(NightPath);
            AssetDatabase.Refresh();
            var day = AssetDatabase.LoadAssetAtPath<Cubemap>(DayPath);
            var sunset = AssetDatabase.LoadAssetAtPath<Cubemap>(SunsetPath);
            var night = AssetDatabase.LoadAssetAtPath<Cubemap>(NightPath);
            if (day == null || sunset == null || night == null)
            {
                Debug.LogError("[RealDrive] Sky HDRIs did not import as cubemaps; check the importer settings of the three EXR files.");
                return;
            }

            var cloudTex = BuildCloudTexture();
            var skyMat = BuildSkyMaterial(day, sunset, night);
            var cloudMat = BuildMaterial("Clouds", "RealDrive/CloudLayer", m => m.SetTexture("_MainTex", cloudTex));
            var birdMat = BuildMaterial("PLACEHOLDER_Bird", "RealDrive/Bird", null);

            var profile = BuildProfile(day, sunset, night);
            BuildScene(profile, skyMat, cloudMat, birdMat, day);
            TuneHeadlights();
            AssetDatabase.SaveAssets();
            Debug.Log("[RealDrive] Phase 06 set up: sky import settings, materials, TimeOfDayProfile, World_Test sky/clouds/birds, headlights.");
        }

        // ---- HDRI import ----

        static void ConfigureHdri(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { Debug.LogError("[RealDrive] Missing sky texture " + path); return; }
            imp.textureShape = TextureImporterShape.TextureCube;
            imp.sRGBTexture = false;
            imp.mipmapEnabled = false;
            imp.isReadable = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.maxTextureSize = 2048; // editor / default cap

            // The 4K source is never shipped: Android gets a 1024 face cube (same angular resolution as the 4K
            // lat-long) in ASTC HDR. A 2048 face cube would be about 22 MB each.
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = 1024,
                format = TextureImporterFormat.ASTC_HDR_6x6, textureCompression = TextureImporterCompression.Compressed
            });
            imp.SaveAndReimport();
        }

        // ---- procedural cloud texture (PLACEHOLDER) ----

        static Texture2D BuildCloudTexture()
        {
            if (!File.Exists(CloudTexPath))
            {
                const int size = 512;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float n = 0f, amp = 0.5f, total = 0f;
                        int freq = 4;
                        for (int o = 0; o < 5; o++)
                        {
                            n += amp * TileNoise(u * freq, v * freq, freq, 17 + o * 31);
                            total += amp; amp *= 0.5f; freq *= 2;
                        }
                        byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(n / total) * 255f);
                        px[y * size + x] = new Color32(b, b, b, 255);
                    }
                tex.SetPixels32(px);
                File.WriteAllBytes(CloudTexPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(CloudTexPath);
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(CloudTexPath);
            imp.sRGBTexture = false;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 512;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(CloudTexPath);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        /// <summary>Value noise that tiles every `period` cells.</summary>
        static float TileNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int xa = ((x0 % period) + period) % period, xb = (xa + 1) % period;
            int ya = ((y0 % period) + period) % period, yb = (ya + 1) % period;
            float a = Mathf.Lerp(Hash(xa, ya, seed), Hash(xb, ya, seed), fx);
            float b = Mathf.Lerp(Hash(xa, yb, seed), Hash(xb, yb, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        // ---- materials ----

        static Material BuildMaterial(string name, string shaderName, System.Action<Material> setup)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.InvalidOperationException($"Shader '{shaderName}' not found (compile error?)");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            setup?.Invoke(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material BuildSkyMaterial(Cubemap day, Cubemap sunset, Cubemap night) =>
            BuildMaterial("SkyBlend", "RealDrive/SkyBlend", m =>
            {
                m.SetTexture("_DayTex", day); m.SetTexture("_SunsetTex", sunset); m.SetTexture("_NightTex", night);
                m.SetVector("_Weights", new Vector4(1, 0, 0, 0));
            });

        // ---- finding where the sun / moon is painted in each cubemap ----

        struct Peak { public Vector3 dir; public float luminance; public float azimuth, elevation; public bool verified; public float meanLuminance; public Color horizon; }

        static Peak FindBody(Cubemap cube)
        {
            var probeShader = Shader.Find("Hidden/RealDrive/SkyProbe");
            if (probeShader == null) throw new System.InvalidOperationException("SkyProbe shader missing.");
            var mat = new Material(probeShader);
            const int w = 512, h = 256;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            try
            {
                mat.SetTexture("_Cube", cube);
                Graphics.Blit(null, rt, mat, 0);
                RenderTexture.active = rt;
                var img = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
                img.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                var px = img.GetPixels();
                Object.DestroyImmediate(img);

                float max = 0f;
                for (int i = 0; i < px.Length; i++) max = Mathf.Max(max, Lum(px[i]));
                var sum = Vector3.zero;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float l = Lum(px[y * w + x]);
                        if (l < max * 0.6f) continue;
                        sum += PixelDir(x, y, w, h) * l;
                    }
                var peak = new Peak { luminance = max, dir = sum.sqrMagnitude > 1e-8f ? sum.normalized : Vector3.forward };

                // Orientation self-check: sampling the cube at the found direction must be brighter than at the
                // vertically mirrored one. If the read-back were flipped, use the mirrored direction instead.
                float atDir = SampleLum(mat, rt, peak.dir);
                var mirrored = new Vector3(peak.dir.x, -peak.dir.y, peak.dir.z);
                float atMirror = SampleLum(mat, rt, mirrored);
                peak.verified = true;
                bool flipDecision = false;
                if (atMirror > atDir * 1.05f) { peak.dir = mirrored; peak.verified = SampleLum(mat, rt, mirrored) >= atDir; flipDecision = true; }
                peak.azimuth = TimeOfDayMath.AzimuthOf(peak.dir);
                peak.elevation = TimeOfDayMath.ElevationOf(peak.dir);

                // Sky statistics over the upper hemisphere (flip-corrected): trimmed mean luminance (ignores the
                // sun/moon) and the average colour of a band just above the horizon (2..10 degrees).
                var lums = new System.Collections.Generic.List<float>(px.Length / 2);
                double sumW = 0, sumL = 0, bandW = 0; Vector3 band = Vector3.zero;
                for (int y = 0; y < h; y++)
                {
                    float lat = ((y + 0.5f) / h - 0.5f) * 180f;
                    if (flipDecision) lat = -lat;
                    if (lat <= 0f) continue;
                    float wgt = Mathf.Cos(lat * Mathf.Deg2Rad);
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[y * w + x];
                        float l = Lum(c);
                        if (l > max * 0.02f) continue;   // skip the bright body itself
                        sumW += wgt; sumL += wgt * l;
                        if (lat >= 1f && lat <= 5f) { band += new Vector3(c.r, c.g, c.b) * wgt; bandW += wgt; }
                    }
                }
                peak.meanLuminance = sumW > 0 ? (float)(sumL / sumW) : 0.01f;
                if (bandW > 0) { band /= (float)bandW; peak.horizon = new Color(band.x, band.y, band.z, 1f); } else peak.horizon = Color.gray;
                return peak;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(mat);
            }
        }

        static float SampleLum(Material mat, RenderTexture scratch, Vector3 dir)
        {
            var one = RenderTexture.GetTemporary(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            try
            {
                mat.SetVector("_Dir", new Vector4(dir.x, dir.y, dir.z, 0));
                Graphics.Blit(null, one, mat, 1);
                RenderTexture.active = one;
                var t = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                float l = Lum(t.GetPixel(0, 0));
                Object.DestroyImmediate(t);
                return l;
            }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(one); }
        }

        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        static Vector3 PixelDir(int x, int y, int w, int h)
        {
            float lon = (x + 0.5f) / w * Mathf.PI * 2f;
            float lat = ((y + 0.5f) / h - 0.5f) * Mathf.PI;
            return new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Cos(lon));
        }

        static Color FogFrom(Color horizon, float exposure)
        {
            var c = horizon * exposure;
            return new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
        }

        static TimeOfDayProfile BuildProfile(Cubemap day, Cubemap sunset, Cubemap night)
        {
            var profile = AssetDatabase.LoadAssetAtPath<TimeOfDayProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<TimeOfDayProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            var d = FindBody(day); var s = FindBody(sunset); var n = FindBody(night);
            profile.dayBody = d.dir; profile.sunsetBody = s.dir; profile.nightBody = n.dir;

            // Exposure and fog are derived from the HDRIs themselves so sky, fog and lighting agree:
            //  - day is the reference (exposure 1), sunset is brought to ~60 % of the day's mean brightness,
            //    night to a dark target (the night HDRI is far brighter than a real night otherwise).
            //  - fog colour = the colour of the sky just above the horizon, after exposure.
            profile.day.exposure = 1f;
            profile.sunset.exposure = Mathf.Clamp(d.meanLuminance * 0.6f / Mathf.Max(1e-4f, s.meanLuminance), 0.05f, 4f);
            profile.night.exposure = Mathf.Clamp(0.02f / Mathf.Max(1e-4f, n.meanLuminance), 0.02f, 4f);
            profile.day.fogColor = Color.Lerp(FogFrom(d.horizon, profile.day.exposure), new Color(0.80f, 0.86f, 0.94f), 0.3f);   // PROMPT_35: lighter day fog so the mountains read as hazy blue, not dark
            profile.sunset.fogColor = FogFrom(s.horizon, profile.sunset.exposure);
            profile.night.fogColor = FogFrom(n.horizon, profile.night.exposure);
            profile.day.fogDensity = 0.0027f;   // PROMPT_35: was 0.0035, fog starts further away (still below the sunset density) profile.sunset.fogDensity = 0.004f; profile.night.fogDensity = 0.0045f;
            Debug.Log($"[RealDrive] Sky stats: mean luminance day {d.meanLuminance:0.000} sunset {s.meanLuminance:0.000} night {n.meanLuminance:0.000}; " +
                      $"exposure day {profile.day.exposure:0.00} sunset {profile.sunset.exposure:0.00} night {profile.night.exposure:0.000}; " +
                      $"fog colours day {profile.day.fogColor} sunset {profile.sunset.fogColor} night {profile.night.fogColor}.");
            EditorUtility.SetDirty(profile);
            Debug.Log($"[RealDrive] Sky bodies found (azimuth/elevation deg, peak luminance, orientation check): " +
                      $"day {d.azimuth:0}/{d.elevation:0.0} ({d.luminance:0.0}, {(d.verified ? "ok" : "FAILED")}), " +
                      $"sunset {s.azimuth:0}/{s.elevation:0.0} ({s.luminance:0.0}, {(s.verified ? "ok" : "FAILED")}), " +
                      $"night {n.azimuth:0}/{n.elevation:0.0} ({n.luminance:0.0}, {(n.verified ? "ok" : "FAILED")}).");
            return profile;
        }

        // ---- World_Test scene ----

        static void BuildScene(TimeOfDayProfile profile, Material sky, Material cloud, Material bird, Cubemap reflection)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.Skybox; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 800f); }

            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && l.name != "Moon") { sun = l; break; }
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            sun.name = "Sun"; sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            sun.lightmapBakeType = LightmapBakeType.Realtime;

            var moonGo = GameObject.Find("Moon");
            if (moonGo == null) moonGo = new GameObject("Moon");
            var moon = GetOrAdd<Light>(moonGo);
            moon.type = LightType.Directional; moon.shadows = LightShadows.None;
            moon.lightmapBakeType = LightmapBakeType.Realtime;
            moon.color = profile.moonColor; moon.intensity = profile.moonIntensity;

            var todGo = GameObject.Find("TimeOfDay");
            if (todGo == null) todGo = new GameObject("TimeOfDay");
            var tod = GetOrAdd<TimeOfDaySystem>(todGo);
            tod.Configure(profile, sun, moon, sky, reflection);

            var cloudGo = GameObject.Find("Clouds");
            if (cloudGo == null) cloudGo = new GameObject("Clouds", typeof(MeshFilter), typeof(MeshRenderer));
            var layer = GetOrAdd<CloudLayer>(cloudGo);
            layer.Configure(tod, cloud);

            var birdGo = GameObject.Find("Birds");
            if (birdGo == null) birdGo = new GameObject("Birds");
            var flock = GetOrAdd<BirdFlock>(birdGo);
            flock.Configure(tod, bird, 8);

            var assist = GameObject.Find("NightHeadlightAssist");
            if (assist == null) assist = new GameObject("NightHeadlightAssist");
            if (assist.GetComponent<NightHeadlightAssist>() == null) assist.AddComponent<NightHeadlightAssist>();

            // Ground: much larger test field (fog hides its edge) and rough, so it does not mirror the sky.
            var ground = GameObject.Find("PLACEHOLDER_Ground");
            if (ground != null)
            {
                ground.transform.localScale = new Vector3(200f, 1f, 200f); // 2000 m x 2000 m
                var gm = ground.GetComponent<Renderer>().sharedMaterial;
                if (gm != null)
                {
                    gm.SetFloat("_Smoothness", 0.08f);
                    gm.SetFloat("_Metallic", 0f);
                    EditorUtility.SetDirty(gm);
                }
            }

            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        static void TuneHeadlights()
        {
            if (!File.Exists(PrefabPath)) return;
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                int n = 0;
                foreach (var l in root.GetComponentsInChildren<Light>(true))
                {
                    if (l.type != LightType.Spot) continue;
                    l.range = 50f; l.spotAngle = 70f; l.innerSpotAngle = 35f; l.intensity = 25f; l.shadows = LightShadows.None;
                    n++;
                }
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[RealDrive] Tuned {n} headlight spot light(s) on PlayerCar (range 50, angle 70, intensity 25).");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
