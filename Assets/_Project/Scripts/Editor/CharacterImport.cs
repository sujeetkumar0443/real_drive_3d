using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Imports the 20 lite characters (CrashDrive pack) as Humanoid, extracts textures and materials next to each FBX and converts the materials to URP.</summary>
    public static class CharacterImport
    {
        public const string Root = "Assets/_Project/Art/Characters";
        public static string[] AllFbx() =>
            Directory.GetFiles(Root + "/Male", "*.fbx").Concat(Directory.GetFiles(Root + "/Female", "*.fbx")).Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();

        public static string AssetsDir(string fbx) => Path.GetDirectoryName(fbx).Replace('\\', '/') + "/" + Path.GetFileNameWithoutExtension(fbx) + "_Assets";

        [MenuItem("Real Drive/Characters/Import Characters")]
        public static void Import()
        {
            var sb = new StringBuilder();
            foreach (var fbx in AllFbx())
            {
                var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                imp.importCameras = false; imp.importLights = false;
                imp.SaveAndReimport();

                string dir = AssetsDir(fbx);
                Directory.CreateDirectory(dir + "/Materials"); Directory.CreateDirectory(dir + "/Textures");
                AssetDatabase.Refresh();
                imp.ExtractTextures(dir + "/Textures");
                AssetDatabase.Refresh();
                foreach (var m in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().ToArray())
                {
                    string err = AssetDatabase.ExtractAsset(m, $"{dir}/Materials/{m.name}.mat");
                    if (!string.IsNullOrEmpty(err)) sb.AppendLine($"extract {m.name}: {err}");
                }
                AssetDatabase.WriteImportSettingsIfDirty(fbx);
                AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
                // Clips are not needed yet (driver pose comes later); the avatar is what matters. Keep default clips.
                sb.AppendLine(fbx + " imported");
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/characters_import.txt", sb.ToString());
        }

        /// <summary>One report line per FBX: rig, avatar, bones, triangles, materials and textures.</summary>
        [MenuItem("Real Drive/Characters/Inspect Characters")]
        public static void Inspect()
        {
            var sb = new StringBuilder("file | rig | avatarValid | bones | tris | verts | materials(shader,tex) | textures\n");
            long totalBytes = 0; int n = 0; long triSum = 0; long boneSum = 0;
            foreach (var fbx in AllFbx())
            {
                var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                var avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
                int tris = 0, verts = 0, bones = 0; var mats = new System.Collections.Generic.List<string>();
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh me = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (me != null) { for (int i = 0; i < me.subMeshCount; i++) tris += (int)me.GetIndexCount(i) / 3; verts += me.vertexCount; }
                    if (r is SkinnedMeshRenderer s2) bones = Math.Max(bones, s2.bones.Length);
                    foreach (var m in r.sharedMaterials) mats.Add(m == null ? "NULL" : m.name + "(" + (m.shader != null ? m.shader.name : "null") + "," + (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null ? "tex" : m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null ? "base" : "none") + ")");
                }
                int tbones = go.GetComponentsInChildren<Transform>(true).Length;
                string texs = Directory.Exists(AssetsDir(fbx) + "/Textures") ? string.Join(",", Directory.GetFiles(AssetsDir(fbx) + "/Textures").Where(f => !f.EndsWith(".meta")).Select(f => Path.GetFileName(f) + ":" + new FileInfo(f).Length / 1024 + "KB")) : "-";
                sb.AppendLine($"{Path.GetFileName(fbx)} | {imp.animationType} | {(avatar != null ? avatar.isValid + "/human=" + avatar.isHuman : "none")} | skin={bones} transforms={tbones} | {tris} | {verts} | {string.Join(";", mats)} | {texs}");
                totalBytes += new FileInfo(fbx).Length; n++; triSum += tris; boneSum += bones;
            }
            sb.AppendLine($"count={n} avgTris={(n > 0 ? triSum / n : 0)} avgSkinBones={(n > 0 ? boneSum / n : 0)} fbxTotalMB={totalBytes / 1048576f:F1}");
            File.WriteAllText("Logs/characters_inspect.txt", sb.ToString());
        }
    }

    [InitializeOnLoad]
    static class CharacterFlags
    {
        static double _next;
        static CharacterFlags() { EditorApplication.update += Poll; }
        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_characters.flag";
            if (!File.Exists(flag)) return;
            string what = File.ReadAllText(flag); File.Delete(flag);
            try
            {
                foreach (var w in what.Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (w == "import") CharacterImport.Import();
                    else if (w == "inspect") CharacterImport.Inspect();
                    else if (w == "materials") CharacterMaterials.Convert();
                    else if (w == "library") CharacterLibraryBuilder.Build();
                    else if (w == "bake") CharacterPortraits.Bake();
                    else if (w == "sheet") CharacterPortraits.ContactSheet();
                }
                File.WriteAllText("Logs/characters_done.txt", what + " ok rev" + CharacterPortraits.Rev + " " + DateTime.Now);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] characters tool failed: " + e); File.WriteAllText("Logs/characters_error.txt", e.ToString()); }
        }
    }
}
