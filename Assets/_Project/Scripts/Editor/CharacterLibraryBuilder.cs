using System.IO;
using System.Linq;
using RealDrive.Core;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Builds the 20 driver prefabs (Animator + humanoid avatar, no controller) and Resources/CharacterLibrary.asset. Existing portraits are re-linked.</summary>
    public static class CharacterLibraryBuilder
    {
        public const string PrefabDir = "Assets/_Project/Prefabs/Characters";
        public const string AssetPath = "Assets/_Project/Resources/CharacterLibrary.asset";
        public const string PortraitDir = "Assets/_Project/Art/Characters/Portraits";

        public static string FbxPath(Gender g, int i) => g == Gender.Female ? $"{CharacterImport.Root}/Female/Char_F{i + 1:00}_Lite.fbx" : $"{CharacterImport.Root}/Male/Char_{i + 1:00}_Lite.fbx";
        public static string PrefabName(Gender g, int i) => (g == Gender.Female ? "Driver_F" : "Driver_M") + (i + 1).ToString("00");
        public static string PortraitPath(Gender g, int i) => $"{PortraitDir}/Portrait_{(g == Gender.Female ? "F" : "M")}{i + 1:00}.png";

        [MenuItem("Real Drive/Characters/Build Character Library")]
        public static void Build()
        {
            Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory("Assets/_Project/Resources");
            var lib = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(AssetPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<CharacterLibrary>(); AssetDatabase.CreateAsset(lib, AssetPath); }
            lib.male = new CharacterEntry[CharacterLibrary.LooksPerGender]; lib.female = new CharacterEntry[CharacterLibrary.LooksPerGender];
            foreach (var g in new[] { Gender.Male, Gender.Female })
                for (int i = 0; i < CharacterLibrary.LooksPerGender; i++)
                {
                    string fbx = FbxPath(g, i);
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                    var avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
                    if (model == null || avatar == null) throw new System.Exception("missing model or avatar: " + fbx);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                    go.name = PrefabName(g, i);
                    var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
                    anim.avatar = avatar; anim.runtimeAnimatorController = null; anim.applyRootMotion = false;
                    var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{go.name}.prefab");
                    Object.DestroyImmediate(go);
                    var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(PortraitPath(g, i));
                    var e = new CharacterEntry { displayName = "DRIVER " + (i + 1), prefab = prefab, portrait = portrait };
                    (g == Gender.Female ? lib.female : lib.male)[i] = e;
                }
            EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
        }

        /// <summary>Re-links the baked portrait sprites into the existing library.</summary>
        public static void LinkPortraits()
        {
            var lib = AssetDatabase.LoadAssetAtPath<CharacterLibrary>(AssetPath);
            if (lib == null) throw new System.Exception("library missing: run Build Character Library");
            foreach (var g in new[] { Gender.Male, Gender.Female })
                for (int i = 0; i < CharacterLibrary.LooksPerGender; i++) lib.Group(g)[i].portrait = AssetDatabase.LoadAssetAtPath<Sprite>(PortraitPath(g, i));
            EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
        }
    }
}
