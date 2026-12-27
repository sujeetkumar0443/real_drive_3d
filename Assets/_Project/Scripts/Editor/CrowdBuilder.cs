using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using RealDrive.Passengers;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_38: builds the crowd characters from the 20 Lite characters (which stay untouched): simplified skinned meshes (made by Tools/CrowdMeshes/simplify.py in headless Blender: LOD0 about 1,800 male / 2,450 female triangles, LOD1 about 700), one shared 2048 atlas, one material,
    /// a light animator controller (same clips as the passengers) and the 20 prefabs. Batch: -executeMethod RealDrive.EditorTools.CrowdBuilder.BuildBatch
    /// </summary>
    public static class CrowdBuilder
    {
        public const string Dir = "Assets/_Project/Art/Characters/Crowd";
        public const string MeshDir = Dir + "/Meshes", PrefabDir = Dir + "/Prefabs";
        public const string AtlasPath = Dir + "/CrowdAtlas.png", MaterialPath = Dir + "/Crowd_Atlas.mat", ControllerPath = Dir + "/CrowdAnimator.controller";
        public static string MeshPath(int slot, int lod) => $"{MeshDir}/Crowd_{slot + 1:00}_LOD{lod}.asset";
        public static string PrefabPath(int slot) => $"{PrefabDir}/Crowd_{slot + 1:00}.prefab";

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CrowdBuilder failed: " + e); File.WriteAllText("Logs/crowd_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        public const string WorkDir = "Tools/CrowdMeshes";

        public static void DumpBatch()
        {
            try { Dump(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CrowdBuilder dump failed: " + e); File.WriteAllText("Logs/crowd_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        /// <summary>Writes the source mesh of each Lite character (Unity object space) for Tools/CrowdMeshes/simplify.py (Blender, headless).</summary>
        [MenuItem("Real Drive/Characters/Dump Crowd Sources (PROMPT_38)")]
        public static void Dump()
        {
            Directory.CreateDirectory(WorkDir + "/src");
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                var smr = AssetDatabase.LoadAssetAtPath<GameObject>(PassengerSetup.FbxPath(slot)).GetComponentInChildren<SkinnedMeshRenderer>(true);
                var src = smr.sharedMesh;
                using var w = new BinaryWriter(File.Create($"{WorkDir}/src/{slot + 1:00}.bin"));
                w.Write(AssetDatabase.GetAssetPath(smr.sharedMaterial.mainTexture));
                w.Write(smr.bones.Length); foreach (var b in smr.bones) w.Write(b.name);
                var v = src.vertices; var uv = src.uv; var bw = src.boneWeights; var tris = src.triangles;
                w.Write(v.Length);
                for (int i = 0; i < v.Length; i++)
                {
                    w.Write(v[i].x); w.Write(v[i].y); w.Write(v[i].z); w.Write(uv[i].x); w.Write(uv[i].y);
                    var b = bw[i];
                    w.Write(b.boneIndex0); w.Write(b.weight0); w.Write(b.boneIndex1); w.Write(b.weight1); w.Write(b.boneIndex2); w.Write(b.weight2); w.Write(b.boneIndex3); w.Write(b.weight3);
                }
                w.Write(tris.Length); foreach (int t in tris) w.Write(t);
            }
        }

        [MenuItem("Real Drive/Characters/Build Crowd (PROMPT_38)")]
        public static void Build()
        {
            var log = new StringBuilder();
            Directory.CreateDirectory(MeshDir); Directory.CreateDirectory(PrefabDir);
            var meshes = new Mesh[CrowdRules.ModelCount, 2];
            var tex = BuildArt(meshes, log);
            var mat = BuildMaterial(tex);
            var ctrl = BuildController();
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++) BuildPrefab(slot, meshes[slot, 0], meshes[slot, 1], mat, ctrl, log);
            BakeGait();
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            File.WriteAllText("Logs/crowd_build.txt", log.ToString());
            Debug.Log("[RealDrive] crowd built\n" + log);
        }

        /// <summary>Meshes (kept in their assets, so the prefabs stay as they are) and the atlas. Batch: ...CrowdBuilder.RebuildArtBatch</summary>
        static Texture2D BuildArt(Mesh[,] meshes, StringBuilder log)
        {
            var atlas = new Color32[CrowdAtlas.Size * CrowdAtlas.Size];
            for (int i = 0; i < atlas.Length; i++) atlas[i] = new Color32(128, 128, 128, 0);
            log.AppendLine("slot | fbx | source tris | LOD0 | LOD1");
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                string fbx = PassengerSetup.FbxPath(slot);
                var smr = AssetDatabase.LoadAssetAtPath<GameObject>(fbx).GetComponentInChildren<SkinnedMeshRenderer>(true);
                var src = smr.sharedMesh;
                // UV bounding box of the source mesh
                float umin = 9, umax = -9, vmin = 9, vmax = -9;
                foreach (var uv in src.uv) { umin = Mathf.Min(umin, uv.x); umax = Mathf.Max(umax, uv.x); vmin = Mathf.Min(vmin, uv.y); vmax = Mathf.Max(vmax, uv.y); }
                var box = new Rect(umin, vmin, umax - umin, vmax - vmin);
                meshes[slot, 0] = SaveMesh(src, slot, 0, box, out var hair, out var art); meshes[slot, 1] = SaveMesh(src, slot, 1, box, out _, out var art1);
                BakeCell(atlas, slot, AssetDatabase.GetAssetPath(smr.sharedMaterial.mainTexture), box);
                if (hair.r + hair.g + hair.b > 0f) PaintSwatch(atlas, slot, box, hair);
                if (CrowdRules.IsFemale(slot))
                {
                    var names = System.Array.ConvertAll(smr.bones, b => b.name);
                    foreach (var a in new[] { art1, art })   // LOD1 first: the near mesh has the last word
                        CrowdPolish.Dress(atlas, slot, a.pos, a.uv, a.atlasUv, a.tris, System.Array.ConvertAll(a.bone, i => names[i]));
                }
                log.AppendLine($"{slot} | {Path.GetFileName(fbx)} | {src.triangles.Length / 3} | {meshes[slot, 0].triangles.Length / 3} | {meshes[slot, 1].triangles.Length / 3}");
            }
            return SaveAtlas(atlas);
        }

        public static void RebuildArtBatch()
        {
            try
            {
                var log = new StringBuilder();
                BuildArt(new Mesh[CrowdRules.ModelCount, 2], log);
                AssetDatabase.SaveAssets();
                File.WriteAllText("Logs/ped45_build.txt", log.ToString());
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError("[RealDrive] crowd art failed: " + e); File.WriteAllText("Logs/crowd_build_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        /// <summary>PROMPT_39 / 40: measures every crowd body (leg length, flat foot, IK goals, hips over the walk clip) and stores the foot path data and the walk speed in the prefab.</summary>
        public static void BakeGaitBatch() { BakeGait(); EditorApplication.Exit(0); }

        [MenuItem("Real Drive/Characters/Bake Crowd Gait (PROMPT_39)")]
        public static void BakeGait()
        {
            var walk = FindClip(PassengerSetup.AnimDir + "/Locomotion.fbx", "Walk");
            const int N = CrowdGait.Samples;
            var log = new StringBuilder("slot | walk speed at animator 1 m/s | leg m | ankle m | ball m | clip phase of left heel strike | largest hip drop m\n");
            for (int slot = 0; slot < CrowdRules.ModelCount; slot++)
            {
                var root = PrefabUtility.LoadPrefabContents(PrefabPath(slot));
                try
                {
                    var person = root.GetComponent<CrowdPerson>(); var anim = person.Animator;
                    var model = anim.transform;
                    var controller = anim.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
                    if (controller != null && !controller.layers[0].iKPass)
                    {
                        var layers = controller.layers; layers[0].iKPass = true; controller.layers = layers;
                        EditorUtility.SetDirty(controller);
                    }
                    var footLock = anim.GetComponent<CrowdFootLock>();
                    if (footLock == null) footLock = anim.gameObject.AddComponent<CrowdFootLock>();
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.enabled = true; anim.Rebind();
                    footLock.calibrating = true;
                    var feet = new[] { anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
                    var knees = new[] { anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg), anim.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
                    var hips = new[] { anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), anim.GetBoneTransform(HumanBodyBones.RightUpperLeg) };
                    var toes = new[] { anim.GetBoneTransform(HumanBodyBones.LeftToes), anim.GetBoneTransform(HumanBodyBones.RightToes) };

                    // standing pose: flat soles
                    footLock.goalRot[0] = footLock.goalRot[1] = new Quaternion(0f, 0f, 0f, 0f);
                    anim.Play("Idle", 0, 0f); anim.Update(0f);
                    if (footLock.goalRot[0].w == 0f && footLock.goalRot[0].x == 0f && footLock.goalRot[0].y == 0f) throw new System.Exception("no IK pass while baking slot " + slot);
                    var toeRest = new Quaternion[2];
                    for (int f = 0; f < 2; f++) toeRest[f] = toes[f] != null ? Quaternion.Inverse(model.rotation) * toes[f].rotation : Quaternion.identity;
                    // where the foot bone lands when IK asks for these goals (not the same as the animated bone on a retargeted body)
                    var rest0 = new[] { Quaternion.Inverse(model.rotation) * feet[0].rotation, Quaternion.Inverse(model.rotation) * feet[1].rotation };
                    footLock.driving = true; anim.Update(0f); footLock.driving = false;
                    var b = new CrowdGait.Body();
                    float ankleY = 0f, leg = 0f, ball = 0f;
                    for (int f = 0; f < 2; f++)
                    {
                        Vector3 a = model.InverseTransformPoint(feet[f].position);
                        ankleY += a.y * 0.5f;
                        leg += (Vector3.Distance(hips[f].position, knees[f].position) + Vector3.Distance(knees[f].position, feet[f].position)) * 0.5f;
                        ball += (toes[f] != null ? model.InverseTransformPoint(toes[f].position).z - a.z : 0.13f) * 0.5f;
                        Quaternion inv = Quaternion.Inverse(feet[f].rotation);
                        Vector3 goalOffset = inv * (footLock.goalPos[f] - feet[f].position);
                        Quaternion goalTurn = inv * footLock.goalRot[f], rest = rest0[f];
                        if (f == 0) { b.leftRestPos = goalOffset; b.leftGoalRot = goalTurn; b.leftRestRot = rest; } else { b.rightRestPos = goalOffset; b.rightGoalRot = goalTurn; b.rightRestRot = rest; }
                    }
                    b.leftToeRest = toeRest[0]; b.rightToeRest = toeRest[1];
                    b.ankleHeight = ankleY; b.legLength = leg; b.ballForward = Mathf.Clamp(ball, 0.08f, 0.18f);

                    // the walk clip: hips over the cycle, and when the left foot is furthest forward (its heel strike)
                    b.hips = new Vector3[N * 2]; float best = float.MinValue;
                    for (int i = 0; i < N; i++)
                    {
                        anim.Play("Walk", 0, i / (float)N); anim.Update(0f);
                        for (int f = 0; f < 2; f++) b.hips[i * 2 + f] = model.InverseTransformPoint(hips[f].position);
                        float ahead = model.InverseTransformPoint(feet[0].position).z - model.InverseTransformPoint(feet[1].position).z;
                        if (ahead > best) { best = ahead; b.clipPhase = i / (float)N; }
                    }
                    b.drop = CrowdGait.DropCurve(b);
                    footLock.calibrating = false;
                    footLock.Configure(b);
                    float speed = b.Stride / walk.length;
                    person.ConfigureGait(speed, walk.length);
                    anim.cullingMode = AnimatorCullingMode.CullCompletely;
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(slot));
                    log.AppendLine($"{slot} | {speed:0.000} | {leg:0.000} | {ankleY:0.000} | {b.ballForward:0.000} | {b.clipPhase:0.00} | {Mathf.Max(b.drop):0.000}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/crowd40_gait.txt", log.ToString());
        }

        /// <summary>What <see cref="CrowdPolish.Dress"/> needs of a built mesh.</summary>
        struct ArtData { public Vector3[] pos; public Vector2[] uv, atlasUv; public int[] tris, bone; }

        /// <summary>Source UV rectangle that simplify.py maps the female hair shell and scalp to (an unused corner of those atlases).</summary>
        static readonly Rect HairSwatch = new Rect(0.02f, 0.86f, 0.12f, 0.12f);

        static void PaintSwatch(Color32[] atlas, int slot, Rect box, Color colour)
        {
            Vector2 a = CrowdAtlas.Remap(slot, box, HairSwatch.min) * CrowdAtlas.Size, b = CrowdAtlas.Remap(slot, box, HairSwatch.max) * CrowdAtlas.Size;
            for (int y = (int)a.y; y < (int)b.y; y++)
                for (int x = (int)a.x; x < (int)b.x; x++)
                    atlas[y * CrowdAtlas.Size + x] = CrowdPolish.HairTexel(colour, (x - a.x) / (b.x - a.x), (y - a.y) / (b.y - a.y));
        }

        static Mesh SaveMesh(Mesh src, int slot, int lod, Rect box, out Color hair, out ArtData art)
        {
            string file = $"{WorkDir}/out/{slot + 1:00}_LOD{lod}.bin";
            if (!File.Exists(file)) throw new FileNotFoundException("run Tools/CrowdMeshes/simplify.py first (see the header of that file)", file);
            using var r = new BinaryReader(File.OpenRead(file));
            hair = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), 1f);
            int n = r.ReadInt32();
            var pos = new Vector3[n]; var nrm = new Vector3[n]; var uv = new Vector2[n];
            var per = new NativeArray<byte>(n, Allocator.Temp); var list = new NativeArray<BoneWeight1>(n * 2, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                nrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                per[i] = 2;
                for (int k = 0; k < 2; k++) list[i * 2 + k] = new BoneWeight1 { boneIndex = r.ReadInt32(), weight = r.ReadSingle() };
            }
            var tris = new int[r.ReadInt32()];
            for (int i = 0; i < tris.Length; i++) tris[i] = r.ReadInt32();
            CrowdPolish.Shape(slot, lod, pos, nrm, uv, tris);
            art = new ArtData { pos = pos, uv = (Vector2[])uv.Clone(), tris = tris, atlasUv = uv, bone = new int[n] };
            for (int i = 0; i < n; i++) { uv[i] = CrowdAtlas.Remap(slot, box, uv[i]); art.bone[i] = list[i * 2].boneIndex; }
            var m = new Mesh { name = $"Crowd_{slot + 1:00}_LOD{lod}" };
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = pos; m.normals = nrm; m.uv = uv; m.triangles = tris;
            m.SetBoneWeights(per, list); per.Dispose(); list.Dispose();
            m.bindposes = src.bindposes;
            m.RecalculateBounds();
            m.UploadMeshData(false);
            string path = MeshPath(slot, lod);
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { old.Clear(); EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static void BakeCell(Color32[] atlas, int slot, string srcPath, Rect box)
        {
            var bytes = File.ReadAllBytes(srcPath);
            var tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            tmp.LoadImage(bytes, false);
            int sw = tmp.width, sh = tmp.height; var src = tmp.GetPixels32();
            Object.DestroyImmediate(tmp);
            var cell = CrowdAtlas.CellPixels(slot); var inner = CrowdAtlas.InnerPixels(slot);
            for (int py = 0; py < cell.height; py++)
                for (int px = 0; px < cell.width; px++)
                {
                    float fx = Mathf.Clamp01((cell.x + px + 0.5f - inner.x) / inner.width), fy = Mathf.Clamp01((cell.y + py + 0.5f - inner.y) / inner.height);
                    float u = box.x + fx * box.width, v = box.y + fy * box.height;
                    atlas[(cell.y + py) * CrowdAtlas.Size + cell.x + px] = Bilinear(src, sw, sh, u, v, box.width * sw / inner.width);
                }
        }

        /// <summary>Bilinear sample, averaging a footprint of `scale` source pixels per destination pixel (a small box filter for the downscale).</summary>
        static Color32 Bilinear(Color32[] src, int w, int h, float u, float v, float scale)
        {
            int taps = Mathf.Clamp(Mathf.CeilToInt(scale), 1, 4);
            float r = 0, g = 0, b = 0, a = 0, wsum = 0;
            for (int ty = 0; ty < taps; ty++)
                for (int tx = 0; tx < taps; tx++)
                {
                    float du = ((tx + 0.5f) / taps - 0.5f) * scale / w, dv = ((ty + 0.5f) / taps - 0.5f) * scale / h;
                    float x = Mathf.Clamp((u + du) * w - 0.5f, 0, w - 1), y = Mathf.Clamp((v + dv) * h - 0.5f, 0, h - 1);
                    int x0 = (int)x, y0 = (int)y, x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1); float fx = x - x0, fy = y - y0;
                    var c00 = src[y0 * w + x0]; var c10 = src[y0 * w + x1]; var c01 = src[y1 * w + x0]; var c11 = src[y1 * w + x1];
                    float w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
                    // weight colour by alpha so cut-out pixels do not darken the edge
                    float a00 = c00.a * w00, a10 = c10.a * w10, a01 = c01.a * w01, a11 = c11.a * w11;
                    r += c00.r * a00 + c10.r * a10 + c01.r * a01 + c11.r * a11; g += c00.g * a00 + c10.g * a10 + c01.g * a01 + c11.g * a11; b += c00.b * a00 + c10.b * a10 + c01.b * a01 + c11.b * a11;
                    a += a00 + a10 + a01 + a11; wsum += w00 + w10 + w01 + w11;
                }
            if (a < 1e-3f) return new Color32(128, 128, 128, 0);
            return new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(r / a), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(g / a), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(b / a), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(a / wsum), 0, 255));
        }

        static Texture2D SaveAtlas(Color32[] atlas)
        {
            var t = new Texture2D(CrowdAtlas.Size, CrowdAtlas.Size, TextureFormat.RGBA32, false, false);
            t.SetPixels32(atlas);
            File.WriteAllBytes(AtlasPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.alphaIsTransparency = true; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear; ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.Compressed; ti.npotScale = TextureImporterNPOTScale.None; ti.isReadable = false;
            var android = ti.GetPlatformTextureSettings("Android"); android.overridden = true; android.maxTextureSize = 2048; android.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
        }

        static Material BuildMaterial(Texture2D tex)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Characters/Male/Char_01_Lite_Assets/Materials/Atlas_01.mat");
            var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, MaterialPath); }
            else m.CopyPropertiesFromMaterial(src);
            m.shader = Shader.Find("RealDrive/Crowd"); m.shaderKeywords = System.Array.Empty<string>(); m.renderQueue = 2450;
            m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex); m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_SpecularHighlights", 0f); m.SetFloat("_EnvironmentReflections", 0f); m.SetFloat("_Smoothness", 0.15f);
            m.enableInstancing = false;
            EditorUtility.SetDirty(m);
            return m;
        }

        static AnimationClip FindClip(string path, string name) => AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == name && !c.name.StartsWith("__preview"));

        static AnimatorController BuildController()
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var idle = FindClip(PassengerSetup.FbxPath(0), "Idle"); var walk = FindClip(PassengerSetup.AnimDir + "/Locomotion.fbx", "Walk");
            if (idle == null || walk == null) throw new System.Exception($"clip missing (idle {idle != null}, walk {walk != null}): build the passengers first (PROMPT_36)");
            var sm = ctrl.layers[0].stateMachine;
            var sIdle = sm.AddState("Idle", new Vector3(300, 0)); sIdle.motion = idle; sIdle.writeDefaultValues = false;
            var sWalk = sm.AddState("Walk", new Vector3(300, 60)); sWalk.motion = walk; sWalk.writeDefaultValues = false;
            sm.defaultState = sWalk;
            var a = sIdle.AddTransition(sWalk); a.hasExitTime = false; a.duration = 0.2f; a.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            var b = sWalk.AddTransition(sIdle); b.hasExitTime = false; b.duration = 0.2f; b.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            EditorUtility.SetDirty(ctrl); AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void BuildPrefab(int slot, Mesh m0, Mesh m1, Material mat, AnimatorController ctrl, StringBuilder log)
        {
            string fbx = PassengerSetup.FbxPath(slot);
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().First();
            var root = new GameObject($"Crowd_{slot + 1:00}");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform); model.name = "Model";
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
            var anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            anim.avatar = avatar; anim.runtimeAnimatorController = ctrl; anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.CullCompletely;
            var smr = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            smr.sharedMesh = m0; smr.sharedMaterials = new[] { mat };
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; smr.receiveShadows = true;
            smr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; smr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            smr.skinnedMotionVectors = false; smr.updateWhenOffscreen = false; smr.quality = SkinQuality.Bone2;
            smr.localBounds = new Bounds(Vector3.zero, new Vector3(2.4f, 2.4f, 2.4f));
            var person = root.AddComponent<CrowdPerson>();
            var so = new SerializedObject(person);
            so.FindProperty("animator").objectReferenceValue = anim; so.FindProperty("body").objectReferenceValue = smr;
            so.FindProperty("mesh0").objectReferenceValue = m0; so.FindProperty("mesh1").objectReferenceValue = m1; so.FindProperty("model").intValue = slot;
            so.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(slot));
            Object.DestroyImmediate(root);
            log.AppendLine($"prefab {prefab.name}: renderers {prefab.GetComponentsInChildren<Renderer>(true).Length}, skinned {prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length}");
        }
    }
}
