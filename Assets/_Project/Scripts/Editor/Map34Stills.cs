using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Developer tool (PROMPT_34): opens World_Test WITHOUT saving, starts the sky system the way play mode would and renders the district / landmark / landscape stills
    /// (Logs/map34_*.png) at day light, no play mode. Batch: -executeMethod RealDrive.EditorTools.Map34Stills.RenderBatch (needs a graphics device, no -nographics).
    /// Camera positions for the landmarks are derived from the DestinationCatalog, so they follow the generated map. Instanced props are submitted by hand before each render.
    /// </summary>
    public static class Map34Stills
    {
        struct Shot { public string name; public Vector3 pos, target; public float fov; public int w, h; public float far; }

        static void Call(object o, string method)
        {
            var m = o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            m?.Invoke(o, null);
        }

        public static void RenderBatch()
        {
            try { Render(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] Map34Stills failed: " + e); EditorApplication.Exit(1); }
        }

        static Vector3 Dest(DestinationCatalog cat, string id) { cat.TryFind(id, out var e); return e.drop; }
        static Vector3 Centre(DestinationCatalog cat, string id) { cat.TryFind(id, out var e); return e.buildingCenter; }

        [MenuItem("Real Drive/Diagnostics/Render map stills (PROMPT_34)")]
        public static void Render()
        {
            Directory.CreateDirectory("Logs");
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
            try
            {
                var tod = Object.FindAnyObjectByType<TimeOfDaySystem>();
                var cloud = Object.FindAnyObjectByType<CloudLayer>();
                var cam = Camera.main;
                var instancer = Object.FindAnyObjectByType<PropInstancer>();
                var lod = Object.FindAnyObjectByType<MapLodController>();
                var root = Object.FindAnyObjectByType<MapRoot>();
                if (tod == null || cam == null || root == null) throw new System.Exception("TimeOfDaySystem, main camera or MapRoot missing");
                var cat = ScriptableObject.CreateInstance<DestinationCatalog>(); cat.entries = root.Destinations;
                Call(tod, "Awake"); if (cloud != null) Call(cloud, "Awake");

                // a camera on the lane in front of a landmark, looking at the building: from the drop point back along the lane and up
                Shot Landmark(string name, string id, float back, float height, float lookHeight, float side = 0f)
                {
                    cat.TryFind(id, out var e);
                    float r = e.heading * Mathf.Deg2Rad; var along = new Vector3(Mathf.Sin(r), 0, Mathf.Cos(r)); var right = new Vector3(along.z, 0, -along.x);
                    Vector3 c = e.buildingCenter; c.y = lookHeight;
                    Vector3 p = e.drop - along * back + right * side; p.y = height;
                    return new Shot { name = name, pos = p, target = c, fov = 62, w = 1600, h = 900, far = 1500 };
                }

                var hospital = Landmark("hospital", "hospital", 20f, 8f, 14f, -3f);
                var shots = new List<Shot>
                {
                    new Shot { name = "overview", pos = new Vector3(0, 300, -760), target = new Vector3(0, 0, 40), fov = 70, w = 1920, h = 1080, far = 3000 },
                    new Shot { name = "downtown", pos = new Vector3(-190, 20, -140), target = new Vector3(0, 28, 40), fov = 66, w = 1600, h = 900, far = 1500 },
                    new Shot { name = "residential", pos = new Vector3(-120, 6, 410), target = new Vector3(-120, 4, 520), fov = 66, w = 1600, h = 900, far = 1500 },
                    new Shot { name = "industrial", pos = new Vector3(540, 12, -30), target = new Vector3(640, 2, -75), fov = 66, w = 1600, h = 900, far = 1500 },
                    new Shot { name = "port", pos = new Vector3(-690, 16, -20), target = new Vector3(-764, 10, 70), fov = 66, w = 1600, h = 900, far = 1500 },
                    Landmark("hotel", "hotel", 44f, 9f, 28f, 0f),
                    Landmark("office", "office", 52f, 10f, 40f, 0f),
                    hospital,
                    Landmark("mall", "mall", 40f, 9f, 8f, 0f),
                    Landmark("factory", "factory", 56f, 10f, 10f, 0f),
                    Landmark("home", "home", 22f, 4.5f, 3f, 0f),
                    new Shot { name = "mountains", pos = new Vector3(40, 16, 700), target = new Vector3(60, 60, 1250), fov = 62, w = 1600, h = 900, far = 3000 },
                    new Shot { name = "bridge", pos = new Vector3(-72, 8, -290), target = new Vector3(-120, 0, -339), fov = 62, w = 1600, h = 900, far = 1500 },
                    new Shot { name = "river_east", pos = new Vector3(520, 30, -380), target = new Vector3(700, -2, -435), fov = 66, w = 1600, h = 900, far = 2500 },
                    new Shot { name = "suburb", pos = new Vector3(-420, 9, 640), target = new Vector3(-300, 3, 560), fov = 66, w = 1600, h = 900, far = 1500 },
                    new Shot { name = "farm", pos = new Vector3(610, 14, 560), target = new Vector3(660, 2, 620), fov = 66, w = 1600, h = 900, far = 1500 },
                };
                var extra = System.Environment.GetEnvironmentVariable("RD_STILLS_ONLY");
                var log = new System.Text.StringBuilder(); var defaults = new Dictionary<string, float>(); bool fogWas = RenderSettings.fog;
                foreach (var s in shots)
                {
                    if (!string.IsNullOrEmpty(extra) && !(";" + extra + ";").Contains(";" + s.name + ";")) continue;
                    tod.SetHours(12f);
                    if (cloud != null) Call(cloud, "LateUpdate");
                    cam.farClipPlane = s.far;
                    cam.transform.position = s.pos;
                    cam.transform.LookAt(s.target);
                    cam.fieldOfView = s.fov;
                    bool aerial = s.name == "overview";
                    if (lod != null)
                    {
                        // the aerial still shows every district: the distance culling that normal play needs is switched off for this one render
                        foreach (var fn in new[] { "farDistance", "roadDistance", "propDistance", "nearDistance" })
                        {
                            var fi = typeof(MapLodController).GetField(fn, BindingFlags.NonPublic | BindingFlags.Instance);
                            if (fi == null) continue;
                            if (!defaults.ContainsKey(fn)) defaults[fn] = (float)fi.GetValue(lod);
                            fi.SetValue(lod, aerial ? (fn == "nearDistance" ? 0f : 9000f) : defaults[fn]);
                        }
                        lod.Apply();
                    }
                    RenderSettings.fog = !aerial ? fogWas : false;       // the aerial still is taken without fog so the district colours are readable
                    if (cloud != null) foreach (var cr in cloud.GetComponentsInChildren<Renderer>(true)) cr.enabled = !aerial;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        if (instancer != null) instancer.Draw(cam);
                        var tex = Shoot(cam, s.w, s.h);
                        if (pass == 1)
                        {
                            File.WriteAllBytes($"Logs/map34_{s.name}.png", tex.EncodeToPNG());
                            log.AppendLine($"{s.name}: camera {s.pos} -> {s.target}");
                        }
                        Object.DestroyImmediate(tex);
                    }
                }
                Debug.Log("[RealDrive] Map34 stills written to Logs/map34_*.png\n" + log);
            }
            finally { EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single); }
        }

        static Texture2D Shoot(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            rt.Release(); Object.DestroyImmediate(rt);
            return tex;
        }
    }
}
