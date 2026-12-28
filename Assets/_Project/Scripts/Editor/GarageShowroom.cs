using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_77: the 3D showroom of the Garage (layout_11): dark wall panels with gold light strips, a round turntable with gold LED rings, a glossy floor.
    /// One mesh per material (about 8 draw calls). The floor shine is painted light, there is no mirror. y = 0 of the layout is the turntable top (`top`).
    /// </summary>
    public static class GarageShowroom
    {
        const string Dir = "Assets/_Project/Materials", ArtDir = "Assets/_Project/Art/UI/Garage";
        public const float DiscRadius = 3.05f, DiscHeight = 0.19f, FloorDrop = 0.185f, WallZ = 7f;
        public static readonly Color Back = Hex(0x07090f);

        static Color Hex(int rgb, float a = 1f) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a);

        sealed class Shape
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();

            /// <summary>Corners in the order bottom-left, top-left, top-right, bottom-right as seen from the visible side.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float v0 = 1f, float v1 = 1f)
            {
                int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(0f, v0)); uv.Add(new Vector2(0f, v1)); uv.Add(new Vector2(1f, v1)); uv.Add(new Vector2(1f, v0));
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }

            /// <summary>An upright rectangle facing the camera (-z).</summary>
            public void Panel(float x, float y, float z, float w, float h) =>
                Quad(new Vector3(x - w / 2f, y - h / 2f, z), new Vector3(x - w / 2f, y + h / 2f, z), new Vector3(x + w / 2f, y + h / 2f, z), new Vector3(x + w / 2f, y - h / 2f, z), Vector3.back);

            /// <summary>A grid of quads around the axis; `point(u, j)` gives a ring point, u in 0..1.</summary>
            public void Surface(int segments, int rings, System.Func<float, int, (Vector3 p, Vector3 normal, Vector2 uv)> point)
            {
                int first = v.Count;
                for (int j = 0; j < rings; j++) for (int i = 0; i <= segments; i++) { var s = point((float)i / segments, j); v.Add(s.p); n.Add(s.normal); uv.Add(s.uv); }
                for (int j = 0; j < rings - 1; j++) for (int i = 0; i < segments; i++)
                {
                    int a = first + j * (segments + 1) + i, b = a + segments + 1;
                    t.Add(a); t.Add(a + 1); t.Add(b + 1); t.Add(a); t.Add(b + 1); t.Add(b);
                }
            }

            public GameObject Make(string name, Transform parent, Material material)
            {
                var mesh = new Mesh { name = name }; mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off;
                return go;
            }
        }

        static Vector3 Around(float u, float radius, float y) { float a = u * Mathf.PI * 2f; return new Vector3(Mathf.Cos(a) * radius, y, -Mathf.Sin(a) * radius); }

        static Material Mat(string name, string shader)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
            return m;
        }

        static Material Lit(string name, Color colour, float smooth, float metal)
        {
            var m = Mat(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", colour); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal); EditorUtility.SetDirty(m); return m;
        }

        static Material Unlit(string name, Color colour) { var m = Mat(name, "Universal Render Pipeline/Unlit"); m.SetColor("_BaseColor", colour); EditorUtility.SetDirty(m); return m; }

        /// <summary>Added light: the soft halo of the strips and the shine on the floor.</summary>
        static Material Additive(string name, Color colour, Texture2D picture)
        {
            var m = Unlit(name, colour); m.SetTexture("_BaseMap", picture);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f); m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000; return m;
        }

        /// <summary>Bright in the middle from left to right, fading from the top (v = 1) to nothing at v = 0.</summary>
        static Texture2D GlowPicture()
        {
            string path = ArtDir + "/glow_band.png";
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float d = (x + 0.5f) / 64f * 2f - 1f, v = y / 63f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Exp(-d * d * 7f) * (1f - d * d) * v));
            }
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path); imp.wrapMode = TextureWrapMode.Clamp; imp.alphaIsTransparency = true; imp.maxTextureSize = 64; imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>What the paint and the floor mirror: a tiny picture of the room (dark, gold strips, a soft light above, blue on the left, orange on the right).</summary>
        static Cubemap Reflection()
        {
            const int S = 64; string path = ArtDir + "/showroom_reflection.cubemap";
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if (cube == null) { cube = new Cubemap(S, TextureFormat.RGBA32, true); AssetDatabase.CreateAsset(cube, path); }
            foreach (CubemapFace face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;   // v = -1 is the top row of a side face
                    Color c;
                    if (face == CubemapFace.PositiveY) c = Color.Lerp(Hex(0x1a2030), Hex(0xfff2d8), Mathf.Clamp01(1.3f - Mathf.Max(Mathf.Abs(u) * 1.2f, Mathf.Abs(v) * 2.4f)));
                    else if (face == CubemapFace.NegativeY) c = Hex(0x0b0e15);
                    else
                    {
                        c = Color.Lerp(Hex(0x3a4458), Hex(0x0d111b), Mathf.Clamp01(Mathf.Abs(v + 0.15f) * 1.4f));
                        if (face == CubemapFace.NegativeX) c += Hex(0x2a4a80) * Mathf.Clamp01(1f - Mathf.Abs(v) * 2f);
                        if (face == CubemapFace.PositiveX) c += Hex(0x80501c) * Mathf.Clamp01(1f - Mathf.Abs(v) * 2f);
                        if (Mathf.Abs(v - 0.02f) < 0.03f) c = Hex(0xffc21a);
                        if (Mathf.Abs(Mathf.Abs(u) - 0.5f) < 0.025f && v < 0.02f && v > -0.5f) c = Hex(0xc99020);
                    }
                    c.a = 1f; cube.SetPixel(face, x, y, c);
                }
            cube.Apply(true); EditorUtility.SetDirty(cube);
            return cube;
        }

        /// <summary>Builds the room into the open scene. Returns the turntable ("Stage"), which the viewer keeps under the car.</summary>
        public static Transform Build(float top)
        {
            var glow = GlowPicture();
            var gold = Unlit("Garage_Gold", Hex(0xffc21a)); var goldSoft = Unlit("Garage_GoldSoft", Hex(0xc9a75a)); var orange = Unlit("Garage_GoldDeep", Hex(0xd98a00));
            var halo = Additive("Garage_Halo", Hex(0xffa812, 0.34f), glow);

            var room = new GameObject("Showroom").transform;
            var wall = new Shape(); var strips = new Shape(); var shine = new Shape();
            float floorY = top - FloorDrop;
            for (int i = -8; i <= 8; i++)
            {
                wall.Panel(i * 1.6f, top + 3f, WallZ, 1.55f, 7f);
                if (Mathf.Abs(i % 2) != 1) continue;
                float x = i * 1.6f + 0.8f;
                strips.Panel(x, top + 2.2f, WallZ - 0.17f, 0.06f, 3.6f);
                shine.Panel(x, top + 2.2f, WallZ - 0.18f, 0.55f, 3.7f);
                // the streak of this strip on the floor, fading towards the camera
                float y = floorY + 0.003f;
                shine.Quad(new Vector3(x - 0.22f, y, -1f), new Vector3(x - 0.22f, y, WallZ - 0.2f), new Vector3(x + 0.22f, y, WallZ - 0.2f), new Vector3(x + 0.22f, y, -1f), Vector3.up, 0.05f, 0.8f);
            }
            strips.Panel(0f, top + 0.35f, WallZ - 0.17f, 27f, 0.07f);
            // the halo of the long line: the glow picture turned on its side (u goes up)
            void Sideways(float y0, float y1, float z) { int k = shine.v.Count; shine.Quad(new Vector3(-13.5f, y0, z), new Vector3(13.5f, y0, z), new Vector3(13.5f, y1, z), new Vector3(-13.5f, y1, z), Vector3.back); shine.uv[k] = shine.uv[k + 1] = new Vector2(0f, 1f); shine.uv[k + 2] = shine.uv[k + 3] = new Vector2(1f, 1f); }
            Sideways(top + 0.05f, top + 0.65f, WallZ - 0.19f);

            wall.Make("Wall", room, Lit("Garage_Wall", Hex(0x141a27), 0.35f, 0.3f));
            var floor = new Shape();
            floor.Quad(new Vector3(-30f, floorY, -16f), new Vector3(-30f, floorY, WallZ + 0.3f), new Vector3(30f, floorY, WallZ + 0.3f), new Vector3(30f, floorY, -16f), Vector3.up);
            floor.Make("Floor", room, Lit("Garage_Floor", Hex(0x0b0e15), 0.6f, 0.2f));
            strips.Make("WallStrips", room, gold);
            shine.Make("WallShine", room, halo);

            var stage = new GameObject("Stage").transform; stage.position = new Vector3(0f, top, 0f);
            var disc = new Shape();
            disc.Surface(96, 2, (u, j) => (Around(u, j == 0 ? DiscRadius + 0.1f : DiscRadius, j == 0 ? -DiscHeight : 0f), Around(u, 1f, 0.5f).normalized, new Vector2(u, j)));   // side
            disc.Surface(96, 2, (u, j) => (Around(u, j == 0 ? DiscRadius : 0f, 0f), Vector3.up, new Vector2(u, j)));   // top
            disc.Make("Disc", stage, Lit("Garage_Disc", Hex(0x2a303d), 0.66f, 0.7f));
            void Ring(Shape s, float radius, float tube, float y) => s.Surface(128, 7, (u, j) =>
            {
                float a = j / 6f * Mathf.PI * 2f; var outward = Around(u, 1f, 0f); var normal = outward * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                return (outward * radius + Vector3.up * y + normal * tube, normal, new Vector2(u, j / 6f));
            });
            var main = new Shape(); Ring(main, 3.11f, 0.028f, -0.02f); main.Make("RingMain", stage, gold);
            var inner = new Shape(); Ring(inner, 2.6f, 0.009f, 0.003f); inner.Make("RingInner", stage, goldSoft);
            var low = new Shape(); Ring(low, 3.36f, 0.015f, -DiscHeight + 0.012f); low.Make("RingFloor", stage, orange);
            var around = new Shape();
            foreach (var (from, to) in new[] { (3.02f, 3.62f) })
            {
                // a flat band of light on the floor around the turntable
                around.Surface(96, 3, (u, j) => (Around(u, j == 0 ? to : j == 1 ? (from + to) / 2f : from, -FloorDrop + 0.006f), Vector3.up, new Vector2(j / 2f, 1f)));
            }
            around.Make("RingHalo", stage, halo);

            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.42f, 0.43f, 0.5f);
            RenderSettings.fog = false; RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = Reflection(); RenderSettings.reflectionIntensity = 0.85f;
            AssetDatabase.SaveAssets();
            return stage;
        }
    }
}
