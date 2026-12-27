using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Puts the pictures of the gameplay HUD on three shared pages (Art/UI/Hud/hud_atlas_0.png to _2.png), so the HUD needs a handful of draw calls instead of one per picture. The source pictures stay as they are; run "Build Gameplay HUD"
    /// after changing one. A plain baked sheet and not a SpriteAtlas asset: sprite packing is switched off in this project (EditorSettings), and switching it on would also change every menu that uses the UI kit.
    /// Every picture keeps its imported size, border and pivot, so it is sampled exactly as before; its edge pixels are repeated one compression block outwards. Page 0 = always on screen,
    /// page 1 = mission parts, steering arrows and the rare faces and pins (both ASTC 6x6 like the sources, tight sprites), page 2 = map box and digital speedometer (PROMPT_64; ASTC 4x4 and full-rect sprites like its sources; the kind of sprite is set per texture and
    /// decides on fractions of a pixel in the placement).
    /// </summary>
    public static class HudAtlasBuilder
    {
        public const string Dir = "Assets/_Project/Art/UI/Hud";
        public const int SpeedometerPage = 2;
        /// <summary>The compression block of a page. Every picture starts on a block corner, so its blocks hold the same pixels as in its own texture and it compresses to the same result. Also the width of the repeated edge.</summary>
        static int BlockOf(int page) => page == SpeedometerPage ? 4 : 6;
        /// <summary>Width, height of a page.</summary>
        static Vector2Int SizeOf(int page) => page == SpeedometerPage ? new Vector2Int(1024, 1024) : new Vector2Int(2048, 2048);
        public static string PagePath(int page) => $"{Dir}/hud_atlas_{page}.png";

        sealed class Item { public string name; public Sprite source; public int w, h, x, y; public Color32[] px; public Vector4 border; public Vector2 pivot; }

        /// <summary>Writes both pages and returns the packed sprites (same names as the sources).</summary>
        public static Sprite[] Build(IReadOnlyList<Sprite>[] pages, System.Text.StringBuilder log)
        {
            var result = new List<Sprite>();
            for (int p = 0; p < pages.Length; p++)
            {
                var items = new List<Item>();
                foreach (var s in pages[p]) if (s != null) items.Add(Read(s));
                items.Sort((a, b) => a.h != b.h ? b.h.CompareTo(a.h) : a.w != b.w ? b.w.CompareTo(a.w) : string.CompareOrdinal(a.name, b.name));
                Place(items, p);
                var size = SizeOf(p); int pad = BlockOf(p); var sheet = new Color32[size.x * size.y]; long used = 0;
                foreach (var it in items)
                {
                    used += it.w * it.h;
                    for (int y = -pad; y < it.h + pad; y++)
                        for (int x = -pad; x < it.w + pad; x++)
                            sheet[(it.y + y) * size.x + it.x + x] = it.px[Mathf.Clamp(y, 0, it.h - 1) * it.w + Mathf.Clamp(x, 0, it.w - 1)];
                }
                var tex = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false); tex.SetPixels32(sheet);
                File.WriteAllBytes(PagePath(p), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                Import(p, items);
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(PagePath(p))) if (o is Sprite s) result.Add(s);
                log.AppendLine($"hud atlas page {p}: {items.Count} pictures, {used * 100 / ((long)size.x * size.y)}% used");
            }
            return result.ToArray();
        }

        /// <summary>The picture as its own importer delivers it (same size limit, same colour fill under transparent pixels) but without compression, so nothing is compressed twice.</summary>
        static Item Read(Sprite s)
        {
            string path = AssetDatabase.GetAssetPath(s), tmp = Dir + "/_atlas_tmp.png";
            File.Copy(path, tmp, true); AssetDatabase.ImportAsset(tmp, ImportAssetOptions.ForceUpdate);
            try
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(tmp);
                imp.textureType = TextureImporterType.Sprite; imp.mipmapEnabled = false; imp.alphaIsTransparency = true; imp.sRGBTexture = true; imp.npotScale = TextureImporterNPOTScale.None;
                imp.isReadable = true; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.maxTextureSize = Mathf.Max(s.texture.width, s.texture.height) > 512 ? 1024 : 512; imp.SaveAndReimport();
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(tmp);
                if (t.width != s.texture.width || t.height != s.texture.height) throw new Exception($"{path}: {t.width}x{t.height}, expected {s.texture.width}x{s.texture.height}");
                return new Item { name = s.name, source = s, w = t.width, h = t.height, px = t.GetPixels32(), border = s.border, pivot = new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height) };
            }
            finally { AssetDatabase.DeleteAsset(tmp); }
        }

        /// <summary>Skyline packing on the grid of the compression blocks.</summary>
        static void Place(List<Item> items, int page)
        {
            int cell = BlockOf(page), n = SizeOf(page).x / cell, rows = SizeOf(page).y / cell; var sky = new int[n];
            foreach (var it in items)
            {
                int w = (it.w + 3 * cell - 1) / cell, h = (it.h + 3 * cell - 1) / cell, best = int.MaxValue, at = -1;
                for (int x = 0; x + w <= n; x++)
                {
                    int top = 0; for (int i = 0; i < w; i++) top = Mathf.Max(top, sky[x + i]);
                    if (top < best) { best = top; at = x; }
                }
                if (at < 0 || best + h > rows) throw new Exception($"hud atlas page {page} is full at {it.name}");
                for (int i = 0; i < w; i++) sky[at + i] = best + h;
                it.x = (at + 1) * cell; it.y = (best + 1) * cell;
            }
        }

        /// <summary>Logs/hud_atlas_check.txt: how Image will place each picture (padding and uv size in pixels), source against atlas copy.</summary>
        public static string Check(IReadOnlyList<Sprite>[] pages, Sprite[] packed)
        {
            var sb = new System.Text.StringBuilder(); int bad = 0;
            foreach (var page in pages) foreach (var s in page)
            {
                if (s == null) continue;
                var a = Array.Find(packed, q => q.name == s.name);
                string D(Sprite q) { var pad = UnityEngine.Sprites.DataUtility.GetPadding(q); var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(q); float w = q.texture.width, h = q.texture.height; return $"rect {q.rect.width}x{q.rect.height} pad {pad.x:0.00},{pad.y:0.00},{pad.z:0.00},{pad.w:0.00} uv {uv.x * w - q.rect.x:0.00},{uv.y * h - q.rect.y:0.00},{uv.z * w - q.rect.x:0.00},{uv.w * h - q.rect.y:0.00} border {q.border}"; }
                bool same = D(s) == D(a); if (!same) bad++;
                sb.AppendLine($"{(same ? "same" : "DIFF")} {s.name}\n   {D(s)}\n   {D(a)}");
            }
            sb.AppendLine("different: " + bad); File.WriteAllText("Logs/hud_atlas_check.txt", sb.ToString()); return "different placement: " + bad;
        }

        static void Import(int page, List<Item> items)
        {
            string path = PagePath(page);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Multiple; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false; imp.isReadable = false;
            imp.alphaIsTransparency = false;   // the sources already have it
            imp.sRGBTexture = true; imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.maxTextureSize = 2048; imp.textureCompression = page == SpeedometerPage ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = page == SpeedometerPage ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6, compressionQuality = page == SpeedometerPage ? 100 : 50 });
            var settings = new TextureImporterSettings(); imp.ReadTextureSettings(settings); settings.spriteMeshType = page == SpeedometerPage ? SpriteMeshType.FullRect : SpriteMeshType.Tight; settings.spriteGenerateFallbackPhysicsShape = false; imp.SetTextureSettings(settings);
            var so = new SerializedObject(imp); var list = so.FindProperty("m_SpriteSheet.m_Sprites"); list.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i]; var e = list.GetArrayElementAtIndex(i); var hash = Hash128.Compute("hud_atlas/" + it.name).ToString();
                e.FindPropertyRelative("m_Name").stringValue = it.name;
                e.FindPropertyRelative("m_Rect").rectValue = new Rect(it.x, it.y, it.w, it.h);
                e.FindPropertyRelative("m_Alignment").intValue = (int)SpriteAlignment.Custom;
                e.FindPropertyRelative("m_Pivot").vector2Value = it.pivot;
                e.FindPropertyRelative("m_Border").vector4Value = it.border;
                e.FindPropertyRelative("m_SpriteID").stringValue = hash;
                e.FindPropertyRelative("m_InternalID").longValue = Convert.ToInt64(hash.Substring(0, 15), 16);   // the same id on every rebuild, so references stay valid
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            imp.SaveAndReimport();
        }
    }
}
