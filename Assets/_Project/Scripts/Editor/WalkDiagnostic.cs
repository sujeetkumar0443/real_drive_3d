using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_39: measures how the crowd walks (clip stride speed, foot sliding through the real CrowdPerson step, LOD1 hand stepping, leg skin weights) and renders walking filmstrips.
    /// Batch (needs a graphics device): -executeMethod RealDrive.EditorTools.WalkDiagnostic.RunBatch ; writes Logs/walk40_*.png and walk40_sliding_*.txt (RD_WALK).
    /// </summary>
    public static class WalkDiagnostic
    {
        const float Frame = 1f / 60f;
        static readonly int[] Models = { 0, 10 };      // one man, one woman

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] WalkDiagnostic failed: " + e); File.WriteAllText("Logs/walk39_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        static void Run()
        {
            Directory.CreateDirectory("Logs");
            string tag = System.Environment.GetEnvironmentVariable("RD_WALK"); if (string.IsNullOrEmpty(tag)) tag = "before";
            var sb = new StringBuilder();
            sb.AppendLine($"PROMPT_40 walking measures of the PROMPT_39 kind ({tag}): sliding through the real step, hand stepping at LOD1");
            var paths = LoadPaths();

            var walk = AssetDatabase.LoadAllAssetsAtPath(PassengerSetup.AnimDir + "/Locomotion.fbx").OfType<AnimationClip>().First(c => c.name == "Walk");
            sb.AppendLine($"clip Walk: length {walk.length:0.000} s, loop {walk.isLooping}, averageSpeed {walk.averageSpeed}, humanMotion {walk.humanMotion}");
            sb.AppendLine($"walk speeds: {CrowdRules.MinWalkSpeed} to {CrowdRules.MaxWalkSpeed} m/s, narrowed per body so animator.speed stays in {CrowdRules.MinAnimSpeed} to {CrowdRules.MaxAnimSpeed}");
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CrowdBuilder.ControllerPath);
            foreach (var s in ctrl.layers[0].stateMachine.states)
                foreach (var t in s.state.transitions) sb.AppendLine($"transition {s.state.name} -> {t.destinationState.name}: duration {t.duration} s, exit time {t.hasExitTime}");

            // ---- the scene: plain ground with stripes, so sliding is visible ----
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.62f, 0.64f, 0.68f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.shadows = LightShadows.None; sun.transform.rotation = Quaternion.Euler(35f, 25f, 0f);
            var cam = new GameObject("Cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.78f, 0.82f, 0.86f);
            cam.orthographic = true; cam.orthographicSize = 1.02f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 30f;

            int chain = LongestStraight(paths, out float s0);
            paths.PointAt(chain, s0, out Vector2 origin, out Vector2 tan, out _);
            var fwd = new Vector3(tan.x, 0f, tan.y).normalized; var right = Vector3.Cross(Vector3.up, fwd);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var mat2 = new Material(mat); mat.SetColor("_BaseColor", new Color(0.45f, 0.45f, 0.47f)); mat2.SetColor("_BaseColor", new Color(0.2f, 0.2f, 0.22f));
            for (int i = -10; i < 30; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
                q.transform.SetPositionAndRotation(new Vector3(origin.x, paths.walkY - 0.02f, origin.y) + fwd * (i * 0.25f), Quaternion.LookRotation(fwd));
                q.transform.localScale = new Vector3(3f, 0.04f, 0.25f);
                q.GetComponent<MeshRenderer>().sharedMaterial = (i & 1) == 0 ? mat : mat2;
            }

            var pipe = GraphicsSettings.currentRenderPipeline; var scaleProp = pipe != null ? pipe.GetType().GetProperty("renderScale") : null;
            object oldScale = scaleProp?.GetValue(pipe); scaleProp?.SetValue(pipe, 1f);
            ShaderUtil.allowAsyncCompilation = false;

            var strips = new (int model, int lod, bool side, float speed, string name)[] { (0, 0, true, 1.3f, "man_lod0_side"), (0, 0, false, 1.3f, "man_lod0_front"), (10, 0, true, 1.3f, "woman_lod0_side"), (10, 1, true, 1.3f, "woman_lod1_side"), (0, 0, true, 1.1f, "man_lod0_side_1.1"), (0, 0, true, 1.4f, "man_lod0_side_1.4") };
            foreach (int model in Models)
            {
                string who = CrowdRules.IsFemale(model) ? "woman" : "man";
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(model)));
                var person = go.GetComponent<CrowdPerson>();
                var culling = person.Animator.cullingMode;
                sb.AppendLine();
                sb.AppendLine($"== {who} (model {model}); prefab culling mode {culling}");
                LegReport(sb, model);
                sb.AppendLine($"stride speed of this body {person.ClipSpeed:0.000} m/s; animator.speed {CrowdRules.WalkSpeedFor(0f, person.ClipSpeed) / person.ClipSpeed:0.00} to {CrowdRules.WalkSpeedFor(1f, person.ClipSpeed) / person.ClipSpeed:0.00}");
                foreach (float speed in new[] { CrowdRules.WalkSpeedFor(0f, person.ClipSpeed), CrowdRules.WalkSpeedFor(0.5f, person.ClipSpeed), CrowdRules.WalkSpeedFor(1f, person.ClipSpeed) })
                    foreach (int lod in new[] { 0, 1 })
                        Measure(sb, person, paths, chain, s0, speed, lod);
                Handstep(sb, person, paths, chain, s0);
                foreach (var s in strips.Where(s => s.model == model)) Strip(cam, person, paths, chain, s0, s.lod, s.side, s.speed, fwd, right, $"Logs/walk40_{s.name}.png");
                Object.DestroyImmediate(go);
            }
            scaleProp?.SetValue(pipe, oldScale);
            File.WriteAllText($"Logs/walk40_sliding_{tag}.txt", sb.ToString());
            Debug.Log("[RealDrive] walk diagnostic\n" + sb);
        }

        internal static CrowdPathData LoadPaths()
        {
            var paths = AssetDatabase.LoadAllAssetsAtPath("Assets/_Project/Data/World/CrowdPaths_Default.asset").OfType<CrowdPathData>().FirstOrDefault()
                        ?? AssetDatabase.LoadAssetAtPath<CrowdPathData>(AssetDatabase.FindAssets("t:CrowdPathData").Select(AssetDatabase.GUIDToAssetPath).First());
            paths.Invalidate(); paths.Prepare();
            return paths;
        }

        internal static int LongestStraight(CrowdPathData paths, out float start)
        {
            int best = 0; float bestLen = 0f; start = 0f;
            for (int c = 0; c < paths.ChainCount; c++)
            {
                float run = 0f, from = 0f; Vector2 prev = Vector2.zero;
                for (float s = 0f; s < paths.ChainLength(c); s += 1f)
                {
                    paths.PointAt(c, s, out _, out Vector2 t, out _);
                    if (s > 0f && Vector2.Dot(t, prev) > 0.9999f) run += 1f; else { run = 0f; from = s; }
                    prev = t;
                    if (run > bestLen) { bestLen = run; best = c; start = from + 1f; }
                }
            }
            return best;
        }

        /// <summary>Puts the person on the chain and returns a step function that does what one game frame does (manager Step + ApplyLod; an enabled animator is updated as the player loop would).</summary>
        static System.Action Begin(CrowdPerson person, CrowdPathData paths, int chain, float s0, float speed, int lod)
        {
            person.Deactivate(); person.InitOnce();
            var world = new CrowdWorld { paths = paths };
            person.Activate(paths, chain, s0, 1, speed, 0f, false, -1, -1f, 0f, 0f);
            var anim = person.Animator; var body = person.Body;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;     // edit mode: nothing counts as visible
            body.forceMatrixRecalculationPerRender = true;
            int frame = 0;
            return () =>
            {
                person.Step(Frame, world);
                person.ApplyLod(lod, lod == 0 ? 10f : 40f, frame++, Frame);
                if (anim.enabled) anim.Update(Frame);
            };
        }

        static void Measure(StringBuilder sb, CrowdPerson person, CrowdPathData paths, int chain, float s0, float speed, int lod)
        {
            var step = Begin(person, paths, chain, s0, speed, lod);
            var anim = person.Animator;
            var feet = new[] { anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
            var knees = new[] { anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg), anim.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
            var hips = new[] { anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), anim.GetBoneTransform(HumanBodyBones.RightUpperLeg) };
            for (int i = 0; i < 60; i++) step();
            var pos = new List<Vector3>[] { new List<Vector3>(), new List<Vector3>() };
            var rel = new List<float>[] { new List<float>(), new List<float>() };
            float maxBend = 0f, minBend = 180f;
            for (int i = 0; i < 240; i++)
            {
                step();
                for (int f = 0; f < 2; f++)
                {
                    pos[f].Add(feet[f].position);
                    rel[f].Add(person.transform.InverseTransformPoint(feet[f].position).z);
                    float bend = Vector3.Angle(knees[f].position - hips[f].position, feet[f].position - knees[f].position);
                    maxBend = Mathf.Max(maxBend, bend); minBend = Mathf.Min(minBend, bend);
                }
            }
            // planted = a foot close to its lowest height over a window of 0.1 s. Two limits: 2.5 cm (also counts the low swing-through) and 1.2 cm (really on the ground)
            var slide = new List<float>(); var stride = new List<float>(); var tight = new List<float>();
            const int W = 6;
            for (int f = 0; f < 2; f++)
            {
                float low = pos[f].Min(p => p.y);
                for (int i = 0; i + W < pos[f].Count; i++)
                {
                    float top = low; for (int k = 0; k <= W; k++) top = Mathf.Max(top, pos[f][i + k].y);
                    if (top > low + 0.025f) continue;
                    Vector3 d = pos[f][i + W] - pos[f][i]; d.y = 0f;
                    slide.Add(d.magnitude / (W * Frame));
                    stride.Add(-(rel[f][i + W] - rel[f][i]) / (W * Frame));
                    if (top <= low + 0.012f) tight.Add(d.magnitude / (W * Frame));
                }
            }
            sb.AppendLine($"walk {speed:0.00} m/s LOD{lod}: animator.speed {anim.speed:0.00}; planted samples {slide.Count}; foot sliding median {Median(slide):0.000} m/s (within 1.2 cm: {(tight.Count > 0 ? Median(tight) : 0f):0.000} m/s); planted foot moves back at {Median(stride):0.000} m/s relative to the body (clip stride at speed 1 = {Median(stride) / anim.speed:0.000} m/s); foot lift {pos[0].Max(p => p.y) - pos[0].Min(p => p.y):0.00} m; knee bend {minBend:0} to {maxBend:0} deg");
        }

        static float Median(List<float> l) { if (l.Count == 0) return float.NaN; var c = new List<float>(l); c.Sort(); return c[c.Count / 2]; }

        /// <summary>LOD1 is stepped by hand with the animator switched off: does that move the legs at all?</summary>
        static void Handstep(StringBuilder sb, CrowdPerson person, CrowdPathData paths, int chain, float s0)
        {
            var step = Begin(person, paths, chain, s0, 1.3f, 1);
            var anim = person.Animator; var foot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            step();
            Vector3 a = person.transform.InverseTransformPoint(foot.position);
            anim.Update(0.25f);
            Vector3 b = person.transform.InverseTransformPoint(foot.position);
            sb.AppendLine($"hand step at LOD1: animator.enabled {anim.enabled}; Update(0.25) moved the left foot {Vector3.Distance(a, b):0.000} m");
        }

        static void LegReport(StringBuilder sb, int model)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(model));
            var smr = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var so = new SerializedObject(prefab.GetComponent<CrowdPerson>());
            var bones = smr.bones.Select(b => b.name).ToArray();
            bool Upper(string n) => n.Contains("Thigh") || n.Contains("UpLeg") || n.Contains("UpperLeg");
            bool Lower(string n) => !Upper(n) && (n.Contains("Calf") || n.Contains("Shin") || n.Contains("LowerLeg") || n.EndsWith("Leg"));
            sb.AppendLine("leg bones: " + string.Join(", ", bones.Where(n => Upper(n) || Lower(n) || n.Contains("Foot"))));
            for (int lod = 0; lod < 2; lod++)
            {
                var mesh = (Mesh)so.FindProperty(lod == 0 ? "mesh0" : "mesh1").objectReferenceValue;
                var per = mesh.GetBonesPerVertex().ToArray(); var all = mesh.GetAllBoneWeights().ToArray();
                int k = 0, legVerts = 0, blended = 0, foreign = 0;
                var v = mesh.vertices;
                for (int i = 0; i < per.Length; i++)
                {
                    float up = 0f, low = 0f, other = 0f;
                    for (int j = 0; j < per[i]; j++, k++)
                    {
                        string n = bones[all[k].boneIndex];
                        if (Upper(n)) up += all[k].weight; else if (Lower(n) || n.Contains("Foot") || n.Contains("Toe")) low += all[k].weight; else other += all[k].weight;
                    }
                    if (up + low > 0.5f) { legVerts++; if (up > 0.1f && low > 0.1f) blended++; if (other > 0.25f) foreign++; }
                }
                sb.AppendLine($"mesh LOD{lod}: {mesh.triangles.Length / 3} tris, {mesh.vertexCount} verts; leg verts {legVerts}, blended across the knee {blended}, leg verts with more than 25 % on a non-leg bone {foreign}");
            }
        }

        /// <summary>20 frames, one every 0.1 s, in two rows of ten; the camera moves with the person.</summary>
        internal static void Strip(Camera cam, CrowdPerson person, CrowdPathData paths, int chain, float s0, int lod, bool side, float speed, Vector3 fwd, Vector3 right, string file)
        {
            var step = Begin(person, paths, chain, s0, speed, lod);
            const int W = 260, H = 520;
            var sheet = new Texture2D(W * 10, H * 2, TextureFormat.RGB24, false);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            for (int i = 0; i < 30; i++) step();
            cam.targetTexture = rt;
            for (int shot = 0; shot < 20; shot++)
            {
                for (int i = 0; i < 6; i++) step();
                Vector3 p = person.transform.position + Vector3.up * 0.9f;
                Vector3 from = p + (side ? right : fwd) * 6f;
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(p - from));
                if (shot == 0) { cam.Render(); cam.Render(); }
                cam.Render();
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0, 0, W, H), (shot % 10) * W, (1 - shot / 10) * H);
                RenderTexture.active = null;
            }
            // ground line, and a red frame around the pictures the owner marked (first two, last two, and the 4th of the second row)
            for (int x = 0; x < sheet.width; x++) for (int row = 0; row < 2; row++) for (int k = 0; k < 2; k++) sheet.SetPixel(x, row * H + 29 + k, new Color(0.05f, 0.45f, 0.1f));
            foreach (int shot in new[] { 0, 1, 8, 9, 10, 11, 13, 18, 19 })
            {
                int x0 = (shot % 10) * W, y0 = (1 - shot / 10) * H;
                for (int k = 2; k < 5; k++)
                {
                    for (int x = k; x < W - k; x++) { sheet.SetPixel(x0 + x, y0 + k, Color.red); sheet.SetPixel(x0 + x, y0 + H - 1 - k, Color.red); }
                    for (int y = k; y < H - k; y++) { sheet.SetPixel(x0 + k, y0 + y, Color.red); sheet.SetPixel(x0 + W - 1 - k, y0 + y, Color.red); }
                }
            }
            sheet.Apply(); File.WriteAllBytes(file, sheet.EncodeToPNG());
            cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(sheet);
        }
    }
}
