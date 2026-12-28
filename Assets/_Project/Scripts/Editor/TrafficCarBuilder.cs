using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Repeatable tool that turns every imported traffic model (Art/TrafficCars/&lt;id&gt;/&lt;id&gt;.fbx) into a light traffic prefab: finds the four wheels, body and glass,
    /// drops hidden parts (interior, suspension, underbody, badges, plates), rotates the model so the front is +Z, scales it to a realistic size with the origin at the
    /// ground centre, merges it into a few meshes (paint, body, glass, lights, 4 wheels) and writes Prefabs/Traffic/&lt;id&gt;.prefab. Cars that fail a check are skipped and
    /// listed in Logs/traffic_cars.txt. Menu: Real Drive > Traffic > Build car prefabs. Poll flag: Logs/rd_traffic_cars.flag (optional first word "inspect").
    /// </summary>
    [InitializeOnLoad]
    public static partial class TrafficCarBuilder
    {
        public const string SourceDir = "Assets/_Project/Art/TrafficCars";
        public const string PrefabDir = "Assets/_Project/Prefabs/Traffic";
        public const string MeshDir = "Assets/_Project/Art/Generated/TrafficMeshes";
        public const string MaterialDir = "Assets/_Project/Materials/Traffic";
        public const string ReportPath = "Logs/traffic_cars.txt";
        public const int MaxTriangles = 25000;       // informational budget for traffic (near cars only); cars over it are still built and flagged
        public const int MaxDrawCalls = 18;           // informational: near traffic car

        static double _next;
        static TrafficCarBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_traffic_cars.flag";
            if (!File.Exists(flag)) return;
            string mode = File.ReadAllText(flag).Trim();
            File.Delete(flag);
            Run(mode == "inspect");
        }

        [MenuItem("Real Drive/Traffic/Build car prefabs")]
        static void MenuBuild() => Run(false);

        [MenuItem("Real Drive/Traffic/Inspect car models (no prefabs)")]
        static void MenuInspect() => Run(true);

        sealed class Part { public Renderer renderer; public Mesh mesh; public Matrix4x4 node; public string name; }

        sealed class Result
        {
            public string id; public bool ok; public string reason;
            public int bodyTris, glassTris, lightTris, wheelTris, rawTris, insideTris, draws;
            public bool overBudget;
            public List<string> missing = new List<string>();
            public float length, width, height, scale, wheelDiameter;
        }

        public static void Run(bool inspectOnly)
        {
            Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory(MeshDir); Directory.CreateDirectory(MaterialDir);
            if (!inspectOnly) DeleteOldMaterials();
            var results = new List<Result>();
            var sb = new StringBuilder();
            var dirs = Directory.GetDirectories(SourceDir);
            Array.Sort(dirs);
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var dir in dirs)
                {
                    string id = Path.GetFileName(dir);
                    string fbx = $"{SourceDir}/{id}/{id}.fbx";
                    if (!File.Exists(fbx)) continue;
                    Result r;
                    try { r = Process(id, fbx, inspectOnly); }
                    catch (Exception e) { r = new Result { id = id, ok = false, reason = "exception: " + e.Message }; }
                    results.Add(r);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();
            int ok = 0;
            foreach (var r in results)
            {
                if (r.ok) ok++;
                sb.AppendLine($"{(r.ok ? "OK  " : "SKIP")} {r.id,-17} raw {r.rawTris,6} tris -> kept {r.bodyTris + r.glassTris + r.lightTris + r.wheelTris,6} (body+inside {r.bodyTris} of which inside {r.insideTris}, glass {r.glassTris}, lights {r.lightTris}, wheels {r.wheelTris}); {r.draws} draws{(r.overBudget ? ", OVER the 25k budget" : "")}{(r.draws > MaxDrawCalls ? ", OVER the draw budget" : "")}; " +
                              $"size {r.length:0.00} x {r.width:0.00} x {r.height:0.00} m, scale {r.scale:0.000}, wheel dia {r.wheelDiameter:0.00} m {(r.ok ? "" : "- " + r.reason)}");
                foreach (var m in r.missing) sb.AppendLine("       - " + m);
            }
            sb.Insert(0, $"{(inspectOnly ? "INSPECT" : "BUILD")}: {ok}/{results.Count} cars usable\n");
            File.WriteAllText(ReportPath, sb.ToString());
            Debug.Log("[RealDrive] Traffic cars: " + sb);
        }

        // ------------------------------------------------------------------ classification

        static void DeleteOldMaterials()
        {
            // earlier builder versions made Car_C_* / Car_T_* / CarLight_* materials; the new ones are Car_<role> and CarTex_<hash>
            foreach (var f in Directory.GetFiles(MaterialDir, "*.mat"))
            {
                string name = Path.GetFileName(f);
                if (name.StartsWith("Car_C_") || name.StartsWith("Car_T_") || name.StartsWith("CarLight_") || name.StartsWith("CarTex_")) AssetDatabase.DeleteAsset(f.Replace('\\', '/'));
            }
        }

        static string L(string s) => s.ToLowerInvariant();

        /// <summary>Parts only seen from close by (LOD 0, a separate "Inside" renderer): interior, seats, dashboard, engine, suspension, brake discs.</summary>
        static bool IsInside(string n, string ln)
        {
            string[] keys = { "interior", "seat", "dash", "console", "engine", "suspension", "brake_disc", "disc", "hinge", "inner" };
            foreach (var k in keys) if (Has(n, k) || Has(ln, k)) return !Has(ln, "headlight") && !Has(ln, "light");
            return false;
        }

        static bool IsHidden(string n)
        {
            n = L(n);
            // CrashDrive's list (CarFactory.Raw.cs): real logos, number plates and junk only. Interior, seats, dashboard, underbody, grille, mirrors, exhaust, wipers are KEPT.
            string[] hidden = { "badge", "numberplate", "number_plate", "licence", "material_container", "steering" };
            foreach (var h in hidden) if (n.Contains(h)) return true;
            return false;
        }

        static bool IsLight(string n, out bool head)
        {
            n = L(n); head = false;
            if (n.Contains("headlight")) { head = true; return true; }
            if (n.Contains("brakelight") || n.Contains("stoplight") || n.Contains("taillight") || n.Contains("rearlight")) return true;
            return false;
        }

        static bool IsGlass(string n) { n = L(n); return n.Contains("glass") || n.Contains("windshield") || n.Contains("windscreen") || n.Contains("window"); }

        static string WheelKey(string n)
        {
            n = L(n).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            if (n.Contains("steer") || n.Contains("caliper")) return null;
            if (!n.Contains("wheel") && !n.Contains("whell")) return null;
            if (n.EndsWith("_fl") || (n.Contains("front") && n.Contains("left"))) return "FL";
            if (n.EndsWith("_fr") || (n.Contains("front") && n.Contains("right"))) return "FR";
            if (n.EndsWith("_rl") || (n.Contains("rear") && n.Contains("left"))) return "RL";
            if (n.EndsWith("_rr") || (n.Contains("rear") && n.Contains("right"))) return "RR";
            return null;
        }

        static bool Has(string s, string key) => s.IndexOf(key, StringComparison.Ordinal) >= 0;

        /// <summary>Wheel part: node name contains "wheel" or "whell" (a model typo), not a caliper, not the steering wheel.</summary>
        static bool IsWheelNode(string name)
        {
            string n = L(name);
            return (Has(n, "wheel") || Has(n, "whell")) && !Has(n, "caliper") && !Has(n, "steer");
        }

        /// <summary>Exact bounds of the parts' VERTICES after a matrix (an AABB of the mesh bounds would be too big for rotated nodes and put pivots off-centre).</summary>
        static Bounds ExactBounds(List<Part> parts, Matrix4x4 pre)
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); var max = -min;
            foreach (var p in parts)
            {
                var m = pre * p.node;
                foreach (var v in p.mesh.vertices) { var q = m.MultiplyPoint3x4(v); min = Vector3.Min(min, q); max = Vector3.Max(max, q); }
            }
            var b = new Bounds(); b.SetMinMax(min, max);
            return b;
        }

        static Bounds Transformed(Bounds b, Matrix4x4 m)
        {
            var r = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + new Vector3((i & 1) == 0 ? -b.extents.x : b.extents.x, (i & 2) == 0 ? -b.extents.y : b.extents.y, (i & 4) == 0 ? -b.extents.z : b.extents.z);
                r.Encapsulate(m.MultiplyPoint3x4(c));
            }
            return r;
        }

        static Bounds Encapsulate(List<Part> parts, Matrix4x4 pre, ref bool any)
        {
            var b = new Bounds();
            foreach (var p in parts)
            {
                var t = Transformed(p.mesh.bounds, pre * p.node);
                if (!any) { b = t; any = true; } else b.Encapsulate(t);
            }
            return b;
        }

        // ------------------------------------------------------------------ source parts in car space (PROMPT_48)

        /// <summary>Vertices (in the built car's space) of the source-model nodes whose lower-case name passes `match`. Same facing / scale / origin rules as Process.</summary>
        public static List<Vector3> SourceVertices(string id, Predicate<string> match)
        {
            var result = new List<Vector3>();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Art/TrafficCars/{id}/{id}.fbx");
            if (asset == null) return result;
            var inst = UnityEngine.Object.Instantiate(asset);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); inst.transform.localScale = Vector3.one;
            try
            {
                var body = new List<Part>(); var wheelParts = new List<Part>();
                Matrix4x4 toRoot = inst.transform.worldToLocalMatrix;
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var part = new Part { renderer = mr, mesh = mf.sharedMesh, node = toRoot * mr.transform.localToWorldMatrix, name = mr.name };
                    if (IsWheelNode(mr.name)) wheelParts.Add(part); else if (!IsHidden(mr.name)) body.Add(part);
                }
                if (wheelParts.Count != 4 || body.Count == 0) return result;
                var f = CarSpace(body, wheelParts, out _);
                foreach (var p in body)
                {
                    if (!match(L(p.name))) continue;
                    var m = f * p.node;
                    foreach (var v in p.mesh.vertices) result.Add(m.MultiplyPoint3x4(v));
                }
                return result;
            }
            finally { UnityEngine.Object.DestroyImmediate(inst); }
        }

        /// <summary>CrashDrive rules: which way the model faces and how big it is -> front at +z, wheels on y = 0, middle of the four wheels over the origin.</summary>
        static Matrix4x4 CarSpace(List<Part> body, List<Part> wheelParts, out float scale)
        {
            var bodyBox = ExactBounds(body, Matrix4x4.identity);
            bool longX = bodyBox.size.x > bodyBox.size.z;
            float length0 = longX ? bodyBox.size.x : bodyBox.size.z;
            Part frontRef = body.Find(p => Has(L(p.name), "headlight") && !Has(L(p.name), "inner")) ?? body.Find(p => L(p.name).EndsWith("hood")) ?? body.Find(p => L(p.name).EndsWith("bumper_front"));
            float sign = 1f;
            if (frontRef != null)
            {
                var fbx0 = ExactBounds(new List<Part> { frontRef }, Matrix4x4.identity);
                float d = longX ? fbx0.center.x - bodyBox.center.x : fbx0.center.z - bodyBox.center.z;
                sign = d >= 0f ? 1f : -1f;
            }
            float yaw = longX ? (sign > 0f ? -90f : 90f) : (sign > 0f ? 0f : 180f);
            scale = length0 > 7.5f || length0 < 2.5f ? 4.4f / length0 : 1f;      // otherwise the model keeps its own scale (no stretching)
            var fix = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
            float groundY = float.MaxValue, cx = 0f, cz = 0f;
            foreach (var w in wheelParts) { var bx = ExactBounds(new List<Part> { w }, fix); groundY = Mathf.Min(groundY, bx.min.y); cx += bx.center.x * 0.25f; cz += bx.center.z * 0.25f; }
            return Matrix4x4.Translate(new Vector3(-cx, -groundY, -cz)) * fix;
        }

        // ------------------------------------------------------------------ per car

        static Result Process(string id, string fbxPath, bool inspectOnly)
        {
            var res = new Result { id = id };
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (asset == null) { res.reason = "model did not import"; return res; }
            var inst = UnityEngine.Object.Instantiate(asset);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); inst.transform.localScale = Vector3.one;
            try
            {
                var body = new List<Part>(); var glass = new List<Part>(); var head = new List<Part>(); var brake = new List<Part>();
                var wheelParts = new List<Part>(); var wheels = new Dictionary<string, List<Part>>();
                Matrix4x4 toRoot = inst.transform.worldToLocalMatrix;
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var part = new Part { renderer = mr, mesh = mf.sharedMesh, node = toRoot * mr.transform.localToWorldMatrix, name = mr.name };
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) res.rawTris += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
                    if (IsWheelNode(mr.name)) { wheelParts.Add(part); continue; }
                    if (IsHidden(mr.name)) continue;
                    body.Add(part);
                }
                foreach (var skin in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { res.reason = "skinned mesh found (not supported)"; return res; }
                if (wheelParts.Count != 4) { res.reason = $"found {wheelParts.Count} wheel parts, need exactly 4"; return res; }
                if (body.Count == 0) { res.reason = "no body parts"; return res; }
                // ---- which way does it face; wheels on the ground (lowest wheel point y = 0) and the middle of the four wheels over the origin ----
                var F = CarSpace(body, wheelParts, out float scale);

                // name the wheels: front = larger z than the mean of the four, left = smaller x
                var wboxes = new List<Bounds>(); foreach (var w in wheelParts) wboxes.Add(ExactBounds(new List<Part> { w }, F));
                float midZ = 0f, midX = 0f; foreach (var bx in wboxes) { midZ += bx.center.z * 0.25f; midX += bx.center.x * 0.25f; }
                for (int i = 0; i < 4; i++)
                {
                    string key = (wboxes[i].center.z > midZ ? "F" : "R") + (wboxes[i].center.x < midX ? "L" : "R");
                    if (wheels.ContainsKey(key)) { res.reason = "wheels do not form a rectangle"; return res; }
                    wheels[key] = new List<Part> { wheelParts[i] };
                }
                if (wheels.Count != 4) { res.reason = "wheels do not form a rectangle"; return res; }
                {
                    var fl = ExactBounds(wheels["FL"], F).center;
                    if (fl.x >= 0f || fl.z <= 0f) { res.reason = $"front-left wheel ended up at {fl}"; return res; }
                }
                var allParts = new List<Part>(); allParts.AddRange(body); allParts.AddRange(wheelParts);
                var fb = ExactBounds(allParts, F);
                res.scale = scale; res.length = fb.size.z; res.width = fb.size.x; res.height = fb.size.y; res.wheelDiameter = wboxes[0].size.y;
                if (fb.size.x < 1.2f || fb.size.x > 3.0f) { res.reason = $"implausible width {fb.size.x:0.00} m"; return res; }
                if (fb.size.y < 0.7f || fb.size.y > 3.0f) { res.reason = $"implausible height {fb.size.y:0.00} m"; return res; }

                // ---- merged meshes. Material routing is CrashDrive's Pick(): lamps by node name (textured lens), glass by name, tyre/rim/interior/bottom by material name,
                // body paint, everything else plastic. Textured lamp and wheel materials use the model's OWN diffuse file from <id>/textures. ----
                var pal = Palette(id);
                var paintB = new Dictionary<Material, MeshBucket>(); var bodyB = new Dictionary<Material, MeshBucket>();
                var headB = new Dictionary<Material, MeshBucket>(); var brakeB = new Dictionary<Material, MeshBucket>(); var insideB = new Dictionary<Material, MeshBucket>();
                var glassB = new MeshBucket();
                var missing = new List<string>();
                foreach (var p in body)
                {
                    var mats = p.renderer.sharedMaterials;
                    for (int sIdx = 0; sIdx < p.mesh.subMeshCount; sIdx++)
                    {
                        string srcName = sIdx < mats.Length && mats[sIdx] != null ? mats[sIdx].name : "";
                        var picked = Pick(id, p, srcName, pal, missing);
                        var m = F * p.node;
                        if (picked.cat == "glass") { Emit(p.mesh, sIdx, m, glassB, new Color32(255, 255, 255, 0)); continue; }
                        var dict = picked.cat == "paint" ? paintB : picked.cat == "head" ? headB : picked.cat == "brake" ? brakeB : picked.cat == "inside" ? insideB : bodyB;
                        if (!dict.TryGetValue(picked.mat, out var bucket)) dict[picked.mat] = bucket = new MeshBucket();
                        Emit(p.mesh, sIdx, m, bucket, new Color32(255, 255, 255, 0));
                    }
                }
                res.bodyTris = Count(paintB) + Count(bodyB) + Count(insideB); res.glassTris = glassB.TriangleCount; res.lightTris = Count(headB) + Count(brakeB);
                var wheelBuckets = new Dictionary<string, Dictionary<Material, MeshBucket>>(); var wheelCentre = new Dictionary<string, Vector3>(); var wheelRadius = new Dictionary<string, float>();
                foreach (var kv in wheels)
                {
                    var wb = ExactBounds(kv.Value, F);
                    wheelCentre[kv.Key] = wb.center; wheelRadius[kv.Key] = wb.size.y * 0.5f;
                    var d = new Dictionary<Material, MeshBucket>();
                    var recentre = Matrix4x4.Translate(-wb.center) * F;
                    foreach (var p in kv.Value)
                    {
                        var wm = p.renderer.sharedMaterials;
                        for (int sIdx = 0; sIdx < p.mesh.subMeshCount; sIdx++)
                        {
                            string srcName = sIdx < wm.Length && wm[sIdx] != null ? wm[sIdx].name : "";
                            var picked = Pick(id, p, srcName, pal, missing, wheel: true);
                            if (!d.TryGetValue(picked.mat, out var wb2)) d[picked.mat] = wb2 = new MeshBucket();
                            Emit(p.mesh, sIdx, recentre * p.node * Matrix4x4.identity, wb2, new Color32(255, 255, 255, 0));
                        }
                    }
                    wheelBuckets[kv.Key] = d; res.wheelTris += Count(d);
                }
                res.missing = missing;
                int total = res.bodyTris + res.glassTris + res.lightTris + res.wheelTris;
                res.insideTris = Count(insideB);
                res.overBudget = total > MaxTriangles;
                if (inspectOnly) { res.ok = true; return res; }

                // ---- prefab ----
                var root = new GameObject(id);
                var rb = root.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
                var col = root.AddComponent<BoxCollider>();
                col.size = new Vector3(fb.size.x * 0.96f, Mathf.Max(0.8f, fb.size.y - 0.35f), fb.size.z * 0.96f);
                col.center = new Vector3(0f, 0.3f + col.size.y * 0.5f, 0f);
                var car = root.AddComponent<TrafficCar>(); car.body = rb;
                var tm = root.AddComponent<TrafficCarModel>();
                tm.modelId = id; tm.length = fb.size.z; tm.width = fb.size.x; tm.height = fb.size.y; tm.triangles = total;
                tm.wheelBase = Mathf.Abs((wheelCentre["FL"].z + wheelCentre["FR"].z) * 0.5f - (wheelCentre["RL"].z + wheelCentre["RR"].z) * 0.5f);
                car.model = tm;

                Renderer MakePart(string name, Dictionary<Material, MeshBucket> buckets, Material single = null, MeshBucket flat = null)
                {
                    Mesh mesh; Material[] mats;
                    if (flat != null) { mesh = MapGeometry.ToMesh(flat, $"{id}_{name}"); mats = new[] { single }; }
                    else mesh = ToMesh(buckets, $"{id}_{name}", out mats);
                    if (mesh == null) return null;
                    AssetDatabase.CreateAsset(mesh, $"{MeshDir}/{id}_{name}.asset");
                    var go = new GameObject(name); go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats;
                    mr.shadowCastingMode = name == "Body" || name == "Paint" ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    return mr;
                }
                tm.paint = MakePart("Paint", paintB);
                MakePart("Body", bodyB);
                var inside = MakePart("Inside", insideB);       // interior, seats, dashboard, engine, suspension: switched off beyond 40 m
                if (inside != null) tm.insideRenderers = new[] { inside };
                MakePart("Glass", null, pal["Glass"], glassB);
                tm.headLights = MakePart("HeadLights", headB);
                tm.brakeLights = MakePart("BrakeLights", brakeB);
                var visuals = new List<WheelVisual>();
                // body side vertices (root-level parts) for the tyre-width check: a tyre must not stick out past the body side
                var sideVerts = new List<Vector3>();
                foreach (Transform t in root.transform)
                {
                    var smf = t.GetComponent<MeshFilter>(); if (smf == null || smf.sharedMesh == null) continue;
                    sideVerts.AddRange(smf.sharedMesh.vertices);
                }
                foreach (var key in new[] { "FL", "FR", "RL", "RR" })
                {
                    var pivot = new GameObject("Wheel_" + key); pivot.transform.SetParent(root.transform, false);
                    var spin = new GameObject("Spin"); spin.transform.SetParent(pivot.transform, false);
                    var wm = ToMesh(wheelBuckets[key], $"{id}_Wheel_{key}", out var wmats);
                    // tyre-width fix: pull the wheel inward until its outer face is at most 2 cm past the body side at that z (width/radius unchanged)
                    var wc = wheelCentre[key]; float bodyHalf = 0f;
                    foreach (var v in sideVerts) if (Mathf.Abs(v.z - wc.z) <= wheelRadius[key]) bodyHalf = Mathf.Max(bodyHalf, Mathf.Abs(v.x));
                    float outer = Mathf.Abs(wc.x) + wm.bounds.extents.x;
                    if (bodyHalf > 0f && outer > bodyHalf + 0.02f) { wc.x -= Mathf.Sign(wc.x) * (outer - bodyHalf - 0.02f); wheelCentre[key] = wc; }
                    pivot.transform.localPosition = wc;
                    AssetDatabase.CreateAsset(wm, $"{MeshDir}/{id}_Wheel_{key}.asset");
                    spin.AddComponent<MeshFilter>().sharedMesh = wm;
                    var mr = spin.AddComponent<MeshRenderer>(); mr.sharedMaterials = wmats; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                    mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    visuals.Add(new WheelVisual { pivot = pivot.transform, spin = spin.transform, radius = wheelRadius[key], front = key.StartsWith("F") });
                }
                tm.wheels = visuals.ToArray();
                var detail = new List<Renderer>();
                foreach (var v in visuals) detail.Add(v.spin.GetComponent<Renderer>());
                if (tm.headLights != null) detail.Add(tm.headLights);
                if (tm.brakeLights != null) detail.Add(tm.brakeLights);
                tm.detailRenderers = detail.ToArray();
                foreach (var rr in root.GetComponentsInChildren<Renderer>(true)) res.draws += Mathf.Max(1, rr.sharedMaterials.Length);
                PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{id}.prefab");
                UnityEngine.Object.DestroyImmediate(root);
                res.ok = true;
                return res;
            }
            finally { UnityEngine.Object.DestroyImmediate(inst); }
        }

        static int Count(Dictionary<Material, MeshBucket> d) { int n = 0; foreach (var b in d.Values) n += b.TriangleCount; return n; }

        static void AddPart(Part p, Matrix4x4 final, Func<Material, Dictionary<Material, MeshBucket>> pick, Func<Material, Material> convert, Color32 colour)
        {
            var mats = p.renderer.sharedMaterials;
            for (int s = 0; s < p.mesh.subMeshCount; s++)
            {
                var src = s < mats.Length ? mats[s] : (mats.Length > 0 ? mats[mats.Length - 1] : null);
                if (src == null) continue;
                var dict = pick(src);
                var mat = convert(src);
                if (!dict.TryGetValue(mat, out var bucket)) dict[mat] = bucket = new MeshBucket();
                Emit(p.mesh, s, final * p.node, bucket, colour);
            }
        }

        static void AddPartFlat(Part p, Matrix4x4 final, MeshBucket bucket, Color32 colour)
        {
            for (int s = 0; s < p.mesh.subMeshCount; s++) Emit(p.mesh, s, final * p.node, bucket, colour);
        }

        static void Emit(Mesh mesh, int sub, Matrix4x4 m, MeshBucket bucket, Color32 colour)
        {
            var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var tri = mesh.GetTriangles(sub);
            bool hasN = n != null && n.Length == v.Length, hasUv = uv != null && uv.Length == v.Length;
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                int a = tri[i], b = tri[i + 1], c = tri[i + 2];
                Vector3 pa = m.MultiplyPoint3x4(v[a]), pb = m.MultiplyPoint3x4(v[b]), pc = m.MultiplyPoint3x4(v[c]);
                Vector3 na, nb, nc;
                if (hasN) { na = m.MultiplyVector(n[a]).normalized; nb = m.MultiplyVector(n[b]).normalized; nc = m.MultiplyVector(n[c]).normalized; }
                else { na = nb = nc = Vector3.Cross(pb - pa, pc - pa).normalized; }
                // keep the source winding: if the transform mirrors, the helper's normal check keeps the visible side right
                bucket.AddTriangle(pa, pb, pc, na, nb, nc, hasUv ? uv[a] : Vector2.zero, hasUv ? uv[b] : Vector2.zero, hasUv ? uv[c] : Vector2.zero, colour);
            }
        }

        static Mesh ToMesh(Dictionary<Material, MeshBucket> buckets, string name, out Material[] mats)
        {
            mats = null;
            if (buckets.Count == 0) return null;
            var verts = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color32>();
            var subs = new List<List<int>>(); var ml = new List<Material>();
            foreach (var kv in buckets)
            {
                if (kv.Value.Indices.Count == 0) continue;
                int off = verts.Count;
                verts.AddRange(kv.Value.Vertices); nrm.AddRange(kv.Value.Normals); uv.AddRange(kv.Value.Uvs); col.AddRange(kv.Value.Colors);
                var idx = new List<int>(kv.Value.Indices.Count); foreach (int i in kv.Value.Indices) idx.Add(i + off);
                subs.Add(idx); ml.Add(kv.Key);
            }
            if (subs.Count == 0) return null;
            var m = new Mesh { name = name };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetColors(col);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i, true);
            m.RecalculateBounds();
            mats = ml.ToArray();
            return m;
        }

        // ------------------------------------------------------------------ materials (shared across cars)

        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        // ------------------------------------------------------------------ materials: CrashDrive's Pick() / TexturedMaterial() / Palette()

        static string FileHash(string path)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path)), 0, 5).Replace("-", "");
        }

        static Material NewLit(string assetName, Color colour, float smoothness, float metallic, bool emission = false)
        {
            string path = $"{MaterialDir}/{assetName}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", null); m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.enableInstancing = true;
            if (emission) { m.SetColor("_EmissionColor", Color.black); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Shared palette (one set for all cars, so one material per role): paint is white and tinted per spawn.</summary>
        static Dictionary<string, Material> Palette(string id)
        {
            var glass = NewLit("Car_Glass", new Color(0.13f, 0.17f, 0.22f, 0.42f), 0.92f, 0.35f);
            glass.SetFloat("_Surface", 1f); glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_SrcBlend", 5f); glass.SetFloat("_DstBlend", 10f); glass.SetFloat("_ZWrite", 0f);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); glass.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            glass.renderQueue = (int)RenderQueue.Transparent;
            return new Dictionary<string, Material>
            {
                { "Paint", NewLit("Car_Paint_" + id, PlayerCarBuilder.PaintColour(id), 0.72f, 0.2f) },
                { "Glass", glass },
                { "Plastic", NewLit("Car_Plastic", new Color(0.09f, 0.09f, 0.1f), 0.25f, 0f) },
                { "Chrome", NewLit("Car_Chrome", new Color(0.76f, 0.78f, 0.8f), 0.75f, 0.6f) },
                { "DarkMetal", NewLit("Car_DarkMetal", new Color(0.18f, 0.18f, 0.2f), 0.45f, 0.5f) },
                { "Tyre", NewLit("Car_Tyre", new Color(0.07f, 0.07f, 0.07f), 0.08f, 0f) },
                { "HeadLight", NewLit("Car_HeadLight", new Color(0.93f, 0.94f, 0.86f), 0.85f, 0.2f, true) },
                { "RedLight", NewLit("Car_RedLight", new Color(0.7f, 0.03f, 0.02f), 0.8f, 0f, true) },
                { "ReverseLight", NewLit("Car_ReverseLight", new Color(0.85f, 0.86f, 0.88f), 0.8f, 0f, true) },
            };
        }

        /// <summary>The model's own diffuse file: a file in &lt;id&gt;/textures whose name contains the source material name and dif/albedo/color (shortest name wins).</summary>
        static string TextureFile(string id, string src)
        {
            if (string.IsNullOrEmpty(src)) return null;
            string folder = $"{SourceDir}/{id}/textures";
            if (!Directory.Exists(folder)) return null;
            string key = src.ToLowerInvariant();
            string best = null;
            foreach (var f in Directory.GetFiles(folder))
            {
                if (f.EndsWith(".meta")) continue;
                string name = Path.GetFileName(f).ToLowerInvariant();
                if (!Has(name, key) || !(Has(name, "dif") || Has(name, "albedo") || Has(name, "color"))) continue;
                if (best == null || f.Length < best.Length) best = f;
            }
            return best?.Replace('\\', '/');
        }

        static readonly Dictionary<string, Material> TexCache = new Dictionary<string, Material>();

        /// <summary>URP Lit with the model's own colour texture (shared across cars by file content); glows = emission map on, colour black (the traffic car lights it).</summary>
        static Material TexturedMaterial(string id, string src, bool glows)
        {
            string file = TextureFile(id, src);
            if (file == null) return null;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
            if (tex == null) return null;
            string key = FileHash(file) + (glows ? "_glow" : "");
            if (TexCache.TryGetValue(key, out var done) && done != null) return done;
            string path = $"{MaterialDir}/CarTex_{key}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0.15f); m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            if (glows) { m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", Color.black); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            ShrinkTexture(tex);
            EditorUtility.SetDirty(m);
            TexCache[key] = m;
            return m;
        }

        /// <summary>CrashDrive Pick(): which role/material a sub-mesh gets. cat: wheel, paint, glass, head, brake or body.</summary>
        static (string cat, Material mat) Pick(string id, Part p, string src, Dictionary<string, Material> pal, List<string> missing, bool wheel = false)
        {
            string n = L(src), ln = L(p.name);
            if (wheel)
            {
                var textured = TexturedMaterial(id, src, false);
                if (textured != null) return ("wheel", textured);
                string fb = Has(n, "rim") ? "Chrome" : "Tyre";
                missing.Add($"wheel material '{src}' has no texture file -> {fb}");
                return ("wheel", pal[fb]);
            }
            // lamps by node name, with the model's own lens texture
            if (Has(ln, "brake") || Has(ln, "stoplight") || Has(ln, "taillight") || Has(ln, "tail_light"))
            {
                var t = TexturedMaterial(id, src, true);
                if (t == null) missing.Add($"lamp '{p.name}' material '{src}' has no texture file -> palette red light");
                return ("brake", t ?? pal["RedLight"]);
            }
            if (Has(ln, "headlight") && !Has(ln, "cover") && !Has(ln, "panel") && !Has(ln, "inner") && !Has(ln, "trim"))
            {
                var t = TexturedMaterial(id, src, true);
                if (t == null) missing.Add($"lamp '{p.name}' material '{src}' has no texture file -> palette head light");
                return ("head", t ?? pal["HeadLight"]);
            }
            if (Has(ln, "reverse"))
            {
                var t = TexturedMaterial(id, src, false);   // own lens texture, no tint/emission (the tail renderer is tinted red)
                if (t == null) missing.Add($"lamp '{p.name}' material '{src}' has no texture file -> palette reverse light");
                return ("body", t ?? pal["ReverseLight"]);
            }
            if (Has(ln, "foglight")) return ("body", pal["HeadLight"]);
            if (Has(ln, "blinker")) return ("body", pal["Plastic"]);
            if (Has(ln, "glass") || Has(ln, "windshield") || Has(ln, "window") || Has(n, "transperent") || Has(n, "glass_clean")) return ("glass", pal["Glass"]);
            if (Has(n, "tire") || Has(n, "tyre")) return ("body", pal["Tyre"]);
            if (Has(n, "rim")) return ("body", pal["Chrome"]);
            if (IsInside(n, ln)) return ("inside", TexturedMaterial(id, src, false) ?? pal["Plastic"]);
            if (Has(n, "bottom") || Has(n, "trim") || Has(ln, "bottom") || Has(ln, "chassis") || Has(ln, "underbody")) return ("body", TexturedMaterial(id, src, false) ?? pal["DarkMetal"]);
            if (Has(n, "bodymat") || Has(n, "body")) return ("paint", pal["Paint"]);
            if (Has(n, "gt1_") || Has(n, "lights_and_glass")) return ("body", pal["Plastic"]);
            return ("paint", pal["Paint"]);
        }

        static void ShrinkTexture(Texture tex)
        {
            string path = AssetDatabase.GetAssetPath(tex);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            bool changed = false;
            if (imp.maxTextureSize > 1024) { imp.maxTextureSize = 1024; changed = true; }
            var android = imp.GetPlatformTextureSettings("Android");
            if (!android.overridden || android.maxTextureSize != 512)
            {
                android.overridden = true; android.maxTextureSize = 512; android.format = TextureImporterFormat.ASTC_6x6;
                imp.SetPlatformTextureSettings(android); changed = true;
            }
            if (changed) imp.SaveAndReimport();
        }

        static string Sanitize(string s) { foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Replace(' ', '_'); }

        static Material SharedMaterial(string name, Color colour, float smoothness)
        {
            string path = $"{MaterialDir}/Traffic_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetColor("_BaseColor", colour); mat.SetFloat("_Smoothness", smoothness); mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Emissive light materials on the placeholder shader: name = Head_Off, Head_On, Brake_Off, Brake_Dim, Brake_On.</summary>
        public static Material SharedLightMaterial(string name)
        {
            string path = $"{MaterialDir}/Traffic_{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("RealDrive/PlaceholderLit");
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader; mat.SetFloat("_Mode", 0); mat.SetFloat("_EmissionDay", 1f); mat.SetFloat("_Smoothness", 0.6f); mat.enableInstancing = true;
            Color baseCol, emis;
            switch (name)
            {
                case "Head_On": baseCol = new Color(1f, 0.95f, 0.8f); emis = new Color(2.2f, 2.0f, 1.5f); break;
                case "Brake_Dim": baseCol = new Color(0.5f, 0.04f, 0.04f); emis = new Color(0.5f, 0.02f, 0.02f); break;
                case "Brake_On": baseCol = new Color(0.9f, 0.05f, 0.05f); emis = new Color(2.5f, 0.08f, 0.08f); break;
                case "Brake_Off": baseCol = new Color(0.35f, 0.03f, 0.03f); emis = Color.black; break;
                default: baseCol = new Color(0.75f, 0.75f, 0.75f); emis = Color.black; break;
            }
            mat.SetColor("_BaseColor", baseCol); mat.SetColor("_EmissionColor", emis);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
