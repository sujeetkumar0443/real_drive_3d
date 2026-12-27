using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Traffic;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_48: computes the 12 lamp patches of every car from its mesh (rays from outside onto the body, so nothing floats) and writes Resources/CarLightCatalog plus
    /// Documentation/CarLightsAudit.md. One general rule; <see cref="Overrides"/> only for cars where the automatic anchors looked wrong in the stills.
    /// Batch: -executeMethod RealDrive.EditorTools.CarLightBuilder.RunBatch
    /// </summary>
    public static class CarLightBuilder
    {
        public const string CatalogPath = "Assets/_Project/Resources/CarLightCatalog.asset";
        const string MaterialPath = "Assets/_Project/Materials/Vehicle/CarLamp.mat";
        const string KeeperPath = "Assets/_Project/Materials/Vehicle/CarLensEmissionVariant.mat";
        const float Lift = 0.014f;

        /// <summary>Per-car corrections in metres (x is outward, mirrored per side).</summary>
        public struct Override
        {
            public Vector2 head, tail;          // (x outward, y up) added to the automatic anchor
            public Vector2 front, rear;         // same for the front / rear indicators
            public Vector2 side;                // (z forward, y up) for the side repeater
        }

        public static readonly Dictionary<string, Override> Overrides = new Dictionary<string, Override>();

        sealed class Body
        {
            public readonly List<Vector3> tris = new List<Vector3>();       // 3 per triangle, car space
            public readonly List<Vector3> head = new List<Vector3>(), tail = new List<Vector3>();
            public Bounds bounds;
        }

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("[RealDrive] CarLightBuilder failed: " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Vehicles/Build car light layouts (PROMPT_48)")]
        public static void Run()
        {
            Directory.CreateDirectory("Assets/_Project/Resources"); Directory.CreateDirectory("Documentation"); Directory.CreateDirectory("Logs");
            var layouts = new List<CarLightLayout>();
            var rows = new StringBuilder();
            var log = new StringBuilder();
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { TrafficCarBuilder.PrefabDir });
            foreach (var path in guids.Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal))
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var tm = root.GetComponent<TrafficCarModel>();
                    if (tm == null) continue;
                    var layout = Build(root, tm, log, out string headNote, out string tailNote, out string indicatorNote);
                    layouts.Add(layout);
                    rows.AppendLine($"| {tm.modelId} | {headNote} | {tailNote} | {indicatorNote} | none | none | none | {(layout.Complete ? "12 / 12 lamps" : layout.lamps.Length + " / 12 lamps")}{(Overrides.ContainsKey(tm.modelId) ? ", override" : "")} |");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }

            var shader = Shader.Find("RealDrive/CarLamp");
            if (shader == null) throw new InvalidOperationException("RealDrive/CarLamp shader not found");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null) { Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath)); mat = new Material(shader); AssetDatabase.CreateAsset(mat, MaterialPath); }
            mat.shader = shader;
            var cat = AssetDatabase.LoadAssetAtPath<CarLightCatalog>(CatalogPath);
            if (cat == null) { cat = ScriptableObject.CreateInstance<CarLightCatalog>(); AssetDatabase.CreateAsset(cat, CatalogPath); }
            var keeper = AssetDatabase.LoadAssetAtPath<Material>(KeeperPath);
            if (keeper == null) { keeper = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(keeper, KeeperPath); }
            // the emission colour must not be black, or Unity drops the keyword when the material is saved
            keeper.SetColor("_EmissionColor", Color.white); keeper.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; keeper.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(keeper);
            cat.lensVariantKeeper = keeper;
            cat.lampMaterial = mat; cat.cars = layouts.ToArray();
            EditorUtility.SetDirty(cat); EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            WriteAudit(rows.ToString(), layouts.Count);
            File.WriteAllText("Logs/car_lights48.txt", log.ToString());
            Debug.Log($"[RealDrive] Car light layouts built: {layouts.Count}\n" + log);
        }

        static void WriteAudit(string rows, int count)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Car lights audit (PROMPT_48)");
            sb.AppendLine();
            sb.AppendLine("Generated by `Real Drive > Vehicles > Build car light layouts`. \"Before\" columns describe the game before PROMPT_48.");
            sb.AppendLine();
            sb.AppendLine("## Why the side lights did not work on any car");
            sb.AppendLine("0. **Root cause in the models:** most source models do have indicator lenses (nodes named *Blinkers*), but `TrafficCarBuilder.Pick` gave them dark plastic and merged them into the body mesh, so there was no separate part to switch on.");
            sb.AppendLine("1. **Player cars:** `PlayerCarBuilder` gave every car two empty indicator groups (`new LightGroup(), new LightGroup()`). The blink logic and the HUD pads ran, but there was nothing to draw.");
            sb.AppendLine("2. **Traffic cars:** `TrafficCar.SetLights` only knew head and brake lights. There was no indicator state and no indicator geometry.");
            sb.AppendLine("3. **Models:** see the column \"indicator lenses in the source model\".");
            sb.AppendLine("4. **Far LOD and batched cars:** the far meshes only carried head / brake codes, which glowed at night in the shader and ignored braking (and lit parked cars' headlights).");
            sb.AppendLine("5. **Side marker lamps:** the game had none. Parking lights did not exist either.");
            sb.AppendLine("6. **Lens glow:** the saved lens materials had lost URP Lit's `_EMISSION` keyword (their emission colour was black when saved), so changing the colour at run time did nothing: no head or brake lens ever lit on a full-detail car.");
            sb.AppendLine();
            sb.AppendLine("Fix: one data-driven layout of 12 lamps per car (`CarLightCatalog`), all lit lamps of all cars drawn as one mesh (`CarLampBatcher`), and `_EMISSION` enabled on the lens copies (variant kept by `CarLensEmissionVariant.mat`).");
            sb.AppendLine();
            sb.AppendLine($"## Per car ({count})");
            sb.AppendLine();
            sb.AppendLine("\"own lens mesh\" = the model has a head / tail lens part (it anchors the lamp). Side marker and parking lamps did not exist on any car before.");
            sb.AppendLine();
            sb.AppendLine("| car | head light (before) | tail light (before) | indicator lenses in the source model | front ind. before | rear ind. before | side ind. before | after |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");
            sb.Append(rows);
            sb.AppendLine();
            sb.AppendLine("Reverse lamps before: two placeholder quads placed from the tail lens bounds (player cars only). Now part of the layout.");
            File.WriteAllText("Documentation/CarLightsAudit.md", sb.ToString());
        }

        // ------------------------------------------------------------------ one car

        static Body Collect(GameObject root)
        {
            var body = new Body();
            var toRoot = root.transform.worldToLocalMatrix;
            bool any = false;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; if (mesh == null) continue;
                string n = mf.name;
                if (n == "Lod1" || n == "Lod2" || n == "Inside" || n.StartsWith("PLACEHOLDER")) continue;
                bool wheel = false;
                for (var t = mf.transform; t != null && t != root.transform; t = t.parent) if (t.name.StartsWith("Wheel")) wheel = true;
                if (wheel) continue;
                var m = toRoot * mf.transform.localToWorldMatrix;
                var v = mesh.vertices; var idx = mesh.triangles;
                for (int i = 0; i < idx.Length; i++)
                {
                    var p = m.MultiplyPoint3x4(v[idx[i]]);
                    body.tris.Add(p);
                    if (n == "HeadLights") body.head.Add(p);
                    if (n == "BrakeLights") body.tail.Add(p);
                    if (!any) { body.bounds = new Bounds(p, Vector3.zero); any = true; } else body.bounds.Encapsulate(p);
                }
            }
            return body;
        }

        static CarLightLayout Build(GameObject root, TrafficCarModel tm, StringBuilder log, out string headNote, out string tailNote, out string indicatorNote)
        {
            var body = Collect(root);
            var b = body.bounds;
            Overrides.TryGetValue(tm.modelId, out var ov);

            float frontZ = 0f, rearZ = 0f, radius = 0f, track = 0f; int nf = 0, nr = 0;
            foreach (var w in tm.wheels)
            {
                Vector3 p = root.transform.InverseTransformPoint(w.pivot.position);
                radius += w.radius / tm.wheels.Length; track = Mathf.Max(track, Mathf.Abs(p.x));
                if (p.z > b.center.z) { frontZ += p.z; nf++; } else { rearZ += p.z; nr++; }
            }
            frontZ = nf > 0 ? frontZ / nf : b.center.z + b.size.z * 0.3f;
            rearZ = nr > 0 ? rearZ / nr : b.center.z - b.size.z * 0.3f;

            float defY = Mathf.Clamp(radius * 2f + 0.02f, 0.45f, b.max.y * 0.55f);
            bool headLens = Lens(body.head, track, defY, out float headX, out float headY, out float headOuter);
            bool tailLens = Lens(body.tail, track, defY + 0.12f, out float tailX, out float tailY, out float tailOuter);
            headNote = body.head.Count > 0 ? "own lens mesh" : "NO lens mesh";
            tailNote = body.tail.Count > 0 ? "own lens mesh" : "NO lens mesh";

            // the source model's own indicator lenses (painted dark and merged into the body by TrafficCarBuilder) give the real positions
            var blink = TrafficCarBuilder.SourceVertices(tm.modelId, n => n.Contains("blinker"));
            var found = new List<string>();
            var lamps = new List<Lamp>();
            foreach (int side in new[] { -1, 1 })
            {
                bool left = side < 0;
                // front and rear: rays along z
                lamps.Add(End(body, left ? LampSlot.HeadL : LampSlot.HeadR, side, headX + ov.head.x, headY + ov.head.y, +1, 0.22f, 0.09f));
                lamps.Add(End(body, left ? LampSlot.TailL : LampSlot.TailR, side, tailX + ov.tail.x, tailY + ov.tail.y, -1, 0.18f, 0.10f));
                lamps.Add(End(body, left ? LampSlot.ReverseL : LampSlot.ReverseR, side, tailX * 0.62f + ov.tail.x, tailY - 0.02f + ov.tail.y, -1, 0.10f, 0.06f));
                var own = blink.Where(p => p.x * side > 0.2f).ToList();
                bool ownFront = Cluster(own.Where(p => p.z > frontZ + radius * 0.6f), out var fc);
                bool ownRear = Cluster(own.Where(p => p.z < rearZ - radius * 0.6f), out var rc);
                if (ownFront) found.Add(left ? "front L" : "front R");
                if (ownRear) found.Add(left ? "rear L" : "rear R");
                lamps.Add(End(body, left ? LampSlot.FrontLeft : LampSlot.FrontRight, side, (ownFront ? fc.x : headOuter) + ov.front.x, Mathf.Max(ownFront ? fc.y : headY - 0.10f, radius + 0.08f) + ov.front.y, +1, 0.14f, 0.08f));
                lamps.Add(End(body, left ? LampSlot.RearLeft : LampSlot.RearRight, side, (ownRear ? rc.x : tailOuter) + ov.rear.x, Mathf.Max(ownRear ? rc.y : tailY - 0.11f, radius + 0.08f) + ov.rear.y, -1, 0.14f, 0.08f));
                // side repeater: the model's own one near the front arch if it has one, else just behind the front wheel arch
                bool ownSide = Cluster(own.Where(p => Mathf.Abs(p.x) > track * 0.85f && p.z < frontZ + radius * 0.3f && p.z > frontZ - radius - 0.7f), out var sc);
                if (ownSide) found.Add(left ? "side L" : "side R");
                float z = (ownSide ? sc.z : frontZ - radius - 0.20f) + ov.side.x, y = (ownSide ? sc.y : Mathf.Min(radius * 2f + 0.06f, b.max.y * 0.55f)) + ov.side.y;
                lamps.Add(Side(body, left ? LampSlot.SideLeft : LampSlot.SideRight, side, z, y, 0.13f, 0.065f));
            }
            indicatorNote = blink.Count == 0 ? "none in the model" : found.Count == 0 ? "has some, position not usable" : "yes, painted dark: " + string.Join(", ", found);
            var layout = new CarLightLayout { modelId = tm.modelId, hasHeadLens = body.head.Count > 0, hasTailLens = body.tail.Count > 0, lamps = lamps.OrderBy(l => (int)l.slot).ToArray() };
            log.AppendLine($"{tm.modelId,-17} head lens {(headLens ? "yes" : "no "),-3} x {headX:0.00}/{headOuter:0.00} y {headY:0.00} | tail lens {(tailLens ? "yes" : "no "),-3} x {tailX:0.00}/{tailOuter:0.00} y {tailY:0.00} | front axle {frontZ:0.00} r {radius:0.00}");
            return layout;
        }

        /// <summary>Middle of a group of points: x is the mean distance from the car's centre line.</summary>
        static bool Cluster(IEnumerable<Vector3> points, out Vector3 centre)
        {
            centre = default; var list = points.ToList();
            if (list.Count == 0) return false;
            float x = 0f, minY = 1e9f, maxY = -1e9f, minZ = 1e9f, maxZ = -1e9f;
            foreach (var p in list) { x += Mathf.Abs(p.x) / list.Count; minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z); }
            centre = new Vector3(x, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
            return true;
        }

        /// <summary>Centre and outer edge of a lens pair (mirrored by |x|); falls back to typical positions from the wheel track.</summary>
        static bool Lens(List<Vector3> v, float track, float defY, out float x, out float y, out float outer)
        {
            x = track * 0.78f; y = defY; outer = track * 0.95f;
            if (v.Count == 0) return false;
            float minX = 1e9f, maxX = 0f, minY = 1e9f, maxY = -1e9f;
            foreach (var p in v)
            {
                float ax = Mathf.Abs(p.x);
                if (ax < 0.2f) continue;                      // centre-mounted pieces (third brake light) would drag the anchor inwards
                minX = Mathf.Min(minX, ax); maxX = Mathf.Max(maxX, ax); minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
            if (maxX <= 0f) return false;
            x = (Mathf.Max(minX, maxX - 0.45f) + maxX) * 0.5f;
            y = (minY + maxY) * 0.5f;
            outer = maxX - 0.07f;
            return true;
        }

        static Lamp End(Body body, LampSlot slot, int side, float x, float y, int dir, float w, float h)
        {
            var b = body.bounds;
            Vector3 origin(float px, float py) => new Vector3(px, py, dir > 0 ? b.max.z + 1f : b.min.z - 1f);
            Vector3 ray = new Vector3(0f, 0f, -dir);
            float limit = 1f + Mathf.Min(1.1f, b.size.z * 0.25f);       // farther in than this is not the face of the car any more
            float ax = Mathf.Max(0.15f, x), d = 0f;
            bool found = false;
            // walk inwards, then up / down, until the ray meets the face of the car
            foreach (float dy in new[] { 0f, 0.06f, -0.06f, 0.14f, -0.14f, 0.25f })
            {
                for (float px = ax; px > 0.12f && !found; px -= 0.04f)
                    if (Cast(body.tris, origin(side * px, y + dy), ray, out d) && d <= limit) { found = true; ax = px; y += dy; }
                if (found) break;
            }
            if (!found) d = 1f;
            // viewer's right as seen from outside = (normal x up)
            Vector3 right = Vector3.Cross(new Vector3(0f, 0f, dir), Vector3.up);
            Vector3 centre = origin(side * ax, y) + ray * d;
            return Patch(body.tris, slot, centre, right, ray, w, h);
        }

        static Lamp Side(Body body, LampSlot slot, int side, float z, float y, float w, float h)
        {
            var b = body.bounds;
            Vector3 ray = new Vector3(-side, 0f, 0f);
            Vector3 origin(float pz, float py) => new Vector3(side * (Mathf.Max(b.max.x, -b.min.x) + 1f), py, pz);
            float d = 0f; bool found = false;
            foreach (float dy in new[] { 0f, -0.08f, 0.08f, -0.16f, 0.16f, -0.24f })
            {
                if (Cast(body.tris, origin(z, y + dy), ray, out d)) { found = true; y += dy; break; }
            }
            if (!found) d = 1f;
            Vector3 centre = origin(z, y) + ray * d;
            return Patch(body.tris, slot, centre, Vector3.Cross(new Vector3(side, 0f, 0f), Vector3.up), ray, w, h);
        }

        /// <summary>The four corners are cast onto the body as well, so the patch follows its curve; a corner that misses keeps the centre's depth.</summary>
        static Lamp Patch(List<Vector3> tris, LampSlot slot, Vector3 centre, Vector3 right, Vector3 ray, float w, float h)
        {
            Vector3 Corner(float sx, float sy)
            {
                Vector3 p = centre + right * (sx * w * 0.5f) + Vector3.up * (sy * h * 0.5f);
                if (Cast(tris, p - ray * 1f, ray, out float d) && Mathf.Abs(d - 1f) < 0.05f) p += ray * (d - 1f);
                return p - ray * Lift;
            }
            var lamp = new Lamp { slot = slot, c0 = Corner(-1, -1), c1 = Corner(-1, 1), c2 = Corner(1, 1), c3 = Corner(1, -1) };
            // the centre never sinks behind the plane of the corners (a concave spot would otherwise swallow the middle of the lamp)
            Vector3 mid = (lamp.c0 + lamp.c1 + lamp.c2 + lamp.c3) * 0.25f;
            Vector3 c = centre - ray * Lift;
            float sink = Vector3.Dot(c - mid, ray);
            if (sink > 0f) c -= ray * sink;
            lamp.centre = c;
            return lamp;
        }

        /// <summary>Nearest hit of a ray with the triangle soup (both sides).</summary>
        static bool Cast(List<Vector3> t, Vector3 o, Vector3 d, out float distance)
        {
            distance = float.MaxValue;
            for (int i = 0; i + 2 < t.Count; i += 3)
            {
                Vector3 a = t[i], e1 = t[i + 1] - a, e2 = t[i + 2] - a, p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (det > -1e-9f && det < 1e-9f) continue;
                float inv = 1f / det; Vector3 s = o - a;
                float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(d, q) * inv; if (v < 0f || u + v > 1f) continue;
                float k = Vector3.Dot(e2, q) * inv;
                if (k > 0f && k < distance) distance = k;
            }
            return distance < float.MaxValue;
        }
    }
}
