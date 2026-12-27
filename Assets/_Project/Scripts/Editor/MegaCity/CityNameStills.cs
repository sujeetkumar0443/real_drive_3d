using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_59 step 3: finds where every covered sign of the city pack stands in World_MegaCity and takes a day and a night still of it. A sign is a rectangle in a picture (pixels from the top-left corner, as in Tools/CityNames);
    /// the triangle that shows the middle of that rectangle gives its place, size and direction. The scene is not saved. Env RD_NAMES = name prefix of the stills ("before" / "after"). Batch: -executeMethod RealDrive.EditorTools.CityNameStills.RenderBatch
    /// </summary>
    public static class CityNameStills
    {
        sealed class Sign { public string name, texture; public Rect r; public Sign(string n, string t, float x0, float y0, float x1, float y1, float w, float h) { name = n; texture = t; r = Rect.MinMaxRect(x0 / w, 1f - y1 / h, x1 / w, 1f - y0 / h); } }
        struct Place { public Vector3 pos, normal; public float width; }

        static readonly Sign[] Signs =
        {
            new Sign("tower08", "Building08_D", 270, 44, 556, 106, 862, 1825), new Sign("tower10", "Building10_D", 305, 48, 625, 118, 2048, 2048),
            new Sign("house_drinks", "Houses", 594, 62, 677, 84, 1024, 1024), new Sign("house_garage", "Houses", 512, 117, 565, 167, 1024, 1024), new Sign("house_wagon", "Houses", 718, 280, 752, 305, 1024, 1024), new Sign("house_door", "Houses", 262, 420, 376, 443, 1024, 1024),
            new Sign("market_strip", "Market_Texture", 1421, 1512, 2038, 1590, 2048, 2048), new Sign("market_sign", "Market_Texture", 1645, 1604, 1873, 1696, 2048, 2048), new Sign("market_logo", "Market_Texture", 92, 545, 153, 626, 2048, 2048), new Sign("market_stickers", "Market_Texture", 975, 1880, 1022, 2028, 2048, 2048), new Sign("market_posters", "Market_Texture", 1412, 1684, 1585, 1965, 2048, 2048), new Sign("market_window", "Market_Texture", 1628, 1747, 1980, 2036, 2048, 2048),
            new Sign("train_a", "Props_Tex", 1866, 1256, 1902, 1446, 2048, 2048), new Sign("train_b", "Props_Tex", 1866, 1494, 1902, 1664, 2048, 2048), new Sign("icecream", "Props_Tex", 525, 1575, 635, 1610, 2048, 2048),
            new Sign("fuel1_sign", "Pump_Texture", 1086, 55, 1984, 1395, 2048, 2048), new Sign("fuel1_pump", "Pump_Texture", 14, 779, 584, 1715, 2048, 2048), new Sign("fuel2_sign", "Pump_Texture 1", 1086, 55, 1984, 1395, 2048, 2048), new Sign("fuel2_pump", "Pump_Texture 1", 14, 779, 584, 1715, 2048, 2048),
            new Sign("school", "School_Tex", 345, 252, 680, 316, 2048, 2048), new Sign("wash", "WashStation_Tex", 387, 34, 636, 274, 1024, 1024),
            new Sign("showroom_a", "Showroom_Tex", 0, 719, 121, 810, 1024, 1024), new Sign("showroom_b", "Showroom_Tex", 121, 719, 245, 810, 1024, 1024), new Sign("showroom_c", "Showroom_Tex", 248, 717, 391, 808, 1024, 1024), new Sign("showroom_d", "Showroom_Tex", 394, 797, 541, 898, 1024, 1024),
            new Sign("shop_fashion", "BrandShops", 1277, 41, 1971, 110, 2048, 2048), new Sign("shop_shoes", "BrandShops", 343, 127, 526, 172, 2048, 2048), new Sign("shop_red", "BrandShops", 900, 17, 1040, 100, 2048, 2048),
            new Sign("row_homes", "ZooBuilding_Tex", 0, 108, 150, 143, 2048, 2048), new Sign("row_haircuts", "ZooBuilding_Tex", 153, 110, 307, 137, 2048, 2048), new Sign("row_red", "ZooBuilding_Tex", 900, 17, 1024, 100, 2048, 2048), new Sign("row_pub", "ZooBuilding_Tex", 470, 104, 606, 129, 2048, 2048),
            new Sign("old_market", "Houses02_Tex", 62, 1890, 255, 1950, 2048, 2048), new Sign("old_salon", "Houses02_Tex", 428, 1890, 624, 1920, 2048, 2048),
            new Sign("garage_posters", "GarageBuilding", 797, 1808, 1090, 1956, 2048, 2048), new Sign("garage_race", "GarageBuilding", 1059, 195, 1251, 372, 2048, 2048), new Sign("garage_sheet", "GarageBuilding", 1597, 1930, 1637, 1945, 2048, 2048),
        };

        public static void RenderBatch()
        {
            try
            {
                string prefix = Environment.GetEnvironmentVariable("RD_NAMES"); if (string.IsNullOrEmpty(prefix)) prefix = "after";
                EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms();
                var found = Signs.ToDictionary(s => s.name, s => new List<Place>()); var mats = new Dictionary<string, Material>(); var log = new StringBuilder("sign | places in the city | shown place | width in metres | camera\n"); var shots = new StringBuilder();
                foreach (var m in AssetDatabase.LoadAllAssetsAtPath(MegaCityBuilder.MeshPath).OfType<Mesh>().OrderBy(m => m.name, StringComparer.Ordinal))
                {
                    var p = m.name.Split('_'); if (p.Length < 4) continue; string material = string.Join("_", p, 1, p.Length - 3);
                    if (!mats.TryGetValue(material, out var mat)) mats[material] = mat = AssetDatabase.LoadAssetAtPath<Material>($"{MegaCityMaterials.Dir}/{material}.mat"); if (mat == null || !mat.HasProperty("_BaseMap")) continue;
                    var tex = mat.GetTexture("_BaseMap"); if (tex == null) continue; var mine = Signs.Where(s => s.texture == tex.name).ToArray(); if (mine.Length > 0) Collect(m, mat, mine, found);
                }
                string F(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1:0.00},{2:0.00}", v.x, v.y, v.z);
                foreach (var s in Signs)
                {
                    var list = found[s.name].OrderBy(q => q.pos.y > 25f ? 1 : 0).ThenByDescending(q => q.width).ToList(); if (list.Count == 0) { log.AppendLine($"{s.name} | 0 | not used in the city"); continue; }
                    bool ok = false; Vector3 eye = default; Place shown = default;
                    foreach (var q in list.Take(60)) { if (Eye(q, out eye)) { shown = q; ok = true; break; } }
                    if (!ok) { shown = list[0]; eye = shown.pos + shown.normal * Mathf.Max(4f, shown.width * 1.6f); }
                    log.AppendLine($"{s.name} | {list.Count} | {F(shown.pos)} | {shown.width:0.0} | {F(eye)}{(ok ? "" : " (no free view found)")}");
                    foreach (var (hour, when) in new[] { (12, "day"), (22, "night") }) shots.AppendLine($"p59_names_{prefix}_{s.name}_{when}|{F(eye)}|{F(shown.pos)}|50|{hour}|960|540|");
                }
                File.WriteAllText($"Logs/p59_names_places_{prefix}.txt", log.ToString()); File.WriteAllText(MegaCityStills.ShotFile, shots.ToString()); MegaCityStills.Render(); EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] name stills failed: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>A free place for the camera in front of the sign: straight on, else from the side, else closer.</summary>
        static bool Eye(Place q, out Vector3 eye)
        {
            foreach (float far in new[] { 1.6f, 1.1f, 0.8f }) foreach (float turn in new[] { 0f, 25f, -25f, 45f, -45f })
                {
                    var dir = Quaternion.AngleAxis(turn, Vector3.up) * q.normal; eye = q.pos + dir * Mathf.Max(3f, q.width * far); if (eye.y < 1.2f) eye.y = 1.2f;
                    if (Physics.CheckSphere(eye, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue; var to = q.pos - eye; if (!Physics.Raycast(eye, to.normalized, to.magnitude - 0.6f, ~0, QueryTriggerInteraction.Ignore)) return true;
                }
            eye = default; return false;
        }

        static void Collect(Mesh mesh, Material mat, Sign[] signs, Dictionary<string, List<Place>> found)
        {
            var (v, n, uv, sub) = CityMeshBaker<int>.Read(mesh); Vector2 scale = mat.GetTextureScale("_BaseMap"), offset = mat.GetTextureOffset("_BaseMap");
            foreach (var t in sub) for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int ia = t[i], ib = t[i + 1], ic = t[i + 2]; Vector2 a = Vector2.Scale(uv[ia], scale) + offset, b = Vector2.Scale(uv[ib], scale) + offset, c = Vector2.Scale(uv[ic], scale) + offset; float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y); if (Mathf.Abs(area) < 1e-9f) continue;
                    float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), y0 = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), y1 = Mathf.Max(a.y, Mathf.Max(b.y, c.y)); if (x1 - x0 > 40f || y1 - y0 > 40f) continue;
                    foreach (var s in signs)
                    {
                        var mid = s.r.center;
                        for (int ox = Mathf.CeilToInt(x0 - mid.x); ox <= Mathf.FloorToInt(x1 - mid.x); ox++) for (int oy = Mathf.CeilToInt(y0 - mid.y); oy <= Mathf.FloorToInt(y1 - mid.y); oy++)
                            {
                                Vector2 q = mid + new Vector2(ox, oy); float wb = ((q.x - a.x) * (c.y - a.y) - (c.x - a.x) * (q.y - a.y)) / area, wc = ((b.x - a.x) * (q.y - a.y) - (q.x - a.x) * (b.y - a.y)) / area; if (wb < 0f || wc < 0f || wb + wc > 1f) continue;
                                Vector3 e1 = v[ib] - v[ia], e2 = v[ic] - v[ia]; Vector3 du = (e1 * (c.y - a.y) - e2 * (b.y - a.y)) / area, dv = (e2 * (b.x - a.x) - e1 * (c.x - a.x)) / area; var normal = (n[ia] + n[ib] + n[ic]).normalized; if (normal.sqrMagnitude < 0.5f) continue;
                                found[s.name].Add(new Place { pos = v[ia] + e1 * wb + e2 * wc, normal = normal, width = Mathf.Max((du * s.r.width).magnitude, (dv * s.r.height).magnitude) });
                            }
                    }
                }
        }
    }
}
