using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// PLACEHOLDER procedural building meshes per district style (PROMPT_34): glass towers, offices, shops with awnings and signs, houses with hip / gable roofs,
    /// apartment blocks, warehouses, factories with chimneys, barns with silos. Everything is plain boxes / slopes / cylinders in vertex colours (LOD0) plus a flat box
    /// with a baked colour (LOD1, also the collision mesh). Every one of these is meant to be replaced by a Blender model later.
    /// </summary>
    public static partial class MapMeshBuilder
    {
        // ------------------------------------------------------------ local frame helpers

        /// <summary>A local frame of a building: origin on the ground at its centre, +Z = forward (towards the road for landmarks), +X = right.</summary>
        readonly struct Frame
        {
            public readonly Vector3 o; public readonly float yaw; readonly Quaternion q;
            public Frame(Vector2 c, float yawDeg) { o = new Vector3(c.x, 0f, c.y); yaw = yawDeg; q = Quaternion.Euler(0f, yawDeg, 0f); }
            public Vector3 P(float x, float y, float z) => o + q * new Vector3(x, y, z);
            public Vector3 Dir(float x, float y, float z) => q * new Vector3(x, y, z);
        }

        static Color32 NoGlow(Color32 c) => new Color32(c.r, c.g, c.b, 0);
        static Color32 Shade(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), 0);

        static void Bx(MeshBucket bk, Frame f, float cx, float y, float cz, float sx, float sy, float sz, Color32 c) =>
            bk.AddBox(f.P(cx, y, cz), new Vector3(sx, sy, sz), f.yaw, NoGlow(c));

        static void Cy(MeshBucket bk, Frame f, float cx, float y, float cz, float rBottom, float rTop, float h, int sides, Color32 c, bool cap = true) =>
            bk.AddCylinder(f.P(cx, y, cz), rBottom, rTop, h, sides, NoGlow(c), cap);

        static int Hash3(int a, int b, int c)
        {
            unchecked { int h = a * 73856093 ^ b * 19349663 ^ c * 83492791; h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return h & 0x7fffffff; }
        }

        static readonly Color32[] AwningColours =
        {
            new Color32(190, 60, 52, 0), new Color32(52, 110, 170, 0), new Color32(60, 140, 90, 0),
            new Color32(230, 170, 50, 0), new Color32(150, 70, 150, 0), new Color32(220, 110, 60, 0),
        };
        static readonly Color32 DarkGlass = new Color32(38, 58, 76, 0), Metal = new Color32(120, 122, 126, 0), MetalLight = new Color32(150, 152, 156, 0);

        // ------------------------------------------------------------ walls with the window texture

        /// <summary>Four walls (window texture on LOD0, flat colour on LOD1) and a flat roof of a box at local (cx, cz), from y0 up by h.</summary>
        static void Body(MeshBucket near, MeshBucket far, Frame f, float cx, float cz, float sx, float sz, float y0, float h,
                         float bayW, float floorH, Color32 wall, int offU, int offV, bool windows, Color32 roofCol, bool roof = true)
        {
            float hx = sx * 0.5f, hz = sz * 0.5f;
            int floors = Mathf.Max(1, Mathf.RoundToInt(h / floorH));
            var wallNear = new Color32(wall.r, wall.g, wall.b, windows ? (byte)255 : (byte)0);
            var wallFar = new Color32(wall.r, wall.g, wall.b, 0);
            void Wall(float ax, float az, float bx, float bz, Vector3 normal)
            {
                Vector3 a = f.P(ax, y0, az), b = f.P(bx, y0, bz);
                float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int bays = Mathf.Max(1, Mathf.RoundToInt(len / bayW));
                Vector3 up = Vector3.up * h;
                near.AddQuad(a, b, b + up, a + up, normal, new Vector2(offU, offV), new Vector2(offU + bays, offV), new Vector2(offU + bays, offV + floors), new Vector2(offU, offV + floors), wallNear);
                far.AddQuad(a, b, b + up, a + up, normal, Vector2.zero, Vector2.one, Vector2.one, Vector2.zero, wallFar);
            }
            Wall(cx - hx, cz - hz, cx + hx, cz - hz, f.Dir(0, 0, -1));
            Wall(cx + hx, cz - hz, cx + hx, cz + hz, f.Dir(1, 0, 0));
            Wall(cx + hx, cz + hz, cx - hx, cz + hz, f.Dir(0, 0, 1));
            Wall(cx - hx, cz + hz, cx - hx, cz - hz, f.Dir(-1, 0, 0));
            if (roof)
            {
                Vector3 t00 = f.P(cx - hx, y0 + h, cz - hz), t10 = f.P(cx + hx, y0 + h, cz - hz), t11 = f.P(cx + hx, y0 + h, cz + hz), t01 = f.P(cx - hx, y0 + h, cz + hz);
                near.AddQuad(t00, t10, t11, t01, Vector3.up, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, NoGlow(roofCol));
                far.AddQuad(t00, t10, t11, t01, Vector3.up, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, NoGlow(roofCol));
            }
        }

        /// <summary>Flat-colour walls and roof without any texture (industrial sheds, plain boxes, far LOD only needs this).</summary>
        static void PlainBox(MeshBucket near, MeshBucket far, Frame f, float cx, float cz, float sx, float sz, float y0, float h, Color32 wall, Color32 roofCol, bool alsoFar = true)
        {
            Bx(near, f, cx, y0, cz, sx, h, sz, wall);
            if (alsoFar) Bx(far, f, cx, y0, cz, sx, h, sz, wall);
        }

        // ------------------------------------------------------------ roofs

        /// <summary>Gable or hip roof over the box at (cx, cz) with its eaves at y; the ridge runs along the longer side.</summary>
        static void SlopedRoof(MeshBucket near, Frame f, float cx, float cz, float sx, float sz, float y, float rise, bool gable, Color32 tile, Color32 wall)
        {
            bool alongX = sx >= sz;
            float hu = (alongX ? sx : sz) * 0.5f, hv = (alongX ? sz : sx) * 0.5f;
            float ru = gable ? hu : Mathf.Max(0f, hu - hv);
            Vector3 Pt(float u, float v, float yy) => alongX ? f.P(cx + u, yy, cz + v) : f.P(cx + v, yy, cz + u);
            Vector3 Dn(float u, float v) => alongX ? f.Dir(u, 0, v) : f.Dir(v, 0, u);
            Vector3 a0 = Pt(-hu, -hv, y), a1 = Pt(hu, -hv, y), a2 = Pt(hu, hv, y), a3 = Pt(-hu, hv, y), r0 = Pt(-ru, 0f, y + rise), r1 = Pt(ru, 0f, y + rise);
            var u0 = Vector2.zero;
            Slope(near, a0, a1, r1, r0, NoGlow(tile));
            Slope(near, a3, r0, r1, a2, NoGlow(tile));
            if (gable)
            {
                near.AddFlat(a0, r0, a3, Dn(-1, 0), u0, u0, u0, NoGlow(wall));
                near.AddFlat(a1, a2, r1, Dn(1, 0), u0, u0, u0, NoGlow(wall));
            }
            else
            {
                near.AddFlat(a0, r0, a3, (Dn(-1, 0) + Vector3.up).normalized, u0, u0, u0, NoGlow(tile));
                near.AddFlat(a1, a2, r1, (Dn(1, 0) + Vector3.up).normalized, u0, u0, u0, NoGlow(tile));
            }
        }

        /// <summary>One sloping plane: the front edge (the wall the building faces the road with) at y, the back edge `rise` higher, with the two side triangles closed.</summary>
        static void ShedRoof(MeshBucket near, Frame f, float cx, float cz, float sx, float sz, float y, float rise, int front, Color32 roof, Color32 wall)
        {
            Vector2 outv = FaceNormal(front);
            float hx = sx * 0.5f, hz = sz * 0.5f;
            float ext = Mathf.Abs(outv.x) * hx + Mathf.Abs(outv.y) * hz;
            float Hgt(float x, float z) => y + rise * 0.5f * (1f - (x * outv.x + z * outv.y) / ext);
            Vector3 C(float x, float z) => f.P(cx + x, Hgt(x, z), cz + z);
            Vector3 c00 = C(-hx, -hz), c10 = C(hx, -hz), c11 = C(hx, hz), c01 = C(-hx, hz);
            Slope(near, c00, c10, c11, c01, NoGlow(roof));
            var u0 = Vector2.zero;
            // side triangles on the two edges that run along `outv`
            void Side(float x0, float z0, float x1, float z1)
            {
                Vector3 lowA = f.P(cx + x0, y, cz + z0), lowB = f.P(cx + x1, y, cz + z1), high = C(x0, z0).y > C(x1, z1).y ? C(x0, z0) : C(x1, z1);
                Vector3 nrm = f.Dir(x0 + x1 == 0f ? 0f : Mathf.Sign(x0 + x1), 0, z0 + z1 == 0f ? 0f : Mathf.Sign(z0 + z1));
                near.AddFlat(lowA, lowB, high, nrm, u0, u0, u0, NoGlow(wall));
            }
            if (Mathf.Abs(outv.x) > 0.5f) { Side(-hx, -hz, hx, -hz); Side(-hx, hz, hx, hz); }    // outv along x: the sides are the z = -+hz walls
            else { Side(-hx, -hz, -hx, hz); Side(hx, -hz, hx, hz); }
        }

        static Vector2 FaceNormal(int face) => face == 0 ? new Vector2(0f, 1f) : face == 1 ? new Vector2(1f, 0f) : face == 2 ? new Vector2(0f, -1f) : new Vector2(-1f, 0f);

        // ------------------------------------------------------------ shop fronts (ground floor): glass, awning, sign board, textured shop sign

        static void FaceBox(MeshBucket bk, Frame f, int face, float cx, float cz, float sx, float sz, float t, float y, float alongLen, float h, float depth, Color32 col)
        {
            Vector2 n = FaceNormal(face);
            Vector2 a = new Vector2(Mathf.Abs(n.y), Mathf.Abs(n.x));                       // along axis (|x|, |z|)
            float wallX = cx + n.x * sx * 0.5f, wallZ = cz + n.y * sz * 0.5f;
            float px = wallX + (face == 0 || face == 2 ? t : 0f) + n.x * (depth * 0.5f), pz = wallZ + (face == 1 || face == 3 ? t : 0f) + n.y * (depth * 0.5f);
            bk.AddBox(f.P(px, y, pz), new Vector3(alongLen * a.x + depth * Mathf.Abs(n.x), h, alongLen * a.y + depth * Mathf.Abs(n.y)), f.yaw, NoGlow(col));
        }

        static void ShopFront(MapGeometry geo, MeshBucket near, Frame f, int face, float cx, float cz, float sx, float sz, int seed, bool signs)
        {
            float len = (face == 0 || face == 2) ? sx : sz;
            int count = Mathf.Max(2, Mathf.RoundToInt((len - 1f) / 5.2f));
            float bw = (len - 1f) / count;
            Vector2 n = FaceNormal(face);
            for (int i = 0; i < count; i++)
            {
                float t = -len * 0.5f + 0.5f + bw * (i + 0.5f);
                int hsh = Hash3(seed, i, face);
                Color32 awn = AwningColours[hsh % AwningColours.Length];
                FaceBox(near, f, face, cx, cz, sx, sz, t, 0.15f, bw - 0.5f, 2.9f, 0.16f, DarkGlass);
                FaceBox(near, f, face, cx, cz, sx, sz, t, 3.15f, bw - 0.15f, 0.2f, 1.7f, awn);
                FaceBox(near, f, face, cx, cz, sx, sz, t, 3.5f, bw - 0.6f, 0.9f, 0.2f, Shade(awn, 0.7f));
                if (signs && hsh % 100 < 60)
                {
                    var kind = (SignKind)((int)SignKind.ShopCafe + (hsh >> 8) % 4);
                    float wallX = cx + n.x * sx * 0.5f, wallZ = cz + n.y * sz * 0.5f;
                    float px = wallX + (face == 0 || face == 2 ? t : 0f) + n.x * 0.24f, pz = wallZ + (face == 1 || face == 3 ? t : 0f) + n.y * 0.24f;
                    SignPanel(geo, f.P(px, 3.95f, pz), f.Dir(n.x, 0, n.y), Mathf.Min(1.8f, bw - 0.9f), Mathf.Min(1.8f, bw - 0.9f) * 0.5f, kind, true);
                }
            }
        }

        /// <summary>A textured panel (sign atlas cell) facing `normal`; with doubleSided the back shows the same text.</summary>
        static void SignPanel(MapGeometry geo, Vector3 centre, Vector3 normal, float w, float h, SignKind kind, bool doubleSided)
        {
            var panels = geo.At(MapLayer.Signs, centre);
            Vector3 right = Vector3.Cross(Vector3.up, normal).normalized, up = Vector3.up;
            Vector3 a = centre - right * (w * 0.5f) - up * (h * 0.5f), b = centre + right * (w * 0.5f) - up * (h * 0.5f);
            Vector3 c = centre + right * (w * 0.5f) + up * (h * 0.5f), d = centre - right * (w * 0.5f) + up * (h * 0.5f);
            var white = new Color32(255, 255, 255, 255);
            panels.AddQuad(b, a, d, c, normal, UvAtlas(kind, 0, 0), UvAtlas(kind, 1, 0), UvAtlas(kind, 1, 1), UvAtlas(kind, 0, 1), white);
            if (doubleSided) panels.AddQuad(a, b, c, d, -normal, UvAtlas(kind, 0, 0), UvAtlas(kind, 1, 0), UvAtlas(kind, 1, 1), UvAtlas(kind, 0, 1), white);
        }

        // ------------------------------------------------------------ roof equipment

        static void Parapet(MeshBucket near, Frame f, float cx, float cz, float sx, float sz, float y, Color32 col)
        {
            const float t = 0.3f, hgt = 0.55f;
            Bx(near, f, cx, y, cz - sz * 0.5f + t * 0.5f, sx, hgt, t, col);
            Bx(near, f, cx, y, cz + sz * 0.5f - t * 0.5f, sx, hgt, t, col);
            Bx(near, f, cx - sx * 0.5f + t * 0.5f, y, cz, t, hgt, sz - 2f * t, col);
            Bx(near, f, cx + sx * 0.5f - t * 0.5f, y, cz, t, hgt, sz - 2f * t, col);
        }

        static void RoofKit(MeshBucket near, MeshBucket far, Frame f, float cx, float cz, float sx, float sz, float y, int seed, bool tank, bool antenna, bool parapet, Color32 parapetCol)
        {
            if (parapet) Parapet(near, f, cx, cz, sx, sz, y, parapetCol);
            int n = 1 + seed % 3;
            for (int i = 0; i < n; i++)
            {
                float u = ((Hash3(seed, i, 1) % 100) / 100f - 0.5f) * (sx - 6f), v = ((Hash3(seed, i, 2) % 100) / 100f - 0.5f) * (sz - 6f);
                Bx(near, f, cx + u, y, cz + v, 2.2f + (i % 2) * 0.8f, 1.4f, 1.6f + (i % 2) * 0.4f, i % 2 == 0 ? Metal : MetalLight);
            }
            // stairwell
            Bx(near, f, cx - sx * 0.25f, y, cz + sz * 0.18f, Mathf.Min(4f, sx * 0.3f), 2.8f, Mathf.Min(4f, sz * 0.3f), Metal);
            if (tank)
            {
                float u = sx * 0.2f, v = -sz * 0.2f;
                foreach (var o in new[] { new Vector2(-0.8f, -0.8f), new Vector2(0.8f, -0.8f), new Vector2(-0.8f, 0.8f), new Vector2(0.8f, 0.8f) })
                    Bx(near, f, cx + u + o.x, y, cz + v + o.y, 0.18f, 1.2f, 0.18f, MetalLight);
                Cy(near, f, cx + u, y + 1.2f, cz + v, 1.3f, 1.3f, 2.2f, 8, new Color32(138, 110, 82, 0));
                Cy(near, f, cx + u, y + 3.4f, cz + v, 1.3f, 0.2f, 0.6f, 8, new Color32(110, 88, 66, 0), false);
            }
            if (antenna)
            {
                Cy(near, f, cx + sx * 0.1f, y, cz, 0.12f, 0.06f, 8f, 5, new Color32(200, 60, 50, 0), false);
                Cy(far, f, cx + sx * 0.1f, y, cz, 0.2f, 0.1f, 8f, 4, new Color32(200, 60, 50, 0), false);
            }
        }

        static void Chimney(MeshBucket near, MeshBucket far, Frame f, float cx, float cz, float baseY, float r0, float r1, float h)
        {
            var brick = new Color32(150, 96, 82, 0);
            Cy(near, f, cx, baseY, cz, r0, r1, h, 9, brick);
            Cy(near, f, cx, baseY + h - 1.6f, cz, r1 * 1.08f, r1 * 1.08f, 0.55f, 9, new Color32(226, 226, 220, 0));
            Cy(far, f, cx, baseY, cz, r0, r1, h, 6, brick);
        }

        // ------------------------------------------------------------ entry point

        public static void AddBuilding(MapGeometry geo, MapSettings cfg, BuildingPlacement b)
        {
            var c3 = new Vector3(b.center.x, 0f, b.center.y);
            var near = geo.At(MapLayer.Building, c3);
            var far = geo.At(MapLayer.BuildingFar, c3);
            var f = new Frame(b.center, b.yaw);
            if (b.style == BuildingStyle.Landmark) { AddLandmark(geo, cfg, b, f, near, far); return; }

            float sx = b.size.x, sz = b.size.y, h = b.height;
            int v = b.variant, offU = v % 7, offV = (v / 7) % 5;
            var roofFlat = NoGlow(Shade(b.wall, 0.55f));
            switch (b.style)
            {
                case BuildingStyle.Tower:
                {
                    float bay = 2.2f + (v % 3) * 0.3f;
                    float podH = 7f;
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, podH, 3.5f, 3.5f, Shade(b.wall, 1.18f), offU, offV, true, roofFlat);
                    ShopFront(geo, near, f, b.front, 0f, 0f, sx, sz, v, true);
                    float tw = sx * 0.78f, td = sz * 0.78f, th = h - podH;
                    float off = (v % 5 - 2) * 0.04f * sx;
                    Body(near, far, f, off, -off, tw, td, podH, th * 0.82f, bay, 3.4f, b.wall, offU, offV, true, roofFlat);
                    float crownY = podH + th * 0.82f;
                    Body(near, far, f, off, -off, tw * 0.62f, td * 0.62f, crownY, th * 0.18f, bay, 3.4f, Shade(b.wall, 0.9f), offU, offV, true, roofFlat);
                    RoofKit(near, far, f, off, -off, tw * 0.62f, td * 0.62f, h, v, v % 2 == 0, true, true, Shade(b.wall, 0.7f));
                    Parapet(near, f, 0f, 0f, sx, sz, podH, Shade(b.wall, 0.8f));
                    break;
                }
                case BuildingStyle.Office:
                {
                    float bay = 3.0f + (v % 3) * 0.5f;
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, bay, 3.5f, b.wall, offU, offV, true, roofFlat);
                    if (v % 4 != 0) ShopFront(geo, near, f, b.front, 0f, 0f, sx, sz, v, b.district == District.Downtown || b.district == District.Commercial);
                    RoofKit(near, far, f, 0f, 0f, sx, sz, h, v, v % 3 == 0, b.type == BuildingType.Tall, true, Shade(b.wall, 0.75f));
                    break;
                }
                case BuildingStyle.Shop:
                {
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 4.2f + (v % 3) * 0.6f, Mathf.Clamp(h / Mathf.Max(1, Mathf.Round(h / 3.6f)), 3f, 4.5f), b.wall, offU, offV, true, roofFlat);
                    ShopFront(geo, near, f, b.front, 0f, 0f, sx, sz, v, true);
                    RoofKit(near, far, f, 0f, 0f, sx, sz, h, v, false, false, true, Shade(b.wall, 0.75f));
                    break;
                }
                case BuildingStyle.Apartment:
                {
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 3.5f, 3.2f, b.wall, offU, offV, true, roofFlat);
                    // entrance block and balconies on the front
                    FaceBox(near, f, b.front, 0f, 0f, sx, sz, 0f, 0f, 3.6f, 3.4f, 1.2f, new Color32(90, 96, 104, 0));
                    for (int i = -1; i <= 1; i += 2)
                        FaceBox(near, f, b.front, 0f, 0f, sx, sz, i * sx * 0.28f, Mathf.Max(3.2f, h * 0.5f), 3.0f, 0.18f, 1.1f, Shade(b.wall, 0.8f));
                    RoofKit(near, far, f, 0f, 0f, sx, sz, h, v, v % 2 == 0, false, true, Shade(b.wall, 0.7f));
                    break;
                }
                case BuildingStyle.House:
                case BuildingStyle.Farmhouse:
                {
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 3.0f, 3.1f, b.wall, offU, offV, true, roofFlat);
                    float rise = Mathf.Min(sx, sz) * 0.3f;
                    SlopedRoof(near, f, 0f, 0f, sx, sz, h, rise, b.roof == RoofKind.Gable, b.accent, b.wall);
                    // far LOD keeps the flat box roof; add a low pyramid so the skyline is not all flat
                    far.AddQuad(f.P(-sx * 0.5f, h, -sz * 0.5f), f.P(sx * 0.5f, h, -sz * 0.5f), f.P(sx * 0.5f, h, sz * 0.5f), f.P(-sx * 0.5f, h, sz * 0.5f), Vector3.up, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, NoGlow(b.accent));
                    // front door, step and a chimney
                    FaceBox(near, f, b.front, 0f, 0f, sx, sz, -sx * 0.18f * ((b.front & 1) == 0 ? 1f : 0f) - sz * 0.18f * ((b.front & 1) == 1 ? 1f : 0f), 0f, 1.1f, 2.1f, 0.14f, new Color32(96, 66, 44, 0));
                    FaceBox(near, f, b.front, 0f, 0f, sx, sz, -sx * 0.18f * ((b.front & 1) == 0 ? 1f : 0f) - sz * 0.18f * ((b.front & 1) == 1 ? 1f : 0f), 0f, 2.2f, 0.2f, 0.7f, new Color32(150, 150, 146, 0));
                    if (v % 5 < 3) Bx(near, f, sx * 0.22f, h, -sz * 0.18f, 0.8f, rise + 1.3f, 0.8f, new Color32(150, 100, 86, 0));
                    break;
                }
                case BuildingStyle.Warehouse:
                {
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 6f, h, b.wall, offU, offV, false, roofFlat);
                    ShedRoof(near, f, 0f, 0f, sx, sz, h, Mathf.Min(2.4f, sz * 0.12f), b.front, b.accent, b.wall);
                    // a darker band along the foot, loading doors on the front
                    int doors = Mathf.Max(1, Mathf.RoundToInt(((b.front & 1) == 0 ? sx : sz) / 11f));
                    float len = (b.front & 1) == 0 ? sx : sz;
                    for (int i = 0; i < doors; i++)
                        FaceBox(near, f, b.front, 0f, 0f, sx, sz, -len * 0.5f + len * (i + 0.5f) / doors, 0f, 3.6f, 3.8f, 0.14f, new Color32(64, 70, 78, 0));
                    FaceBox(near, f, b.front, 0f, 0f, sx, sz, 0f, h - 1.8f, len - 2f, 0.9f, 0.1f, Shade(b.wall, 0.78f));
                    break;
                }
                case BuildingStyle.Factory:
                {
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 6.5f, 6.5f, b.wall, offU, offV, true, roofFlat);
                    Parapet(near, f, 0f, 0f, sx, sz, h, Shade(b.wall, 0.8f));
                    RoofKit(near, far, f, 0f, 0f, sx, sz, h, v, false, false, false, b.wall);
                    float ch = 24f + (v % 4) * 4f;
                    Chimney(near, far, f, -sx * 0.3f, -sz * 0.3f, 0f, 1.4f, 1.0f, ch);
                    if (v % 2 == 0) Chimney(near, far, f, -sx * 0.1f, -sz * 0.3f, 0f, 1.2f, 0.85f, ch - 6f);
                    Cy(near, f, sx * 0.3f, h, sz * 0.2f, 2.2f, 2.2f, 3.2f, 8, new Color32(168, 170, 172, 0));
                    break;
                }
                case BuildingStyle.Barn:
                {
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 5f, h, b.wall, offU, offV, false, roofFlat);
                    SlopedRoof(near, f, 0f, 0f, sx, sz, h, Mathf.Min(sx, sz) * 0.32f, true, b.accent, b.wall);
                    FaceBox(near, f, b.front, 0f, 0f, sx, sz, 0f, 0f, 3.8f, 4.6f, 0.14f, new Color32(236, 232, 220, 0));
                    // silo beside the barn (also in the far LOD)
                    float sxo = sx * 0.5f + 3.2f;
                    Cy(near, f, sxo, 0f, 0f, 2.3f, 2.3f, 10f, 10, new Color32(176, 178, 180, 0));
                    Cy(near, f, sxo, 10f, 0f, 2.3f, 0.2f, 1.8f, 10, new Color32(120, 124, 128, 0), false);
                    Cy(far, f, sxo, 0f, 0f, 2.3f, 2.3f, 10f, 6, new Color32(176, 178, 180, 0));
                    break;
                }
                default:
                    Body(near, far, f, 0f, 0f, sx, sz, 0f, h, 3.5f, 3.5f, b.wall, offU, offV, true, roofFlat);
                    break;
            }
        }

        // ------------------------------------------------------------ lots, decor, drop-off rings

        public static void AddLot(MapGeometry geo, MapSettings cfg, LotPlacement lot)
        {
            float r = lot.yaw * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fwd.y, -fwd.x);
            Vector2 hx = right * (lot.size.x * 0.5f), hz = fwd * (lot.size.y * 0.5f);
            bool concrete = lot.kind == LotKind.Concrete;
            float y = concrete ? cfg.roadHeight + 0.03f : cfg.roadHeight + 0.01f;
            Vector3 V(Vector2 p) => new Vector3(p.x, y, p.y);
            Vector2 c = lot.center;
            Vector3 a = V(c + hx + hz), b = V(c - hx + hz), cc = V(c - hx - hz), d = V(c + hx - hz);
            float k = concrete ? 3f : 8f;
            Vector2 UV(Vector3 p) => new Vector2(p.x / k, p.z / k);
            geo.At(concrete ? MapLayer.Sidewalk : MapLayer.Asphalt, (a + cc) * 0.5f).AddQuad(a, b, cc, d, Vector3.up, UV(a), UV(b), UV(cc), UV(d), new Color32(255, 255, 255, 255));
        }

        public static void AddDecor(MapGeometry geo, DecorPlacement d)
        {
            var bucket = geo.At(MapLayer.Props, d.pos);
            var col = NoGlow(d.color);
            if (d.shape == DecorShape.Box) bucket.AddBox(d.pos, d.size, d.yaw, col);
            else bucket.AddCylinder(d.pos, d.size.x * 0.5f, d.size.x * 0.5f, d.size.y, 10, col);
        }

        /// <summary>The painted drop-off ring: 12 m wide (radius 6 m), 0.5 m thick, laid over the road, the kerb and the sidewalk (its height follows the kerb).</summary>
        public static void AddDropRing(MapGeometry geo, RoadNetworkData net, MapSettings cfg, DestinationPlacement d)
        {
            var line = net.Centerline(d.segment, 3f);
            float half = net.HalfWidth(net.segments[d.segment].kind);
            bool sidewalk = RoadNetworkData.HasSidewalk(net.segments[d.segment].kind);
            float roadY = cfg.roadHeight + 0.025f, walkY = cfg.roadHeight + cfg.curbHeight + 0.025f;
            float Y(Vector2 p)
            {
                float dist = line.DistanceTo(p);
                if (!sidewalk) return dist <= half + 1.5f ? roadY : 0.03f;
                if (dist <= half) return roadY;
                if (dist <= half + cfg.curbSlope) return Mathf.Lerp(roadY, walkY, (dist - half) / cfg.curbSlope);
                if (dist <= half + net.sidewalkWidth) return walkY;
                return 0.03f;
            }
            const int Segs = 56;
            const float R = DestinationCatalog.DropRingRadius;
            Vector2 c = new Vector2(d.drop.x, d.drop.z);
            var kind = SignKind.DropRing;
            var bucket = geo.At(MapLayer.Signs, d.drop);
            var white = new Color32(255, 255, 255, 255);
            Vector2 uvc = UvAtlas(kind, 0.5f, 0.5f);
            for (int i = 0; i < Segs; i++)
            {
                float a0 = i / (float)Segs * Mathf.PI * 2f, a1 = (i + 1) / (float)Segs * Mathf.PI * 2f;
                Vector2 o0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * R, o1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * R;
                Vector2 i0 = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * (R - 0.55f), i1 = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (R - 0.55f);
                Vector3 P(Vector2 p) => new Vector3(p.x, Y(p), p.y);
                bucket.AddQuad(P(i0), P(o0), P(o1), P(i1), Vector3.up, uvc, uvc, uvc, uvc, white);
            }
        }
    }
}
