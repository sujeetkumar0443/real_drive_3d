using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Makes the extracted character materials URP/Lit (opaque with alpha-clip for hair and lashes, no blending) and sets the atlas texture import for mobile.</summary>
    public static class CharacterMaterials
    {
        [MenuItem("Real Drive/Characters/Convert Character Materials")]
        public static void Convert()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new System.Exception("URP/Lit shader not found");
            var sb = new StringBuilder();
            foreach (var fbx in CharacterImport.AllFbx())
            {
                string dir = CharacterImport.AssetsDir(fbx);
                string texPath = Directory.GetFiles(dir + "/Textures").Select(f => f.Replace('\\', '/')).FirstOrDefault(f => f.EndsWith(".png"));
                if (texPath == null) { sb.AppendLine("NO TEXTURE " + fbx); continue; }
                var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
                ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.alphaIsTransparency = true; ti.mipmapEnabled = true;
                ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.Compressed; ti.npotScale = TextureImporterNPOTScale.None;
                var android = ti.GetPlatformTextureSettings("Android"); android.overridden = true; android.maxTextureSize = 1024; android.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(android);
                ti.SaveAndReimport();
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                foreach (var mp in Directory.GetFiles(dir + "/Materials", "*.mat").Select(f => f.Replace('\\', '/')))
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    m.shader = lit;
                    m.SetFloat("_Surface", 0f); m.SetFloat("_Blend", 0f); m.SetFloat("_ZWrite", 1f);
                    m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex); m.SetColor("_BaseColor", Color.white); m.SetColor("_Color", Color.white);
                    m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
                    m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.25f); m.SetFloat("_SpecularHighlights", 1f); m.SetFloat("_EnvironmentReflections", 0f);
                    m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    EditorUtility.SetDirty(m);
                    sb.AppendLine($"{mp}: {m.shader.name}, tex {tex.width}x{tex.height}");
                }
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/characters_materials.txt", sb.ToString());
        }
    }
}
