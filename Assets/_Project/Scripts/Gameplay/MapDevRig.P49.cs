using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using RealDrive.Passengers;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>PROMPT_49 developer measurement helpers: a seed override (RD_SEED) and a triangle breakdown of one view (RD_BREAKDOWN=1).</summary>
    public sealed partial class MapDevRig
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        /// <summary>RD_ASPECT=1: the measuring camera gets the aspect of the 1280 x 720 target before the scripts cull against it. Without it (the historical method) batch mode culls with the narrower batch window.</summary>
        static void ApplyAspect49(Camera cam) { if (Environment.GetEnvironmentVariable("RD_ASPECT") == "1") cam.aspect = 16f / 9f; }

        static void Reseed49()
        {
            if (!int.TryParse(Environment.GetEnvironmentVariable("RD_SEED"), out int seed)) return;
            UnityEngine.Random.InitState(seed);
            var tm = RealDrive.Traffic.TrafficManager.Instance;
            if (tm != null) { typeof(RealDrive.Traffic.TrafficManager).GetField("_rng", Hidden).SetValue(tm, new System.Random(seed)); tm.ClearAll(); }
            var cm = RealDrive.Crowd.CrowdManager.Instance;
            if (cm != null) { typeof(RealDrive.Crowd.CrowdManager).GetField("_rng", Hidden).SetValue(cm, new System.Random(seed + 1)); cm.ClearAll(); }
        }

        static string Category49(Renderer r)
        {
            if (r.GetComponentInParent<PassengerActor>() != null) return "waiting passenger";
            var cp = r.GetComponentInParent<RealDrive.Crowd.CrowdPerson>();
            if (cp != null) return cp.Lod == 0 ? "crowd near (full mesh)" : "crowd far (light mesh)";
            var tc = r.GetComponentInParent<RealDrive.Traffic.TrafficCar>();
            if (tc != null) return tc.Lod == 0 ? "traffic moving near (full model)" : tc.Lod == 1 ? "traffic moving mid (3k mesh)" : "traffic moving far (1.2k mesh)";
            if (r.GetComponentInParent<VehicleController>() != null) return "player car";
            string t = TypeOf(r);
            if (t == "Terrain" || t == "Bridges" || t == "Water" || t == "Chunk/Roads" || t == "Chunk/Ground") return "ground: " + t;
            if (t.StartsWith("Chunk/Buildings")) return "buildings: " + t;
            if (t == "Chunk/Props" || t == "Signals") return "props (chunk props, signs, signals)";
            return "other renderers";
        }

        IEnumerator Breakdown49(StringBuilder sb, Camera cam, PropInstancer instancer, RenderTexture rt, Unity.Profiling.ProfilerRecorder tr, Unity.Profiling.ProfilerRecorder spr)
        {
            var tm = RealDrive.Traffic.TrafficManager.Instance;
            var batch = tm != null ? tm.Instancer : null;
            var groups = batch != null ? (Array)typeof(RealDrive.Traffic.CarBatchRenderer).GetField("_groups", Hidden).GetValue(batch) : new object[0];
            float scale = Time.timeScale; Time.timeScale = 0f;
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var renderers = new List<Renderer>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)) if (r.enabled && !r.forceRenderingOff) renderers.Add(r);

            var meshes = new Dictionary<string, int[]>();   // instances, tris each, casts
            void Count(string name, Mesh m, int n, bool casts)
            {
                if (m == null || n <= 0) return;
                long idx = 0; for (int s = 0; s < m.subMeshCount; s++) idx += m.GetIndexCount(s);
                if (!meshes.TryGetValue(name, out var v)) meshes[name] = v = new int[3];
                v[0] += n; v[1] = (int)(idx / 3); if (casts) v[2] += n;
            }

            bool drawBatch = true, drawLamps = true; int result = 0, setPass = 0;
            IEnumerator Render(bool listMeshes)
            {
                yield return null; yield return null;
                if (instancer != null && instancer.enabled) instancer.Draw(cam);
                var saved = new List<(object g, object paints)>();
                foreach (var g in groups)
                {
                    if (g == null) continue;
                    var gt = g.GetType();
                    int n = (int)gt.GetField("n").GetValue(g);
                    if (listMeshes && n > 0) { var mesh = (Mesh)gt.GetField("mesh").GetValue(g); Count(mesh.name + " (batched car)", mesh, n, false); }
                    if (!drawBatch) { saved.Add((g, gt.GetField("paints").GetValue(g))); gt.GetField("paints").SetValue(g, null); }
                }
                var lamps = CarLampBatcher.Current;
                if (lamps != null) { if (drawLamps) lamps.Flush(); else lamps.Clear(); }
                if (batch != null) batch.Flush();
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                yield return null;
                foreach (var (g, paints) in saved) g.GetType().GetField("paints").SetValue(g, paints);
                result = 0; for (int i = Mathf.Max(0, tr.Count - 3); i < tr.Count; i++) result = Mathf.Max(result, (int)tr.GetSample(i).Value);
                setPass = 0; for (int i = Mathf.Max(0, spr.Count - 3); i < spr.Count; i++) setPass = Mathf.Max(setPass, (int)spr.GetSample(i).Value);
            }

            yield return Render(true);
            int total = result, totalSp = setPass;
            sb.AppendLine($"    BREAKDOWN total {total} (shadow passes included; each row = triangles that disappear when that group is not drawn)");
            var cats = new SortedDictionary<string, List<Renderer>>();
            foreach (var r in renderers)
            {
                string c = Category49(r);
                if (!cats.TryGetValue(c, out var l)) cats[c] = l = new List<Renderer>();
                l.Add(r);
                Mesh m = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null;
                if (m != null && (cam.cullingMask & (1 << r.gameObject.layer)) != 0 && GeometryUtility.TestPlanesAABB(planes, r.bounds)) Count(m.name + " [" + c + "]", m, 1, r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off);
            }
            long sum = 0;
            void Row(string name, int n) { int delta = total - result; sum += delta; sb.AppendLine($"      {name}: {delta} ({n} renderers), SetPass {totalSp - setPass}"); }
            foreach (var kv in cats)
            {
                foreach (var r in kv.Value) r.forceRenderingOff = true;
                yield return Render(false);
                foreach (var r in kv.Value) r.forceRenderingOff = false;
                Row(kv.Key, kv.Value.Count);
            }
            if (instancer != null)
            {
                Vector3 cpos = cam.transform.position;
                foreach (bool trees in new[] { true, false })
                {
                    var saved = new List<(PropInstancer.Entry e, Mesh m)>();
                    foreach (var e in instancer.Entries)
                    {
                        if (e.mesh == null || (e.name.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0 || e.name.IndexOf("palm", StringComparison.OrdinalIgnoreCase) >= 0 || e.name.IndexOf("pine", StringComparison.OrdinalIgnoreCase) >= 0) != trees) continue;
                        saved.Add((e, e.mesh));
                        foreach (var b in e.batches)
                            if (b.matrices != null && GeometryUtility.TestPlanesAABB(planes, new Bounds(b.centre + Vector3.up * 5f, new Vector3(b.radius * 2f, 40f, b.radius * 2f)))
                                && new Vector2(b.centre.x - cpos.x, b.centre.z - cpos.z).magnitude <= e.maxDistance + b.radius) Count(e.mesh.name + " [instanced " + e.name + "]", e.mesh, b.matrices.Length, false);
                    }
                    foreach (var s in saved) s.e.mesh = null;
                    yield return Render(false);
                    foreach (var s in saved) s.e.mesh = s.m;
                    Row(trees ? "trees (instanced)" : "props (instanced lamps, cones, etc.: " + saved.Count + " types)", saved.Count);
                }
            }
            drawBatch = false; yield return Render(false); drawBatch = true; Row("traffic parked and batched cars", 0);
            drawLamps = false; yield return Render(false); drawLamps = true; Row("car lamps", 0);
            sb.AppendLine($"      rows add up to {sum} of {total}; rest (sky, clouds, UI quads, anything not listed) {total - sum}");

            var top = new List<KeyValuePair<string, int[]>>(meshes);
            top.Sort((a, b) => ((long)b.Value[0] * b.Value[1]).CompareTo((long)a.Value[0] * a.Value[1]));
            sb.AppendLine("      top 10 meshes in view (one pass; shadow casters are drawn again in the shadow cascades): mesh, count x triangles = total, shadow casters");
            for (int i = 0; i < Mathf.Min(10, top.Count); i++) sb.AppendLine($"        {top[i].Key}: {top[i].Value[0]} x {top[i].Value[1]} = {(long)top[i].Value[0] * top[i].Value[1]}, casters {top[i].Value[2]}");
            Time.timeScale = scale;
        }

        /// <summary>RD_STILL=prefix: the measured view as it is, the same without moving things (for a pixel comparison), and a few other static views of ground, water and lamps.</summary>
        IEnumerator Stills49(Camera cam, PropInstancer instancer, RenderTexture rt, MapLodController lod)
        {
            string prefix = Environment.GetEnvironmentVariable("RD_STILL");
            var tm = RealDrive.Traffic.TrafficManager.Instance;
            var batch = tm != null ? tm.Instancer : null;
            void Shot(string name)
            {
                if (instancer != null) instancer.Draw(cam);
                if (batch != null) batch.Flush();
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                var was = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = was;
                System.IO.File.WriteAllBytes($"{prefix}_{name}.png", tex.EncodeToPNG()); Destroy(tex);
            }
            yield return null; yield return null;
            Shot("waiting");
            float scale = Time.timeScale; Time.timeScale = 0f;
            var hidden = new List<Renderer>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                if (r.GetComponentInParent<RealDrive.Traffic.TrafficCar>() != null || r.GetComponentInParent<RealDrive.Crowd.CrowdPerson>() != null || r.GetComponentInParent<PassengerActor>() != null) { r.forceRenderingOff = true; hidden.Add(r); }
            var home = cam.transform.position; var homeRot = cam.transform.rotation;
            var views = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("static", home, home + homeRot * Vector3.forward),
                ("static_high", home + Vector3.up * 25f, home + homeRot * Vector3.forward * 80f),
                ("static_river", new Vector3(-124, 9f, -270), new Vector3(-120, 0, -360)),
                ("static_street", new Vector3(3, 5f, -150), new Vector3(3, 3, 20)),
                ("static_park", new Vector3(-124, 12f, 410), new Vector3(-60, 0, 520)),
            };
            foreach (var v in views)
            {
                cam.transform.position = v.pos; cam.transform.LookAt(v.look);
                if (lod != null) ApplyMapLod(lod, cam);
                yield return null; yield return null;
                Shot(v.name);
                yield return null;
            }
            var tod = FindAnyObjectByType<TimeOfDaySystem>();
            var lighting = FindAnyObjectByType<StreetLightingController>();
            if (tod != null)
            {
                tod.SetHours(22f); if (lighting != null) lighting.Tick(1f, true);
                cam.transform.position = views[4].pos; cam.transform.LookAt(views[4].look);
                if (lod != null) ApplyMapLod(lod, cam);
                yield return null; yield return null;
                Shot("night_park");
                tod.SetHours(12f); if (lighting != null) lighting.Tick(1f, true);
            }
            cam.transform.SetPositionAndRotation(home, homeRot);
            if (lod != null) ApplyMapLod(lod, cam);
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            Time.timeScale = scale;
        }
    }
}
