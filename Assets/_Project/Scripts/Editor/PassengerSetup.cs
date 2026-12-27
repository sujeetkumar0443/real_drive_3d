using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Passengers;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_36: brings the passenger animations and the 20 passenger prefabs into the project.
    /// Locomotion.fbx (CMU mocap Walk / Run) is copied from CrashDrive (read only), the Idle and Drive (seated) clips come from the Lite character takes, Wave is made in code.
    /// Batch: -executeMethod RealDrive.EditorTools.PassengerSetup.BuildBatch
    /// </summary>
    public static class PassengerSetup
    {
        public const string AnimDir = "Assets/_Project/Art/Characters/Anim";
        public const string ControllerPath = AnimDir + "/PassengerAnimator.controller";
        public const string PrefabDir = "Assets/_Project/Resources/Passengers";
        const string MatDir = "Assets/_Project/Materials/Passengers";
        const string CrashDriveAnim = "C:/UnityBuilds/CrashDrive/Assets/Characters/Anim";
        const string FontPath = "Assets/_Project/Art/UI/Fonts/RussoOne SDF.asset";
        static readonly string[] Wanted = { "Idle", "Drive" };
        static string Short(string n) => n.Contains("|") ? n.Substring(n.LastIndexOf('|') + 1) : n;

        public static string FbxPath(int slot) => PassengerNames.IsFemale(slot)
            ? $"Assets/_Project/Art/Characters/Female/Char_F{slot % 10 + 1:00}_Lite.fbx"
            : $"Assets/_Project/Art/Characters/Male/Char_{slot % 10 + 1:00}_Lite.fbx";

        /// <summary>PROMPT_45: rebuilds only the wave clip and the controller that plays it (the prefabs keep their reference: same asset path).</summary>
        public static void BuildWaveBatch()
        {
            var log = new StringBuilder();
            var clip = BuildWave(log);
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            foreach (var layer in ctrl.layers) foreach (var st in layer.stateMachine.states)
                foreach (var t in st.state.transitions)
                {
                    if (t.destinationState != null && t.destinationState.name == "Wave") t.duration = 0.25f;
                    if (st.state.name == "Wave" && t.hasExitTime) { t.exitTime = 0.9f; t.duration = 0.25f; }
                }
            EditorUtility.SetDirty(ctrl); AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/passenger_wave.txt", log.ToString());
            EditorApplication.Exit(0);
        }

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] PassengerSetup failed: " + e); File.WriteAllText("Logs/passenger_setup_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Characters/Build Passengers (PROMPT_36)")]
        public static void Build()
        {
            var log = new StringBuilder();
            Directory.CreateDirectory(AnimDir); Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory(MatDir);
            // 1) copy the CMU animation file and its credit (CrashDrive is only read)
            foreach (var f in new[] { "Locomotion.fbx", "CMU credit.txt" })
            {
                string dst = AnimDir + "/" + f;
                if (!File.Exists(dst)) File.Copy(CrashDriveAnim + "/" + f, dst);
            }
            AssetDatabase.Refresh();
            ImportLocomotion(log);
            ImportClipSource(log);
            var wave = BuildWave(log);
            var ctrl = BuildController(wave, log);
            CheckAvatars(log);
            BuildPrefabs(ctrl, log);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            File.WriteAllText("Logs/passenger_setup.txt", log.ToString());
            Debug.Log("[RealDrive] passengers built\n" + log);
        }

        /// <summary>Locomotion.fbx: Humanoid, Walk and Run looped, root rotation and XZ locked (movement is code driven), root height from the feet.</summary>
        static void ImportLocomotion(StringBuilder log)
        {
            string path = AnimDir + "/Locomotion.fbx";
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            imp.animationType = ModelImporterAnimationType.Human; imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.SaveAndReimport();
            imp = (ModelImporter)AssetImporter.GetAtPath(path);
            var clips = imp.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.name = Short(c.name); c.loopTime = true; c.loopPose = true;
                c.lockRootRotation = true; c.keepOriginalOrientation = false; c.lockRootHeightY = true; c.keepOriginalPositionY = false; c.heightFromFeet = true; c.heightOffset = 0f;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = false;
            }
            imp.clipAnimations = clips; imp.SaveAndReimport();
            log.AppendLine("Locomotion clips: " + string.Join(", ", clips.Select(c => c.name + (c.loopTime ? "(loop)" : ""))));
        }

        /// <summary>Char_01_Lite carries the Idle and Drive takes; set them up the CrashDrive way (Idle loops from the feet, Drive keeps the original Y so the hips sit at 0.5 m).</summary>
        static void ImportClipSource(StringBuilder log)
        {
            string path = FbxPath(0);
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            imp.animationType = ModelImporterAnimationType.Human;
            var defs = imp.defaultClipAnimations;
            log.AppendLine("Char_01_Lite takes: " + string.Join(", ", defs.Select(c => c.name)));
            var kept = defs.Where(c => Wanted.Contains(Short(c.name))).ToArray();
            foreach (var c in kept)
            {
                c.name = Short(c.name); c.loopTime = true; c.loopPose = true;
                c.lockRootRotation = true; c.keepOriginalOrientation = false; c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = false;
                c.lockRootHeightY = true; bool drive = c.name == "Drive"; c.keepOriginalPositionY = drive; c.heightFromFeet = !drive; c.heightOffset = 0f;
            }
            imp.clipAnimations = kept; imp.SaveAndReimport();
        }

        static AnimationClip FindClip(string path, string name) => AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == name && !c.name.StartsWith("__preview"));

        static float WaveArmTwist => float.TryParse(System.Environment.GetEnvironmentVariable("RD_WAVE_TWIST"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0.4f;

        /// <summary>Wave: a right-arm humanoid muscle clip (raise the arm, swing the forearm twice, lower it). Played on an arm layer over Idle.</summary>
        static AnimationClip BuildWave(StringBuilder log)
        {
            string path = AnimDir + "/Wave.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
            clip.ClearCurves(); clip.frameRate = 30f; clip.wrapMode = WrapMode.Once;
            void Curve(string muscle, params Keyframe[] keys)
            {
                int i = System.Array.IndexOf(HumanTrait.MuscleName, muscle);
                if (i < 0) { log.AppendLine("muscle not found: " + muscle); return; }
                var c = new AnimationCurve(keys); for (int k = 0; k < c.length; k++) c.SmoothTangents(k, 0f);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), muscle), c);
            }
            // PROMPT_45: the arm rises with an ease-in, the forearm swings on a sine (elbow angle, so the hand really travels left and right), then everything eases down
            const float T = 2.6f, Raise = 0.6f, Lower = 0.6f, Swing = 1.6f;      // swings per second
            float Env(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Min(t / Raise, (T - t) / Lower));
            float Sine(float t) => Mathf.Sin(2f * Mathf.PI * Swing * (t - Raise * 0.6f));
            void Wave(string muscle, float rest, float up, float swing = 0f, float lag = 0f)
            {
                var keys = new Keyframe[Mathf.RoundToInt(T * 15f) + 1];
                for (int k = 0; k < keys.Length; k++)
                {
                    float t = T * k / (keys.Length - 1), e = Env(t);
                    keys[k] = new Keyframe(t, Mathf.Lerp(rest, up, e) + swing * Sine(t - lag) * e * e);
                }
                Curve(muscle, keys);
            }
            Wave("Right Shoulder Down-Up", 0f, 0.35f);
            Wave("Right Shoulder Front-Back", 0f, 0f);
            Wave("Right Arm Down-Up", -0.65f, 0.18f, 0.03f);
            Wave("Right Arm Front-Back", 0.1f, 0.25f);
            Wave("Right Arm Twist In-Out", 0f, WaveArmTwist);
            Wave("Right Forearm Stretch", 0.85f, -0.45f, 0.27f);
            Wave("Right Forearm Twist In-Out", 0f, 0.1f);
            Wave("Right Hand Down-Up", 0f, 0f);
            Wave("Right Hand In-Out", 0f, 0f, 0.35f, 0.08f);
            EditorUtility.SetDirty(clip); AssetDatabase.SaveAssets();
            log.AppendLine($"Wave clip: length {clip.length:0.00} s, humanMotion {clip.humanMotion}, {AnimationUtility.GetCurveBindings(clip).Length} muscle curves");
            return clip;
        }

        static AnimatorController BuildController(AnimationClip wave, StringBuilder log)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Seated", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Wave", AnimatorControllerParameterType.Trigger);
            string src = FbxPath(0), loco = AnimDir + "/Locomotion.fbx";
            string idleName = System.Environment.GetEnvironmentVariable("RD_PAX_IDLE") ?? "Idle";
            var idle = FindClip(src, idleName); var drive = FindClip(src, "Drive"); var walk = FindClip(loco, "Walk"); var run = FindClip(loco, "Run");
            if (idle == null || drive == null || walk == null) throw new System.Exception($"clip missing: idle {idle != null} drive {drive != null} walk {walk != null} run {run != null}");
            var sm = ctrl.layers[0].stateMachine;
            AnimatorState St(string n, AnimationClip c, Vector3 pos) { var s = sm.AddState(n, pos); s.motion = c; s.writeDefaultValues = true; return s; }
            var sIdle = St("Idle", idle, new Vector3(300, 0)); var sWalk = St("Walk", walk, new Vector3(300, 60));
            var sRun = St("Run", run, new Vector3(300, 120)); var sSit = St("SitIdle", drive, new Vector3(560, 60));
            sm.defaultState = sIdle;
            AnimatorStateTransition T(AnimatorState a, AnimatorState b, float dur = 0.15f) { var t = a.AddTransition(b); t.hasExitTime = false; t.duration = dur; return t; }
            T(sIdle, sWalk).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            T(sWalk, sIdle).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            T(sWalk, sRun).AddCondition(AnimatorConditionMode.Greater, 3f, "Speed");
            T(sRun, sWalk).AddCondition(AnimatorConditionMode.Less, 3f, "Speed");
            var any = sm.AddAnyStateTransition(sSit); any.hasExitTime = false; any.duration = 0.15f; any.canTransitionToSelf = false; any.AddCondition(AnimatorConditionMode.If, 0, "Seated");
            T(sSit, sIdle).AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");

            // arm layer: the right arm only; Wave on a trigger
            string maskPath = AnimDir + "/RightArmWave.mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
            if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, maskPath); }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++) mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            EditorUtility.SetDirty(mask);
            var layer = new AnimatorControllerLayer { name = "Arm", defaultWeight = 1f, avatarMask = mask, blendingMode = AnimatorLayerBlendingMode.Override, stateMachine = new AnimatorStateMachine { name = "Arm" } };
            AssetDatabase.AddObjectToAsset(layer.stateMachine, ctrl);
            var empty = layer.stateMachine.AddState("None", new Vector3(300, 0)); var sWave = layer.stateMachine.AddState("Wave", new Vector3(300, 60)); sWave.motion = wave;
            layer.stateMachine.defaultState = empty;
            var tw = empty.AddTransition(sWave); tw.hasExitTime = false; tw.duration = 0.25f; tw.AddCondition(AnimatorConditionMode.If, 0, "Wave");
            var tb = sWave.AddTransition(empty); tb.hasExitTime = true; tb.exitTime = 0.9f; tb.duration = 0.25f;
            // no wave while seated
            var ts = sWave.AddTransition(empty); ts.hasExitTime = false; ts.duration = 0.05f; ts.AddCondition(AnimatorConditionMode.If, 0, "Seated");
            ctrl.AddLayer(layer);
            EditorUtility.SetDirty(ctrl); AssetDatabase.SaveAssets();
            log.AppendLine("Controller: states Idle, Walk, Run, SitIdle (base) + None, Wave (Arm layer); parameters Speed, Seated, Wave");
            return ctrl;
        }

        static void CheckAvatars(StringBuilder log)
        {
            int bad = 0;
            for (int s = 0; s < PassengerNames.Slots; s++)
            {
                var av = AssetDatabase.LoadAllAssetsAtPath(FbxPath(s)).OfType<Avatar>().FirstOrDefault();
                if (av == null || !av.isValid || !av.isHuman) { bad++; log.AppendLine("INVALID AVATAR: " + FbxPath(s)); }
            }
            log.AppendLine("Humanoid avatars of the 20 Lite characters: " + (PassengerNames.Slots - bad) + " valid, " + bad + " invalid");
            if (bad > 0) throw new System.Exception("invalid avatars");
        }

        /// <summary>PROMPT_63 in one Unity run: the 20 saved passengers get the new name card (nothing else in the prefabs changes), then the HUD art and prefab.</summary>
        public static void BatchCards63()
        {
            var log = new StringBuilder(); var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            try
            {
                for (int slot = 0; slot < PassengerNames.Slots; slot++)
                {
                    string path = $"{PrefabDir}/{PassengerNames.PrefabName(slot)}.prefab"; var root = PrefabUtility.LoadPrefabContents(path); var tag = root.transform.Find("Tag");
                    foreach (var old in tag.Cast<Transform>().ToArray()) Object.DestroyImmediate(old.gameObject); var before = tag.GetComponent<WorldPlate>(); if (before != null) Object.DestroyImmediate(before); var card = WorldPlate.Build(tag.gameObject, font); card.Title.text = PassengerNames.Name(slot).ToUpperInvariant(); card.Line.text = "WAITING FOR TAXI";
                    var so = new SerializedObject(root.GetComponent<PassengerActor>()); so.FindProperty("nameText").objectReferenceValue = card.Title; so.FindProperty("card").objectReferenceValue = card; so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, path); PrefabUtility.UnloadPrefabContents(root); log.AppendLine("card: " + path);
                }
                GameplayHudBuilder.BatchUpdatePrefab(); log.AppendLine(File.ReadAllText("Logs/ui_hud_build.txt")); File.WriteAllText("Logs/p63_build.txt", "OK\n" + log);
            }
            catch (System.Exception e) { Debug.LogError("[RealDrive] PROMPT_63 build failed: " + e); File.WriteAllText("Logs/p63_build.txt", "FAILED: " + e + "\n" + log); EditorApplication.Exit(1); }
        }

        static void BuildPrefabs(AnimatorController ctrl, StringBuilder log)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            log.AppendLine("name | tris | skinned | font");
            for (int slot = 0; slot < PassengerNames.Slots; slot++)
            {
                string fbx = FbxPath(slot);
                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                var avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().First();
                var root = new GameObject(PassengerNames.PrefabName(slot));
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform); model.name = "Model";
                model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity;
                var anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
                anim.avatar = avatar; anim.runtimeAnimatorController = ctrl; anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.CullCompletely;

                var tag = new GameObject("Tag"); tag.transform.SetParent(root.transform, false); tag.transform.localPosition = new Vector3(0, 2.05f, 0);
                var card = WorldPlate.Build(tag, font); card.Title.text = PassengerNames.Name(slot).ToUpperInvariant(); card.Line.text = "WAITING FOR TAXI";   // PROMPT_63: name card (plate, name, WAITING FOR TAXI)

                var actor = root.AddComponent<PassengerActor>();
                var so = new SerializedObject(actor);
                so.FindProperty("model").objectReferenceValue = model.transform; so.FindProperty("animator").objectReferenceValue = anim;
                so.FindProperty("tag_").objectReferenceValue = tag.transform; so.FindProperty("nameText").objectReferenceValue = card.Title; so.FindProperty("card").objectReferenceValue = card;
                so.ApplyModifiedPropertiesWithoutUndo();

                string path = $"{PrefabDir}/{root.name}.prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
                int tris = 0, skinned = 0;
                foreach (var r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { skinned++; if (r.sharedMesh != null) for (int i = 0; i < r.sharedMesh.subMeshCount; i++) tris += (int)r.sharedMesh.GetIndexCount(i) / 3; }
                log.AppendLine($"{prefab.name} | {tris} | {skinned} | {(font != null ? "RussoOne" : "MISSING")}");
            }
        }
    }
}
