using System.Collections.Generic;
using System.IO;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_42 traffic lights: a tapered pole with a curved mast arm over the road, one head hanging over the lane and a small head on the pole (all signalised roads have one lane per direction).
    /// To stay inside the draw-call budget all four masts of a junction are one static body mesh (with the three dark lenses in it); per phase there is one lit-lens renderer and one additive glow
    /// renderer for each colour, and only those of the colour on display are enabled (5 draw calls per junction). The empty children "Approach_n" keep the pose of each mast
    /// (pole at the origin, +X over the road, +Z facing the approaching cars).
    /// </summary>
    public static class SignalBuilder
    {
        const string MeshDir = "Assets/_Project/Art/Generated/Traffic";
        const float ArmY = 6.45f, ArmHeadY = 5.70f, SmallHeadY = 3.0f, SmallScale = 0.65f, SmallZ = 0.24f, FrontZ = 0.15f, LensRadius = 0.15f, LensStep = 0.36f;
        static readonly string[] Names = { "Red", "Yellow", "Green" };   // = SignalColour order
        static readonly Color32 Pole = new Color32(112, 118, 128, 0), Black = new Color32(24, 26, 30, 0), Yellow = new Color32(232, 186, 24, 0), Rim = new Color32(62, 66, 74, 0);

        static readonly Color32[] Dark = { new Color32(74, 20, 18, 0), new Color32(72, 52, 16, 0), new Color32(16, 60, 38, 0) };

        public sealed class Set
        {
            public Material body; public Material[] lens = new Material[3], glow = new Material[3];
            public readonly Dictionary<int, (Mesh body, Mesh[] lens, Mesh[] glow)> meshes = new Dictionary<int, (Mesh, Mesh[], Mesh[])>();
        }

        /// <summary>Replaces only the signal heads of the Traffic object in World_Test. Batch: -executeMethod RealDrive.EditorTools.SignalBuilder.RebuildBatch</summary>
        [MenuItem("Real Drive/Traffic/Rebuild traffic lights")]
        public static void RebuildBatch()
        {
            var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MapGeneratorTool.NetworkPath);
            var cfg = AssetDatabase.LoadAssetAtPath<MapSettings>(MapGeneratorTool.SettingsPath);
            var set = BuildAssets();
            var scene = EditorSceneManager.OpenScene(MapGeneratorTool.ScenePath, OpenSceneMode.Single);
            var manager = Object.FindAnyObjectByType<TrafficManager>();
            var geo = RoadGeometryBuilder.Build(net, cfg, new MapGeometry(net.mapHalfSize, cfg.chunkSize));
            var heads = Place(manager.transform, set, net, cfg, geo, manager.Graph);
            manager.SetSignals(heads.ToArray());
            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            var tris = new System.Text.StringBuilder($"signal phases: {heads.Count} (two per junction)\n");
            foreach (var kv in set.meshes)
                tris.AppendLine($"arm reach {kv.Key / 10f:0.0} m: body {kv.Value.body.triangles.Length / 3} triangles, each lens colour {kv.Value.lens[0].triangles.Length / 3}");
            File.WriteAllText("Logs/signal42_setup.txt", tris.ToString());
        }

        public static List<SignalHead> Place(Transform trafficRoot, Set set, RoadNetworkData net, MapSettings cfg, RoadGeometryResult geo, LaneGraphData graph)
        {
            var old = trafficRoot.Find("SignalHeads"); if (old != null) Object.DestroyImmediate(old.gameObject);
            var headRoot = new GameObject("SignalHeads").transform; headRoot.SetParent(trafficRoot, false);
            var heads = new List<SignalHead>();
            foreach (var j in geo.junctions)
            {
                if (j.node >= graph.junctions.Length || !graph.junctions[j.node].signalised) continue;
                var poses = new List<(Vector3 pos, Quaternion rot, int phase, int key)>();
                foreach (var arm in j.arms)
                {
                    if (!RoadNetworkData.HasSidewalk(arm.kind)) continue;
                    Vector2 heading = -arm.dir;
                    Vector2 right = new Vector2(heading.y, -heading.x);
                    float poleOffset = arm.half + 0.9f;
                    Vector2 p = arm.line.PointAt(arm.trim + 1.2f) + right * poleOffset;
                    float headX = poleOffset - net.LaneOffset(arm.kind);
                    MeshesFor(set, headX + 0.45f, headX);
                    int phase = Mathf.Abs(heading.x) > Mathf.Abs(heading.y) ? 0 : 1;
                    poses.Add((new Vector3(p.x, cfg.roadHeight + cfg.curbHeight, p.y), Quaternion.Euler(0f, Mathf.Atan2(arm.dir.x, arm.dir.y) * Mathf.Rad2Deg, 0f), phase, Mathf.RoundToInt((headX + 0.45f) * 10f)));
                }
                if (poses.Count == 0) continue;
                Vector3 centre = Vector3.zero; foreach (var q in poses) centre += q.pos; centre /= poses.Count;

                var go = new GameObject($"Signal_{j.node}");
                go.transform.SetParent(headRoot, false); go.transform.position = centre;
                var bodies = new List<CombineInstance>();
                for (int i = 0; i < poses.Count; i++)
                {
                    var a = new GameObject("Approach_" + i); a.transform.SetParent(go.transform, false); a.transform.SetPositionAndRotation(poses[i].pos, poses[i].rot);
                    bodies.Add(new CombineInstance { mesh = set.meshes[poses[i].key].body, transform = Matrix4x4.TRS(poses[i].pos - centre, poses[i].rot, Vector3.one) });
                }
                var body = Part(go, Save(Combine($"SignalBody_J{j.node}", bodies, 0f)), set.body);
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                var all = new List<Renderer> { body };
                for (int phase = 0; phase < 2; phase++)
                {
                    var lenses = new Renderer[3]; var glows = new Renderer[3];
                    bool any = false;
                    for (int c = 0; c < 3; c++)
                    {
                        var lensParts = new List<CombineInstance>(); var glowParts = new List<CombineInstance>();
                        foreach (var q in poses)
                        {
                            if (q.phase != phase) continue;
                            var t = Matrix4x4.TRS(q.pos - centre, q.rot, Vector3.one);
                            lensParts.Add(new CombineInstance { mesh = set.meshes[q.key].lens[c], transform = t });
                            glowParts.Add(new CombineInstance { mesh = set.meshes[q.key].glow[c], transform = t });
                        }
                        if (lensParts.Count == 0) continue;
                        any = true;
                        var lens = new GameObject($"Lens_{phase}_{Names[c]}"); lens.transform.SetParent(go.transform, false);
                        lenses[c] = Part(lens, Save(Combine($"SignalLens_J{j.node}_{phase}_{Names[c]}", lensParts, 0f)), set.lens[c]); lenses[c].enabled = c == 0;
                        var glow = new GameObject($"Glow_{phase}_{Names[c]}"); glow.transform.SetParent(go.transform, false);
                        glows[c] = Part(glow, Save(Combine($"SignalGlow_J{j.node}_{phase}_{Names[c]}", glowParts, 0.6f)), set.glow[c]); glows[c].enabled = c == 0;
                        all.Add(lenses[c]); all.Add(glows[c]);
                    }
                    if (any) heads.Add(new SignalHead { renderer = body, junction = j.node, phase = phase, lenses = lenses, glows = glows });
                }
                var group = go.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(0.1f, all.ToArray()) });   // nothing is drawn when the junction is under 10 % of the screen height (about 180 m)
                group.RecalculateBounds();
            }
            return heads;
        }

        static Mesh Combine(string name, List<CombineInstance> parts, float billboardPadding)
        {
            var m = new Mesh { name = name };
            m.CombineMeshes(parts.ToArray(), true, true);
            m.RecalculateBounds();
            if (billboardPadding > 0f) { var b = m.bounds; b.Expand(billboardPadding * 2f); m.bounds = b; }
            return m;
        }

        static MeshRenderer Part(GameObject go, Mesh mesh, Material mat)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return r;
        }

        // ================================================================ assets
        public static Set BuildAssets()
        {
            Directory.CreateDirectory(MeshDir); Directory.CreateDirectory(TrafficCarBuilder.MaterialDir);
            var set = new Set { body = Lit("Signal_Body", Color.white, Color.black, 0.3f) };
            Color[] dark = { new Color(0.24f, 0.045f, 0.035f), new Color(0.23f, 0.16f, 0.025f), new Color(0.025f, 0.18f, 0.09f) };
            Color[] emit = { new Color(1.9f, 0.16f, 0.08f), new Color(1.8f, 1.15f, 0.06f), new Color(0.08f, 1.7f, 0.75f) };
            Color[] halo = { new Color(1f, 0.12f, 0.06f), new Color(1f, 0.66f, 0.05f), new Color(0.06f, 1f, 0.5f) };
            var glowShader = Shader.Find("RealDrive/Glow");
            for (int c = 0; c < 3; c++)
            {
                set.lens[c] = Lit($"Signal_{Names[c]}_On", dark[c], emit[c], 0.6f);
                var g = Asset($"Signal_{Names[c]}_Glow", glowShader);
                g.SetColor("_BaseColor", halo[c]); g.SetFloat("_DayStrength", 0.22f); g.SetFloat("_NightStrength", 0.85f); g.SetFloat("_Forward", 0.25f); g.SetFloat("_OneSided", 1f); g.enableInstancing = true;
                set.glow[c] = g;
            }
            return set;
        }

        static Material Asset(string name, Shader shader)
        {
            string path = $"{TrafficCarBuilder.MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; EditorUtility.SetDirty(m);
            return m;
        }

        static Material Lit(string name, Color albedo, Color emission, float dayEmission)
        {
            var m = Asset(name, Shader.Find("RealDrive/PlaceholderLit"));
            m.SetFloat("_Mode", 0f); m.SetColor("_BaseColor", albedo); m.SetColor("_EmissionColor", emission); m.SetFloat("_EmissionDay", dayEmission); m.SetFloat("_Smoothness", 0.25f); m.enableInstancing = true;
            return m;
        }

        static (Mesh body, Mesh[] lens, Mesh[] glow) MeshesFor(Set set, float reach, float headX)
        {
            int key = Mathf.RoundToInt(reach * 10f);
            if (set.meshes.TryGetValue(key, out var m)) return m;
            var body = new MeshBucket();
            // base plate, collar, tapered pole and the curved mast arm over the road
            body.AddCylinder(Vector3.zero, 0.26f, 0.24f, 0.07f, 8, Rim);
            body.AddCylinder(new Vector3(0, 0.07f, 0), 0.17f, 0.13f, 0.35f, 8, Pole, false);
            body.AddTube(new[] { new Vector3(0, 0.4f, 0), new Vector3(0, 6.2f, 0) }, 0.12f, 0.085f, 8, Pole);
            body.AddTube(MeshShapes.Bezier(new Vector3(0, 5.55f, 0), new Vector3(0.15f, 6.4f, 0), new Vector3(1.3f, ArmY + 0.04f, 0), new Vector3(reach, ArmY, 0), 9), 0.075f, 0.05f, 6, Pole);
            var lens = new[] { new MeshBucket(), new MeshBucket(), new MeshBucket() };
            var glow = new[] { new GlowQuads(), new GlowQuads(), new GlowQuads() };
            // the head over the lane hangs from the arm
            body.AddTube(new[] { new Vector3(headX, ArmY, 0), new Vector3(headX, ArmHeadY + 0.55f, 0) }, 0.04f, 0.04f, 6, Pole, false, false);
            Head(body, lens, glow, new Vector3(headX, ArmHeadY, 0f), 1f);
            // the small head on the pole, held by two short brackets
            foreach (float dy in new[] { -0.3f, 0.3f })
                body.AddTube(new[] { new Vector3(0, SmallHeadY + dy, 0), new Vector3(0, SmallHeadY + dy, SmallZ - 0.05f) }, 0.035f, 0.035f, 6, Pole, false, false);
            Head(body, lens, glow, new Vector3(0f, SmallHeadY, SmallZ), SmallScale);

            var meshes = new Mesh[3]; var glows = new Mesh[3];
            for (int c = 0; c < 3; c++)
            {
                meshes[c] = Save(MapGeometry.ToMesh(lens[c], $"SignalLens_{Names[c]}_{key}"));
                glows[c] = Save(glow[c].ToMesh($"SignalGlow_{Names[c]}_{key}", 0.6f));
            }
            m = (Save(MapGeometry.ToMesh(body, $"SignalBody_{key}")), meshes, glows);
            set.meshes[key] = m;
            return m;
        }

        static void Head(MeshBucket body, MeshBucket[] lens, GlowQuads[] glow, Vector3 at, float k)
        {
            float depth = 0.24f * k, front = FrontZ - 0.03f;
            front *= k;
            body.AddRoundedBox(at, 0.44f * k, 1.14f * k, depth, 0.11f * k, 2, Black);
            // yellow backboard frame: four thin bars around the housing
            float w = 0.60f * k, h = 1.28f * k, bar = 0.07f * k, z = -0.02f * k;
            body.AddBox(at + new Vector3(0, h * 0.5f - bar, z), new Vector3(w, bar, 0.035f * k), 0f, Yellow, true);
            body.AddBox(at + new Vector3(0, -h * 0.5f, z), new Vector3(w, bar, 0.035f * k), 0f, Yellow, true);
            body.AddBox(at + new Vector3((w - bar) * 0.5f, -h * 0.5f + bar, z), new Vector3(bar, h - 2f * bar, 0.035f * k), 0f, Yellow);
            body.AddBox(at + new Vector3(-(w - bar) * 0.5f, -h * 0.5f + bar, z), new Vector3(bar, h - 2f * bar, 0.035f * k), 0f, Yellow);
            for (int c = 0; c < 3; c++)
            {
                Vector3 centre = at + new Vector3(0, (1 - c) * LensStep * k, front);
                body.AddRing(centre + Vector3.forward * 0.004f, Vector3.forward, LensRadius * k, (LensRadius + 0.022f) * k, 10, Rim);
                body.AddDisc(centre + Vector3.forward * 0.005f, Vector3.forward, LensRadius * k, 10, Dark[c]);
                lens[c].AddDisc(centre + Vector3.forward * 0.012f, Vector3.forward, LensRadius * k, 12, new Color32(255, 255, 255, 255));
                Visor(body, centre, (LensRadius + 0.028f) * k, 0.17f * k);
                glow[c].Billboard(centre + Vector3.forward * 0.02f, 0.46f * k, new Color32(255, 255, 255, 255));
            }
        }

        /// <summary>Half tube over the top of a lens, seen from both sides; a little deeper in the middle.</summary>
        static void Visor(MeshBucket b, Vector3 c, float r, float length)
        {
            const int n = 6;
            var uv = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Lerp(-10f, 190f, i / (float)n) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-10f, 190f, (i + 1) / (float)n) * Mathf.Deg2Rad;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1));
                Vector3 f0 = Vector3.forward * (length * (0.35f + 0.65f * Mathf.Clamp01(d0.y))), f1 = Vector3.forward * (length * (0.35f + 0.65f * Mathf.Clamp01(d1.y)));
                Vector3 p0 = c + d0 * r, p1 = c + d1 * r;
                foreach (float s in new[] { 1f, -1f })
                {
                    b.AddTriangle(p0, p1, p1 + f1, d0 * s, d1 * s, d1 * s, uv, uv, uv, Black);
                    b.AddTriangle(p0, p1 + f1, p0 + f0, d0 * s, d1 * s, d0 * s, uv, uv, uv, Black);
                }
            }
        }

        static Mesh Save(Mesh m)
        {
            string path = $"{MeshDir}/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(m, existing); Object.DestroyImmediate(m); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
