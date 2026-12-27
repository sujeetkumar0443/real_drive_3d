using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Passengers;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_45/46: adds two hinged doors (<see cref="CarDoors"/>) to every player car prefab. The cars have no door meshes, so each door is a clean rounded-rectangle panel with a bevel
    /// and a window, laid on the car's own side surface; the opening behind it is drawn by the DoorInterior shader. Safe to run again.
    /// Batch: -executeMethod RealDrive.EditorTools.CarDoorBuilder.BuildBatch
    /// </summary>
    public static class CarDoorBuilder
    {
        public const string CarDir = "Assets/_Project/Prefabs/PlayerCars", OutDir = "Assets/_Project/Art/Generated/Doors", RootName = "Doors";
        const int Cols = 4;
        const float Corner = 0.13f, Bevel = 0.015f;

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] CarDoorBuilder failed: " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Vehicles/Build passenger doors (PROMPT_46)")]
        public static void Build()
        {
            Directory.CreateDirectory(OutDir);
            AssetDatabase.DeleteAsset(OutDir + "/DoorDark.mat");
            var shader = Resources.Load<Shader>("Shaders/DoorInterior");
            if (shader == null) throw new System.Exception("DoorInterior shader missing");
            var inside = AssetDatabase.LoadAssetAtPath<Material>(OutDir + "/DoorInterior.mat");
            if (inside == null) { inside = new Material(shader); AssetDatabase.CreateAsset(inside, OutDir + "/DoorInterior.mat"); }
            var log = new StringBuilder("car | door z | y | belt | half width | open door tris right/left (panel + window and trim + opening)\n");
            foreach (var path in Directory.GetFiles(CarDir, "*.prefab").Select(p => p.Replace('\\', '/')))
            {
                var car = PrefabUtility.LoadPrefabContents(path);
                try { log.AppendLine(One(car, Path.GetFileNameWithoutExtension(path), inside)); PrefabUtility.SaveAsPrefabAsset(car, path); }
                finally { PrefabUtility.UnloadPrefabContents(car); }
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/doors46.txt", log.ToString());
        }

        /// <summary>The car's side as seen along x: the outermost point of the body at a (z, y).</summary>
        sealed class SideSurface
        {
            readonly List<Vector3> _tris = new List<Vector3>();
            public void Add(Vector3 a, Vector3 b, Vector3 c) { _tris.Add(a); _tris.Add(b); _tris.Add(c); }

            public bool Hit(float side, float z, float y, out float u)
            {
                u = float.MinValue;
                for (int i = 0; i < _tris.Count; i += 3)
                {
                    Vector3 a = _tris[i], b = _tris[i + 1], c = _tris[i + 2];
                    float d = (b.z - a.z) * (c.y - a.y) - (c.z - a.z) * (b.y - a.y);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float s = ((z - a.z) * (c.y - a.y) - (c.z - a.z) * (y - a.y)) / d, t = ((b.z - a.z) * (y - a.y) - (z - a.z) * (b.y - a.y)) / d;
                    if (s < -1e-4f || t < -1e-4f || s + t > 1.0001f) continue;
                    u = Mathf.Max(u, side * (a.x + (b.x - a.x) * s + (c.x - a.x) * t));
                }
                return u > float.MinValue;
            }
        }

        static string One(GameObject car, string id, Material inside)
        {
            var root = car.transform;
            var old = root.Find(RootName); if (old != null) Object.DestroyImmediate(old.gameObject);
            var comp = car.GetComponent<CarDoors>(); if (comp == null) comp = car.AddComponent<CarDoors>();
            if (!CarBounds.Compute(root, out Bounds b)) throw new System.Exception("no body: " + id);
            var all = car.GetComponentsInChildren<Transform>(true);
            Vector3 Local(string n, Vector3 fallback) { var t = all.FirstOrDefault(x => x.name == n); return t != null ? root.InverseTransformPoint(t.position) : fallback; }
            var wc = car.GetComponentsInChildren<WheelCollider>(true);
            float radius = wc.Length > 0 ? wc[0].radius : 0.34f;
            float rearWheel = Local("WC_RL", new Vector3(0f, 0f, b.center.z - b.extents.z * 0.65f)).z;
            float frontWheel = Local("WC_FL", new Vector3(0f, 0f, b.center.z + b.extents.z * 0.65f)).z;
            float z0 = Mathf.Max(rearWheel + radius + 0.03f, b.center.z - b.size.z * 0.12f - 0.5f);
            float z1 = Mathf.Max(z0 + 0.7f, Mathf.Min(z0 + 0.98f, frontWheel - radius - 0.03f));
            float yLow = b.min.y + Mathf.Clamp(b.size.y * 0.18f, 0.18f, 0.32f), yHigh = b.max.y - 0.07f;

            // body triangles (car space) and the glass that sits on each side
            var surface = new SideSurface();
            var glass = new List<Vector3>();
            foreach (var f in car.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = f.GetComponent<MeshRenderer>();
                if (f.sharedMesh == null || r == null || !r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                bool skip = false;
                for (var t = f.transform; t != null && t != root; t = t.parent) skip |= t.name.StartsWith("Wheel") || t.name.StartsWith("Lights") || t.name.StartsWith("Anchor") || t.name.StartsWith("PLACEHOLDER");
                if (skip) continue;
                var mesh = f.sharedMesh; var m = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
                var pos = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var tris = mesh.GetTriangles(s);
                    var mat = r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)];
                    bool isGlass = mat != null && mat.name.StartsWith("Car_Glass");
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 p = pos[tris[t]], q = pos[tris[t + 1]], w = pos[tris[t + 2]];
                        if (Mathf.Max(p.z, Mathf.Max(q.z, w.z)) < z0 - 0.1f || Mathf.Min(p.z, Mathf.Min(q.z, w.z)) > z1 + 0.1f) continue;
                        surface.Add(p, q, w);
                        if (isGlass) { glass.Add(p); glass.Add(q); glass.Add(w); }
                    }
                }
            }
            var info = car.GetComponent<RealDrive.Vehicles.PlayerCarInfo>();
            if (info == null || info.paint == null) throw new System.Exception("no paint renderer: " + id);

            string assetPath = $"{OutDir}/{id}.asset";
            AssetDatabase.DeleteAsset(assetPath);
            Object first = null;
            void Keep(Mesh m) { if (first == null) { AssetDatabase.CreateAsset(m, assetPath); first = m; } else AssetDatabase.AddObjectToAsset(m, assetPath); }

            var holder = new GameObject(RootName).transform; holder.SetParent(root, false);
            var counts = new int[2]; var used = new Vector3[2];
            foreach (float side in new[] { 1f, -1f })
            {
                // the side profile: how far out the body is at each height, and between which heights there is a body at all
                var heights = new List<float>(); var profile = new List<float>();
                for (float y = yLow; y <= yHigh + 0.001f; y += 0.03f)
                {
                    var hits = new List<float>();
                    for (int k = 0; k < 9; k++) if (surface.Hit(side, Mathf.Lerp(z0 + 0.04f, z1 - 0.04f, k / 8f), y, out float u) && u > b.extents.x * 0.5f) hits.Add(u);
                    if (hits.Count < 7) { if (heights.Count > 8) break; heights.Clear(); profile.Clear(); continue; }
                    hits.Sort(); heights.Add(y); profile.Add(hits[(hits.Count * 3) / 4]);
                }
                if (heights.Count < 8) throw new System.Exception($"no door surface: {id} side {side}");
                float y0 = heights[0], y1 = heights[heights.Count - 1];
                float Row(float y)
                {
                    float f = Mathf.Clamp((y - y0) / 0.03f, 0f, profile.Count - 1); int i = (int)f;
                    return Mathf.Lerp(profile[i], profile[Mathf.Min(i + 1, profile.Count - 1)], f - i);
                }
                float Surf(float z, float y)
                {
                    float row = Row(y), best = row - 0.01f;
                    foreach (var o in new[] { Vector2.zero, new Vector2(0.05f, 0f), new Vector2(-0.05f, 0f), new Vector2(0f, 0.04f), new Vector2(0f, -0.04f) })
                        if (surface.Hit(side, z + o.x, y + o.y, out float u)) best = Mathf.Max(best, Mathf.Min(u, row + 0.04f));
                    return best;
                }

                float belt = y0 + (y1 - y0) * 0.6f;
                var sideGlass = glass.Where(p => side * p.x > b.extents.x * 0.5f && p.z > z0 && p.z < z1).Select(p => p.y).ToList();
                if (sideGlass.Count > 0) belt = Mathf.Clamp(sideGlass.Min(), y0 + (y1 - y0) * 0.45f, y0 + (y1 - y0) * 0.72f);

                float half = 0f;
                for (float y = y0; y <= y1; y += 0.03f) half = Mathf.Max(half, Row(y));
                string tag = side > 0f ? "R" : "L";
                var pivot = new GameObject("Pivot_" + tag).transform; pivot.SetParent(holder, false); pivot.localPosition = new Vector3(side * half, 0f, z1);
                var shift = -pivot.localPosition;

                Vector3[,] Grid(float za, float zb, float ya, float yb, float corner, float lift, int cols)
                {
                    float r = Mathf.Max(0.01f, Mathf.Min(corner, Mathf.Min(zb - za, yb - ya) * 0.45f));
                    var ys = new[] { ya, ya + r * 0.13f, ya + r * 0.5f, ya + r, Mathf.Lerp(ya + r, yb - r, 0.25f), Mathf.Lerp(ya + r, yb - r, 0.5f), Mathf.Lerp(ya + r, yb - r, 0.75f), yb - r, yb - r * 0.5f, yb - r * 0.13f, yb };
                    var g = new Vector3[ys.Length, cols + 1];
                    for (int i = 0; i < ys.Length; i++)
                    {
                        float dy = Mathf.Min(ys[i] - ya, yb - ys[i]);
                        float cut = dy >= r ? 0f : r - Mathf.Sqrt(Mathf.Max(0f, r * r - (r - dy) * (r - dy)));
                        for (int j = 0; j <= cols; j++)
                        {
                            float z = Mathf.Lerp(za + cut, zb - cut, j / (float)cols);
                            g[i, j] = new Vector3(side * (Surf(z, ys[i]) + lift), ys[i], z);
                        }
                    }
                    return g;
                }
                var outward = new Vector3(side, 0f, 0f);

                var panel = new Builder();
                var face = Grid(z0 + Bevel, z1 - Bevel, y0 + Bevel, y1 - Bevel, Corner - Bevel, 0.040f, Cols);
                panel.Face(face, _ => outward);
                var centre = new Vector3(0f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
                Vector3 Radial(Vector3 p) { var v = p - centre; v.x = 0f; return v.normalized; }
                var front = Outline(face);
                var mid = Outline(Grid(z0, z1, y0, y1, Corner, 0.028f, Cols));
                var backGrid = Grid(z0, z1, y0, y1, Corner, 0.016f, Cols);
                panel.Band(front, mid, p => outward + Radial(p));
                panel.Band(mid, Outline(backGrid), Radial);

                var window = new Builder();   // dark glass, drawn by the interior shader (flag 2)
                window.Face(Grid(z0 + 0.075f, z1 - 0.075f, belt + 0.03f, y1 - 0.065f, 0.08f, 0.046f, 3), _ => outward);
                var trim = new Builder();
                // the inner face leaves a border in the body colour round the trim
                var trimGrid = Grid(z0 + 0.035f, z1 - 0.035f, y0 + 0.035f, y1 - 0.035f, Corner - 0.035f, 0.016f, Cols);
                panel.Band(Outline(backGrid), Outline(trimGrid), _ => -outward);
                trim.Face(trimGrid, _ => -outward);
                var opening = new Builder();
                opening.Face(Grid(z0, z1, y0, y1, Corner, 0.012f, Cols), _ => outward);

                var data0 = new[] { new Vector2(z0, z1), new Vector2(y0, y1), new Vector2(half, side) };
                int windowFrom = trim.Append(window);   // same material: one mesh, one draw
                var meshes = new[]
                {
                    panel.Mesh($"{id}_{tag}_panel", shift, null, default),
                    trim.Mesh($"{id}_{tag}_trim", shift, new[] { new Vector2(z0 - z1, 0f), data0[1], data0[2] }, new Vector2(1f, belt), windowFrom), opening.Mesh($"{id}_{tag}_opening", Vector3.zero, data0, Vector2.zero),
                };
                foreach (var m in meshes) { Keep(m); counts[side > 0f ? 0 : 1] += (int)m.GetIndexCount(0) / 3; }

                MeshRenderer Child(Transform parent, string name, Mesh mesh, Material mat)
                {
                    var go = new GameObject(name); go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
                    return r;
                }
                var parts = new[] { new CarDoors.Part { door = Child(pivot, "Panel", meshes[0], info.paint.sharedMaterials[0]), source = info.paint, materials = new[] { 0 } } };
                Child(pivot, "Trim", meshes[1], inside);
                var hole = Child(holder, "Opening_" + tag, meshes[2], inside).gameObject;
                pivot.gameObject.SetActive(false); hole.SetActive(false);
                var data = new CarDoors.Side { pivot = pivot, opening = hole, parts = parts, halfWidth = half };
                if (side > 0f) comp.right = data; else comp.left = data;
                used[side > 0f ? 0 : 1] = new Vector3(y0, y1, belt);
            }
            comp.rearZ = z0; comp.frontZ = z1; comp.floorY = b.min.y;
            return $"{id} | {z0:0.00}..{z1:0.00} | {used[0].x:0.00}..{used[0].y:0.00} | {used[0].z:0.00} | {comp.right.halfWidth:0.00} | {counts[0]}/{counts[1]}";
        }

        /// <summary>The border of a grid as a closed loop.</summary>
        static List<Vector3> Outline(Vector3[,] g)
        {
            int n = g.GetLength(0) - 1, m = g.GetLength(1) - 1;
            var o = new List<Vector3>();
            for (int j = 0; j <= m; j++) o.Add(g[0, j]);
            for (int i = 1; i <= n; i++) o.Add(g[i, m]);
            for (int j = m - 1; j >= 0; j--) o.Add(g[n, j]);
            for (int i = n - 1; i >= 1; i--) o.Add(g[i, 0]);
            return o;
        }

        /// <summary>Collects triangles; every triangle is wound to face the hinted direction.</summary>
        sealed class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<int> _t = new List<int>();

            void Tri(int a, int b, int c, System.Func<Vector3, Vector3> hint)
            {
                var n = Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]);
                if (n.sqrMagnitude < 1e-12f) return;
                bool ok = Vector3.Dot(n, hint((_v[a] + _v[b] + _v[c]) / 3f)) >= 0f;
                _t.Add(a); _t.Add(ok ? b : c); _t.Add(ok ? c : b);
            }

            public void Face(Vector3[,] g, System.Func<Vector3, Vector3> hint)
            {
                int rows = g.GetLength(0), cols = g.GetLength(1), at = _v.Count;
                foreach (var p in g) _v.Add(p);
                for (int i = 0; i + 1 < rows; i++)
                    for (int j = 0; j + 1 < cols; j++)
                    {
                        int a = at + i * cols + j;
                        Tri(a, a + cols, a + cols + 1, hint); Tri(a, a + cols + 1, a + 1, hint);
                    }
            }

            public void Band(List<Vector3> from, List<Vector3> to, System.Func<Vector3, Vector3> hint)
            {
                int at = _v.Count, n = from.Count;
                _v.AddRange(from); _v.AddRange(to);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Tri(at + i, at + j, at + n + j, hint); Tri(at + i, at + n + j, at + n + i, hint);
                }
            }

            /// <summary>Adds another builder's triangles; returns the index of its first vertex.</summary>
            public int Append(Builder other)
            {
                int at = _v.Count;
                _v.AddRange(other._v); _t.AddRange(other._t.Select(i => i + at));
                return at;
            }

            /// <param name="glassFrom">Vertices from this index on are the window (flag 2).</param>
            public Mesh Mesh(string name, Vector3 shift, Vector2[] data, Vector2 flags, int glassFrom = int.MaxValue)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_v.Select(p => p + shift).ToList());
                if (data != null)
                {
                    for (int c = 0; c < 3; c++) mesh.SetUVs(c, Enumerable.Repeat(data[c], _v.Count).ToList());
                    mesh.SetUVs(3, _v.Select((_, i) => i < glassFrom ? flags : new Vector2(2f, 0f)).ToList());
                }
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
