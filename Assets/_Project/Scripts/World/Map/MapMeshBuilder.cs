using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// PLACEHOLDER procedural meshes: buildings (box with window texture / gabled houses), static props merged per
    /// chunk (barriers, fences, bus stops, sign poles + panels) and the small shared meshes that get GPU-instanced
    /// (lamp, trees, cone). Every one of these is meant to be replaced by a Blender/FBX model later
    /// (see Documentation/AssetRequirements.md).
    /// </summary>
    public static partial class MapMeshBuilder
    {
        public const float BayWidth = 3.5f;

        public static readonly Color32 BusFrame = new Color32(60, 66, 74, 0);
        static readonly Color32 Concrete = new Color32(158, 158, 152, 0);
        public static readonly Color32 PoleGrey = new Color32(70, 74, 80, 0);   // posts: vertex alpha 0, the props shader reads alpha as "glows at night"
        public static readonly Color32 Wood = new Color32(128, 94, 62, 0);

        /// <summary>The sign atlas is 4 columns x <see cref="SignRows"/> rows (1024 x 1024 px, every cell 256 x 128).</summary>
        public const int SignRows = 8;

        static Vector2 UvAtlas(SignKind k, float u, float v)
        {
            int col = (int)k % 4, row = (int)k / 4;
            return new Vector2((col + u) * 0.25f, 1f - (row + 1 - v) / SignRows);
        }

        // ------------------------------------------------------------ everything static

        public static void BuildStatic(RoadNetworkData net, MapSettings cfg, MapLayout layout, MapGeometry geo)
        {
            foreach (var b in layout.buildings) AddBuilding(geo, cfg, b);
            foreach (var lot in layout.lots) AddLot(geo, cfg, lot);
            foreach (var d in layout.decor) AddDecor(geo, d);
            foreach (var d in layout.destinations) AddDropRing(geo, net, cfg, d);
            foreach (var r in layout.barriers) AddBarrierRun(geo, r);
            foreach (var r in layout.fences) AddFenceRun(geo, r, r.y);
            foreach (var s in layout.busStops) AddBusStop(geo, s);
            foreach (var s in layout.signs) AddSign(geo, s);
        }

        // ------------------------------------------------------------ buildings

        static void Slope(MeshBucket bucket, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            if (n.y < 0f) n = -n;
            bucket.AddQuad(a, b, c, d, n, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, color);
        }

        static Color32 wallNearNoWindow(BuildingPlacement b) => new Color32(b.wall.r, b.wall.g, b.wall.b, 0);

        static void AddOrientedBox(MeshBucket bucket, Vector3 baseCenter, Vector3 size, float yawDeg, Color32 color) =>
            bucket.AddBox(baseCenter, size, yawDeg, color);

        // ------------------------------------------------------------ merged static props

        static void AddBarrierRun(MapGeometry geo, RunPlacement r)
        {
            Vector2 d = r.b - r.a;
            float len = d.magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            for (int i = 0; i < n; i++)
            {
                Vector2 mid = r.a + d * ((i + 0.5f) / n);
                var bucket = geo.At(MapLayer.Props, new Vector3(mid.x, 0, mid.y));
                float seg = len / n - 0.08f;
                Vector3 bc = new Vector3(mid.x, r.y, mid.y);
                bucket.AddBox(bc, new Vector3(0.62f, 0.8f, seg), yaw, Concrete);
                bucket.AddBox(bc + Vector3.up * 0.8f, new Vector3(0.3f, 0.16f, seg), yaw, new Color32(216, 120, 40, 0));   // orange cap
            }
        }

        static void AddFenceRun(MapGeometry geo, RunPlacement r, float y)
        {
            Vector2 d = r.b - r.a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 3f));
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = r.a + d * (i / (float)n);
                geo.At(MapLayer.Props, new Vector3(p.x, 0, p.y)).AddBox(new Vector3(p.x, y, p.y), new Vector3(0.14f, 1.25f, 0.14f), yaw, Wood);
            }
            for (int i = 0; i < n; i++)
            {
                Vector2 mid = r.a + d * ((i + 0.5f) / n);
                var bucket = geo.At(MapLayer.Props, new Vector3(mid.x, 0, mid.y));
                float seg = len / n;
                bucket.AddBox(new Vector3(mid.x, y + 0.45f, mid.y), new Vector3(0.05f, 0.08f, seg), yaw, Wood);
                bucket.AddBox(new Vector3(mid.x, y + 0.95f, mid.y), new Vector3(0.05f, 0.08f, seg), yaw, Wood);
            }
        }

        static void AddBusStop(MapGeometry geo, BusStopPlacement s)
        {
            var bucket = geo.At(MapLayer.Props, s.pos);
            Color32 frame = BusFrame, glass = new Color32(150, 178, 190, 0), roof = new Color32(46, 120, 160, 0);   // alpha 0: nothing on a bus stop is lit
            var rot = Quaternion.Euler(0, s.yaw, 0);
            Vector3 P(float x, float y, float z) => s.pos + rot * new Vector3(x, y, z);
            // local +Z faces the road. Back panel on the building side.
            bucket.AddBox(P(0, 0.1f, -0.55f), new Vector3(3.0f, 2.1f, 0.06f), s.yaw, glass);
            bucket.AddBox(P(0, 2.2f, -0.1f), new Vector3(3.3f, 0.12f, 1.5f), s.yaw, roof);
            bucket.AddBox(P(-1.5f, 0, -0.55f), new Vector3(0.1f, 2.2f, 0.1f), s.yaw, frame);
            bucket.AddBox(P(1.5f, 0, -0.55f), new Vector3(0.1f, 2.2f, 0.1f), s.yaw, frame);
            bucket.AddBox(P(0, 0.45f, -0.3f), new Vector3(2.4f, 0.08f, 0.45f), s.yaw, new Color32(110, 82, 56, 0));   // bench
            bucket.AddBox(P(-1.0f, 0, -0.3f), new Vector3(0.08f, 0.45f, 0.4f), s.yaw, frame);
            bucket.AddBox(P(1.0f, 0, -0.3f), new Vector3(0.08f, 0.45f, 0.4f), s.yaw, frame);
        }

        static void AddSign(MapGeometry geo, SignPlacement s)
        {
            var props = geo.At(MapLayer.Props, s.pos);
            float poleH = s.kind == SignKind.Stop || s.kind == SignKind.Bus ? 2.3f : 2.6f;
            if (s.pos.y < 0.01f) poleH += 0.3f;
            props.AddCylinder(s.pos, 0.045f, 0.045f, poleH, 6, PoleGrey);
            var panels = geo.At(MapLayer.Signs, s.pos);
            var rot = Quaternion.Euler(0, s.yaw, 0);
            float w = 1.1f, hgt = 0.55f;
            Vector3 centre = s.pos + Vector3.up * (poleH - hgt * 0.5f - 0.05f) + rot * new Vector3(0, 0, 0.06f);
            Vector3 right = rot * Vector3.right, up = Vector3.up, fwd = rot * Vector3.forward;
            Vector3 a = centre - right * (w * 0.5f) - up * (hgt * 0.5f), b = centre + right * (w * 0.5f) - up * (hgt * 0.5f);
            Vector3 c = centre + right * (w * 0.5f) + up * (hgt * 0.5f), d = centre - right * (w * 0.5f) + up * (hgt * 0.5f);
            Color32 white = new Color32(255, 255, 255, 255);
            // front face shows the text; the back face is the same text (it is a placeholder)
            panels.AddQuad(b, a, d, c, fwd, UvAtlas(s.kind, 0, 0), UvAtlas(s.kind, 1, 0), UvAtlas(s.kind, 1, 1), UvAtlas(s.kind, 0, 1), white);
            panels.AddQuad(a, b, c, d, -fwd, UvAtlas(s.kind, 0, 0), UvAtlas(s.kind, 1, 0), UvAtlas(s.kind, 1, 1), UvAtlas(s.kind, 0, 1), white);
        }

        // ------------------------------------------------------------ instanced prop meshes (base at the origin)

        public const float LampArmReach = 2.0f, LampLensDrop = 0.23f;
        /// <summary>Centre of the glowing lens under the lamp head (pole at the origin, arm towards +Z).</summary>
        public static Vector3 LampLensPosition(float height) => new Vector3(0f, height - LampLensDrop, LampArmReach);
        /// <summary>Where the real light of a lamp sits: just under the lens.</summary>
        public static Vector3 LampLightPosition(float height) => LampLensPosition(height) + Vector3.down * 0.15f;

        /// <summary>Tapered pole with a base collar, a smooth curved arm towards +Z (the road), a flattened rounded fixture and a lens underneath (vertex alpha 255 = glows at night).</summary>
        public static Mesh BuildLampMesh(float height)
        {
            var b = new MeshBucket();
            var housing = new Color32(166, 171, 178, 0); var pole = PoleGrey;   // alpha 0 = not emissive
            b.AddCylinder(Vector3.zero, 0.21f, 0.15f, 0.45f, 8, pole);
            b.AddTube(new[] { new Vector3(0, 0.45f, 0), new Vector3(0, height - 0.9f, 0) }, 0.13f, 0.075f, 8, pole, false, false);
            b.AddTube(MeshShapes.Bezier(new Vector3(0, height - 0.9f, 0), new Vector3(0, height + 0.05f, 0), new Vector3(0, height + 0.12f, 0.7f), new Vector3(0, height - 0.08f, LampArmReach - 0.3f), 10),
                      0.075f, 0.05f, 6, pole);
            b.AddBlob(new Vector3(0, height - 0.1f, LampArmReach), new Vector3(0.25f, 0.12f, 0.45f), 8, 5, housing);
            b.AddDisc(LampLensPosition(height), Vector3.down, 0.2f, 10, new Color32(182, 184, 186, 255));
            return MapGeometry.ToMesh(b, "PLACEHOLDER_Lamp");
        }

        /// <summary>PROMPT_49: the lamp for distant instances (about 40 triangles): same pole, arm, head and lens in the same colours, with fewer sides.</summary>
        public static Mesh BuildFarLampMesh(float height)
        {
            var b = new MeshBucket();
            var housing = new Color32(166, 171, 178, 0); var pole = PoleGrey;
            b.AddTube(new[] { new Vector3(0, 0, 0), new Vector3(0, height - 0.9f, 0) }, 0.14f, 0.08f, 4, pole, false, false);
            b.AddTube(MeshShapes.Bezier(new Vector3(0, height - 0.9f, 0), new Vector3(0, height + 0.05f, 0), new Vector3(0, height + 0.12f, 0.7f), new Vector3(0, height - 0.08f, LampArmReach - 0.3f), 3),
                      0.075f, 0.05f, 3, pole, false, false);
            b.AddBox(new Vector3(0, height - 0.2f, LampArmReach), new Vector3(0.42f, 0.2f, 0.8f), 0f, housing);
            b.AddDisc(LampLensPosition(height), Vector3.down, 0.2f, 4, new Color32(182, 184, 186, 255));
            return MapGeometry.ToMesh(b, "PLACEHOLDER_LampFar");
        }

        public static Mesh BuildTreeMesh(int variant)
        {
            var b = new MeshBucket();
            var trunk = new Color32(96, 70, 48, 0);
            switch (variant % 3)
            {
                case 0:
                    b.AddCylinder(Vector3.zero, 0.22f, 0.15f, 2.6f, 6, trunk);
                    b.AddBlob(new Vector3(0, 4.3f, 0), new Vector3(2.2f, 2.0f, 2.2f), 8, 5, new Color32(64, 118, 56, 0));
                    b.AddBlob(new Vector3(0.9f, 3.6f, 0.4f), new Vector3(1.4f, 1.2f, 1.4f), 7, 4, new Color32(76, 134, 62, 0));
                    break;
                case 1:
                    b.AddCylinder(Vector3.zero, 0.18f, 0.12f, 1.8f, 6, trunk);
                    b.AddCylinder(new Vector3(0, 1.4f, 0), 2.1f, 0.0f, 3.4f, 8, new Color32(40, 92, 58, 0), false);
                    b.AddCylinder(new Vector3(0, 3.4f, 0), 1.5f, 0.0f, 3.0f, 8, new Color32(46, 104, 64, 0), false);
                    b.AddCylinder(new Vector3(0, 5.2f, 0), 0.95f, 0.0f, 2.4f, 8, new Color32(52, 114, 68, 0), false);
                    break;
                default:
                    b.AddCylinder(Vector3.zero, 0.2f, 0.12f, 2.0f, 6, trunk);
                    b.AddBlob(new Vector3(0, 3.2f, 0), new Vector3(1.5f, 1.5f, 1.5f), 8, 4, new Color32(110, 140, 52, 0));
                    b.AddBlob(new Vector3(-0.5f, 4.2f, 0.3f), new Vector3(1.1f, 1.1f, 1.1f), 6, 4, new Color32(126, 152, 60, 0));
                    break;
            }
            return MapGeometry.ToMesh(b, "PLACEHOLDER_Tree" + (variant % 3));
        }

        public static Mesh BuildConeMesh()
        {
            var b = new MeshBucket();
            b.AddBox(Vector3.zero, new Vector3(0.42f, 0.04f, 0.42f), 0f, new Color32(40, 40, 42, 0));
            b.AddCylinder(new Vector3(0, 0.04f, 0), 0.17f, 0.04f, 0.66f, 8, new Color32(236, 104, 24, 0));
            b.AddCylinder(new Vector3(0, 0.3f, 0), 0.121f, 0.108f, 0.1f, 8, new Color32(240, 240, 236, 0), false);
            return MapGeometry.ToMesh(b, "PLACEHOLDER_Cone");
        }
    }
}
