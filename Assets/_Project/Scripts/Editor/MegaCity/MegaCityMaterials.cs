using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_55 step 2: one game material per pack material, on the two city shaders (CityLit, CityCutout). Everything visible is copied from the maker's material (texture, tiling, offset, colour, smoothness, metallic, day
    /// emission); the emission of the matching Materials_Nights material is added on the same material and faded in by _RDNight. The pack's own files are not changed.
    /// </summary>
    public static class MegaCityMaterials
    {
        public const string Dir = "Assets/_Project/Materials/MegaCity", Pack = MegaCityInspector.PackRoot;

        /// <summary>Night partners whose name does not follow the rules (found by comparing the same objects in Day_URP and Night_URP).</summary>
        static readonly Dictionary<string, string> NightOf = new Dictionary<string, string>
        {
            { "Building08_Mat", "Materials_Nights/SkyScrapper/Building08_02_Mat 1.mat" }, { "Building08_Mat 1", "Materials_Nights/SkyScrapper/Building08_02_Mat 1.mat" },
            { "Building13_Mat", "Materials_Nights/SkyScrapper/Building13_Mat.mat" },
            { "Billboard_Mat_Day", "Models/SignBoard/Billboard_Mat.mat" }, { "Billboard_Mat 1", "Models/SignBoard/Billboard_Mat 2.mat" }, { "Signboard01_Day", "Models/SignBoard/Signboard01_Mat.mat" },
        };

        static readonly Dictionary<Material, Material> Cache = new Dictionary<Material, Material>();
        public static void Reset() { Cache.Clear(); Directory.CreateDirectory(Dir); }
        public static IEnumerable<KeyValuePair<Material, Material>> All => Cache;

        public static bool IsCutout(Material m) => m.shader.name.StartsWith("Mobile/Particles") || m.shader.name.Contains("Double") || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f);

        public static Material Night(Material day)
        {
            string path = NightOf.TryGetValue(day.name, out var special) ? Pack + "/" + special : null;
            foreach (var p in new[] { path, $"{Pack}/Materials_Nights/{day.name}.mat", $"{Pack}/Materials_Nights/{day.name} 1.mat", $"{Pack}/Materials_Nights/SkyScrapper/{day.name} 1.mat" })
                if (p != null && File.Exists(p)) return AssetDatabase.LoadAssetAtPath<Material>(p);
            return null;
        }

        static bool Emits(Material m) => m != null && m.HasProperty("_EmissionMap") && m.IsKeywordEnabled("_EMISSION");
        static float Get(Material m, string p) => m.HasProperty(p) ? m.GetFloat(p) : 0f;

        public static Material For(Material src)
        {
            if (src == null) throw new InvalidOperationException("missing material");
            if (Cache.TryGetValue(src, out var done)) return done;
            string srcPath = AssetDatabase.GetAssetPath(src);
            bool nightSource = srcPath.Contains("/Materials_Nights/");
            string path = $"{Dir}/{src.name}{(nightSource ? "_N" : "")}.mat";
            bool cut = IsCutout(src);
            var shader = Shader.Find(cut ? "RealDrive/CityCutout" : "RealDrive/CityLit");
            if (shader == null) throw new InvalidOperationException("city shader missing (compile error?)");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            bool urp = src.HasProperty("_BaseMap"); string map = urp ? "_BaseMap" : "_MainTex";
            m.SetTexture("_BaseMap", src.GetTexture(map)); m.SetTextureScale("_BaseMap", src.GetTextureScale(map)); m.SetTextureOffset("_BaseMap", src.GetTextureOffset(map));
            m.SetColor("_BaseColor", src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
            bool simple = src.shader.name.Contains("Simple Lit");
            m.SetFloat("_Smoothness", simple ? 0f : Get(src, "_Smoothness")); m.SetFloat("_Metallic", simple ? 0f : Get(src, "_Metallic"));   // Simple Lit without the specular keyword has no highlight
            m.SetFloat("_Cutoff", src.HasProperty("_Cutoff") ? src.GetFloat("_Cutoff") : 0.5f);
            var night = nightSource ? src : Night(src);
            Texture em = null; Color nightColour = Color.black, dayColour = Color.black;
            if (Emits(src)) { em = src.GetTexture("_EmissionMap"); dayColour = src.GetColor("_EmissionColor"); }
            if (Emits(night)) { if (night.GetTexture("_EmissionMap") != null) em = night.GetTexture("_EmissionMap"); nightColour = night.GetColor("_EmissionColor"); }
            m.SetTexture("_EmissionMap", em); m.SetColor("_EmissionColor", em != null ? nightColour : Color.black); m.SetColor("_DayEmission", em != null && !nightSource ? dayColour : Color.black);
            m.enableInstancing = false; m.renderQueue = cut ? 2460 : 2010;   // after the game's own opaque objects, so the city is drawn in one run
            EditorUtility.SetDirty(m);
            Cache[src] = m;
            return m;
        }

        /// <summary>Android settings of every pack texture the city uses (ASTC, mipmaps, not readable, size by kind).</summary>
        public static int FixTextures(IEnumerable<Material> mats)
        {
            int n = 0;
            foreach (var tex in mats.SelectMany(m => new[] { (m.GetTexture("_BaseMap"), false), (m.GetTexture("_EmissionMap"), true) }).Where(t => t.Item1 != null).GroupBy(t => t.Item1).Select(g => (g.Key, em: g.All(x => x.Item2))))
            {
                string p = AssetDatabase.GetAssetPath(tex.Key);
                if (!p.StartsWith(Pack) || !(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                var s = ti.GetPlatformTextureSettings("Android");
                if (s.overridden && ti.mipmapEnabled && !ti.isReadable) continue;
                s.overridden = true; s.format = TextureImporterFormat.ASTC_6x6; s.maxTextureSize = tex.em ? 512 : 1024; ti.mipmapEnabled = true; ti.isReadable = false;
                ti.SetPlatformTextureSettings(s); ti.SaveAndReimport(); n++;
            }
            return n;
        }
    }
}
