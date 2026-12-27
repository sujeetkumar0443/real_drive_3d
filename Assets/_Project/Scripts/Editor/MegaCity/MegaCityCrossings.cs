using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using RealDrive.Core;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_58: the zebra crossings of the pack as crossings for the people: which footpaths they join, which lanes run over them, which signal belongs to them.</summary>
    public static class MegaCityCrossings
    {
        public const string AssetPath = "Assets/_Project/Data/World/PedestrianCrossings_MegaCity.asset"; const float Stripe = 1.1f, LinkReach = 16f;

        public static void InstallBatch()
        {
            var log = new StringBuilder(); try { MegaCitySystems.CrowdOnly(log); } catch (System.Exception e) { log.AppendLine("FAILED " + e); }
            System.IO.File.WriteAllText("Logs/p58_crowd.txt", log.ToString());
        }

        /// <summary>The stripes run along all four sides of a zebra square. A side becomes a crossing when cars drive over it and both ends reach a footpath without walking on the road. Needs the open city scene.</summary>
        public static void Bake(StringBuilder log)
        {
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityTraffic58.GraphPath); g.Prepare(); var crowd = Object.FindAnyObjectByType<CrowdManager>(); var traffic = Object.FindAnyObjectByType<TrafficManager>(); var paths = crowd.Paths; paths.Invalidate(); paths.Prepare();
            var list = new List<PedestrianCrossings.Crossing>(); int noCars = 0, noKerb = 0, noPath = 0;
            bool Foot(Vector2 p, float y, out float h) { h = y; if (!MegaCityRoads.Surface(new Vector3(p.x, y, p.y), out var hit, out var type) || type == SurfaceType.Asphalt || MegaCityRoads.IsSolid(hit.collider) || Mathf.Abs(hit.point.y - y) > 0.6f) return false; h = hit.point.y; return true; }
            // the corner of the pavement is round: from the end of the stripes outwards, turning away from the junction, the nearest foothold wins
            bool Kerb(Vector2 end, Vector2 dir, Vector2 away, float y, out Vector3 k)
            {
                k = default; float best = 99f;
                for (int deg = 0; deg <= 75; deg += 5) { float r = deg * Mathf.Deg2Rad; Vector2 w = dir * Mathf.Cos(r) + away * Mathf.Sin(r); for (float d = 0f; d < 6f; d += 0.2f) { if (!Foot(end + w * d, y, out _) || !Foot(end + w * (d + 0.5f), y, out float h)) continue; float cost = d + 1.5f * Mathf.Sin(r) * d; if (cost < best) { best = cost; var p = end + w * (d + 0.5f); k = new Vector3(p.x, h, p.y); } break; } }
                return best < 99f;
            }
            bool Link(Vector3 k, out int chain, out float at)
            {
                chain = -1; at = 0f; float best = LinkReach; Vector2 p = new Vector2(k.x, k.z);
                for (int c = 0; c < paths.ChainCount; c++) for (float s = 0f; s <= paths.ChainLength(c); s += 1f)
                    {
                        paths.PointAt(c, s, out var q, out _, out _); float d = Vector2.Distance(p, q); if (d >= best) continue; bool free = true; for (float t = 0f; t < d && free; t += 0.4f) free = Foot(Vector2.Lerp(p, q, t / d), k.y, out _) && !Physics.CheckSphere(new Vector3(Mathf.Lerp(p.x, q.x, t / d), k.y + 1f, Mathf.Lerp(p.y, q.y, t / d)), 0.3f, ~0, QueryTriggerInteraction.Ignore);
                        if (free) { best = d; chain = c; at = s; }
                    }
                return chain >= 0;
            }
            foreach (var z in MegaCityParking.Zebras())
            {
                Vector2 c = new Vector2(z.centre.x, z.centre.z), u = z.across, v = new Vector2(-u.y, u.x); if (z.centre.y < -1f) continue;
                foreach (var (off, run, half) in new[] { (u * (z.halfLength - Stripe), v, z.halfWidth), (-u * (z.halfLength - Stripe), v, z.halfWidth), (v * (z.halfWidth - Stripe), u, z.halfLength), (-v * (z.halfWidth - Stripe), u, z.halfLength) })
                {
                    Vector2 m = c + off; Vector2 away = off.normalized; if (!Kerb(m - run * (half - 1.2f), -run, away, z.centre.y, out var a) || !Kerb(m + run * (half - 1.2f), run, away, z.centre.y, out var b)) { noKerb++; continue; }
                    var cuts = new List<PedestrianCrossings.Cut>(); int junction = -1, phase = -1, lanesOver = 0; Vector2 a2 = new Vector2(a.x, a.z), b2 = new Vector2(b.x, b.z), s1 = m - run * (half - 1.6f), s2 = m + run * (half - 1.6f);
                    var route = new[] { a2, s1, s2, b2 };
                    foreach (var l in g.lanes)
                    {
                        // over the stripes, or so close to the way of the people that a car would brush past them
                        float bd = 99f, bs = 0f; bool over = false;
                        for (float s = 0f; s < l.Length && !over; s += 0.5f) { Vector2 p = l.PointAt(s), q = l.PointAt(Mathf.Min(l.Length, s + 0.5f)); if ((p - c).sqrMagnitude > 900f) continue; for (int k = 0; k < 3 && !over; k++) { if (Cross(p, q, route[k], route[k + 1])) { over = true; bs = s + 0.25f; } else { float d = ToSegment(p, route[k], route[k + 1]); if (d < bd) { bd = d; bs = s; } } } }
                        if (!over && bd > 1.9f) continue; if (!over && !l.isConnector) continue;
                        cuts.Add(new PedestrianCrossings.Cut { lane = l.id, s = bs }); lanesOver += over ? 1 : 0; if (over && l.isConnector && bs < l.Length * 0.4f && l.from >= 0 && g.junctions[l.junction].signalised) { junction = l.junction; phase = g.lanes[l.from].phase; }
                    }
                    if (lanesOver == 0) { noCars++; continue; }
                    if (!Link(a, out int ca, out float sa) || !Link(b, out int cb, out float sb)) { noPath++; continue; }
                    log.AppendLine($"  square ({c.x:0}, {c.y:0}): off the stripes {Vector2.Dot(a2 - m, away):0.0} / {Vector2.Dot(b2 - m, away):0.0} m");
                    list.Add(new PedestrianCrossings.Crossing { a = a, b = b, stripeA = s1, stripeB = s2, roadY = z.centre.y, chainA = ca, sA = sa, chainB = cb, sB = sb, junction = junction, phase = phase, cuts = cuts.ToArray() });
                }
            }
            var data = AssetDatabase.LoadAssetAtPath<PedestrianCrossings>(AssetPath); if (data == null) { data = ScriptableObject.CreateInstance<PedestrianCrossings>(); AssetDatabase.CreateAsset(data, AssetPath); } data.crossings = list.ToArray(); EditorUtility.SetDirty(data);
            crowd.SetCrossings(data); traffic.SetCrossings(data); EditorUtility.SetDirty(crowd); EditorUtility.SetDirty(traffic);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(CrowdBuilder.MaterialPath); mat.shader = Shader.Find("RealDrive/Crowd"); mat.shaderKeywords = System.Array.Empty<string>(); mat.renderQueue = 2450; EditorUtility.SetDirty(mat);
            log.AppendLine($"CROSSINGS {list.Count}, {list.Count(q => q.phase >= 0)} with traffic lights; not used: {noCars} without cars, {noKerb} without a kerb, {noPath} without a footpath"); foreach (var q in list) log.AppendLine($"  ({q.a.x:0.0}, {q.a.z:0.0}) to ({q.b.x:0.0}, {q.b.z:0.0}) {q.Length:0.0} m, heights {q.a.y:0.00} {q.roadY:0.00} {q.b.y:0.00}, junction {q.junction} phase {q.phase}, {q.cuts.Length} lanes, paths {q.chainA} at {q.sA:0} / {q.chainB} at {q.sB:0}");
        }
        static float ToSegment(Vector2 p, Vector2 a, Vector2 b) { Vector2 d = b - a; return Vector2.Distance(p, a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-4f, d.sqrMagnitude))); }
        static bool Cross(Vector2 p, Vector2 q, Vector2 a, Vector2 b) { float S(Vector2 x, Vector2 y, Vector2 o) => (y.x - x.x) * (o.y - x.y) - (y.y - x.y) * (o.x - x.x); return S(p, q, a) * S(p, q, b) < 0f && S(a, b, p) * S(a, b, q) <= 0f; }

        /// <summary>Every zebra square from straight above, 40 x 40 m, north up.</summary>
        public static void AerialBatch()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_MegaCity.unity"); var cam = new GameObject("Aerial").AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = 20f; cam.farClipPlane = 60f; cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f); var rt = new RenderTexture(400, 400, 24); cam.targetTexture = rt; var tex = new Texture2D(400, 400, TextureFormat.RGB24, false); int n = 0;
            foreach (var z in MegaCityParking.Zebras()) { cam.transform.position = new Vector3(z.centre.x, 6f, z.centre.z); cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 400, 400), 0, 0); System.IO.File.WriteAllBytes($"Logs/p58_zeb_{n++}.png", tex.EncodeToPNG()); }
        }

        public static void SurveyBatch()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_MegaCity.unity"); Physics.SyncTransforms();
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityTraffic58.GraphPath); g.Prepare(); var paths = Object.FindAnyObjectByType<CrowdManager>().Paths; paths.Prepare(); var log = new StringBuilder(); int n = 0;
            foreach (var z in MegaCityParking.Zebras())
            {
                Vector2 c = new Vector2(z.centre.x, z.centre.z), side = new Vector2(-z.across.y, z.across.x);
                log.AppendLine($"Z{n++} ({c.x:0.0}, {c.y:0.0}) y {z.centre.y:0.00} long side {z.across.x:0.00},{z.across.y:0.00} half {z.halfLength:0.0} x {z.halfWidth:0.0}");
                int j = -1; float jd = 1e9f; for (int i = 0; i < g.junctions.Length; i++) { float d = Vector2.Distance(g.junctions[i].position, c); if (d < jd) { jd = d; j = i; } } log.AppendLine($"   junction {j} at {jd:0.0} m, signal {g.junctions[j].signalised}, degree {g.junctions[j].degree}");
                foreach (var l in g.lanes) { float bd = 1e9f, bs = 0f; for (float s = 0f; s <= l.Length; s += 0.5f) { float d = Vector2.Distance(l.PointAt(s), c); if (d < bd) { bd = d; bs = s; } } if (bd > z.halfLength + 2f) continue; var dir = l.DirectionAt(bs); log.AppendLine($"   lane {l.id}{(l.isConnector ? " connector" : "")} s {bs:0.0}/{l.Length:0.0} at {bd:0.0} m, angle to long side {Vector2.Angle(dir, z.across):0}, phase {l.phase}, junction {l.junction}"); }
                foreach (var axis in new[] { z.across, -z.across, side, -side }) { float half = Mathf.Abs(Vector2.Dot(axis, z.across)) > 0.5f ? z.halfLength : z.halfWidth; Vector2 e = c + axis * half; int bc = -1; float bs = 0f, bd = 1e9f; for (int k = 0; k < paths.ChainCount; k++) for (float s = 0f; s <= paths.ChainLength(k); s += 1f) { paths.PointAt(k, s, out var p, out _, out _); if (Vector2.Dot(p - c, axis) < half - 1.5f) continue; float d = Vector2.Distance(p, e); if (d < bd) { bd = d; bc = k; bs = s; } } log.AppendLine($"   end {axis.x:0.0},{axis.y:0.0}: path {bc} s {bs:0}/{(bc < 0 ? 0 : paths.ChainLength(bc)):0} at {bd:0.0} m"); }
            }
            System.IO.File.WriteAllText("Logs/p58_zebra.txt", log.ToString());
        }
    }
}
