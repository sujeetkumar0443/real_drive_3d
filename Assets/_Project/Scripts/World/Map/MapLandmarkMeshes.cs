using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// PLACEHOLDER meshes of the six landmark destinations (PROMPT_34): hotel, office tower, mall, hospital, home, factory. Built in the building's own frame (+Z towards the road),
    /// each with a recognisable silhouette and a readable name sign (sign atlas cell, two lines). No real brands, no logos.
    /// </summary>
    public static partial class MapMeshBuilder
    {
        static readonly Color32 Gold = new Color32(214, 170, 52, 0), Steel = new Color32(88, 94, 102, 0), White = new Color32(236, 236, 238, 0), Red = new Color32(196, 40, 40, 0);

        static void AddLandmark(MapGeometry geo, MapSettings cfg, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            switch (b.landmark)
            {
                case LandmarkId.Hotel: Hotel(geo, b, f, near, far); break;
                case LandmarkId.Office: OfficeTower(geo, b, f, near, far); break;
                case LandmarkId.Mall: Mall(geo, b, f, near, far); break;
                case LandmarkId.Hospital: Hospital(geo, b, f, near, far); break;
                case LandmarkId.Home: Home(geo, b, f, near, far); break;
                case LandmarkId.Factory: Factory(geo, b, f, near, far); break;
            }
        }

        static void Posts(MeshBucket bk, Frame f, float cx, float cz, float w, float d, float h, Color32 col)
        {
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                    Bx(bk, f, cx + sx * (w * 0.5f - 0.4f), 0f, cz + sz * (d * 0.5f - 0.4f), 0.4f, h, 0.4f, col);
        }

        // ---------------------------------------------------------------- hotel: podium + tall slab tower, gold band, canopy, gold sign

        static void Hotel(MapGeometry geo, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            float w = b.size.x, d = b.size.y, H = b.height;
            var stone = new Color32(190, 176, 152, 255);
            var roof = NoGlow(Shade(stone, 0.6f));
            float podH = 12f;
            Body(near, far, f, 0f, 0f, w, d, 0f, podH, 3.2f, 4f, stone, 1, 1, true, roof);
            Bx(near, f, 0f, podH - 0.8f, 0f, w + 0.5f, 0.8f, d + 0.5f, Gold);
            float tw = 28f, td = 18f, tz = -d * 0.5f + td * 0.5f + 1f;
            Body(near, far, f, 0f, tz, tw, td, podH, H - podH - 7f, 2.8f, 3.4f, Shade(stone, 0.94f), 2, 1, true, roof);
            Body(near, far, f, 0f, tz, tw * 0.74f, td * 0.74f, H - 7f, 7f, 2.8f, 3.5f, Shade(Gold, 1f), 3, 1, false, roof);
            Bx(near, f, 0f, H - 7.9f, tz, tw + 0.6f, 0.9f, td + 0.6f, Gold);
            RoofKit(near, far, f, 0f, tz, tw * 0.74f, td * 0.74f, H, 11, false, true, true, Gold);
            // entrance: dark glass doors, a gold canopy on four posts, the gold name sign on the podium
            Bx(near, f, 0f, 0.1f, d * 0.5f + 0.1f, 11f, 3.7f, 0.2f, DarkGlass);
            Bx(near, f, 0f, 4.7f, d * 0.5f + 4.6f, 17f, 0.5f, 9.2f, Gold);
            Bx(far, f, 0f, 4.7f, d * 0.5f + 4.6f, 17f, 0.5f, 9.2f, Gold);
            Posts(near, f, 0f, d * 0.5f + 4.6f, 17f, 9.2f, 4.7f, Steel);
            // PROMPT_35: the name sign sits clearly above the canopy (canopy top 5.2 m, sign 6.8 - 11.8 m), still inside the podium height
            SignPanel(geo, f.P(0f, 9.3f, d * 0.5f + 0.15f), f.Dir(0f, 0f, 1f), 12f, 5f, SignKind.Hotel, false);
            // flags: two poles in front
            foreach (float sx in new[] { -12f, 12f }) Cy(near, f, sx, 0f, d * 0.5f + 3f, 0.08f, 0.06f, 8f, 5, Steel, false);
        }

        // ---------------------------------------------------------------- office tower: glass shaft, stepped crown, spire, plaza

        static void OfficeTower(MapGeometry geo, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            float w = b.size.x, d = b.size.y, H = b.height;
            var glass = new Color32(86, 114, 142, 255);
            var roof = NoGlow(Shade(glass, 0.6f));
            Body(near, far, f, 0f, 0f, w, d, 0f, 6f, 3.5f, 6f, new Color32(214, 214, 218, 255), 0, 0, true, roof);
            Body(near, far, f, 0f, 0f, w - 4f, d - 4f, 6f, H * 0.72f, 2.2f, 3.4f, glass, 2, 2, true, roof);
            float y1 = 6f + H * 0.72f;
            Body(near, far, f, 0f, 0f, w - 10f, d - 10f, y1, H * 0.15f, 2.2f, 3.4f, Shade(glass, 1.12f), 3, 2, true, roof);
            float y2 = y1 + H * 0.15f;
            Body(near, far, f, 0f, 0f, w - 18f, d - 18f, y2, H - y2, 2.2f, 3.4f, Shade(glass, 0.92f), 1, 2, true, roof);
            RoofKit(near, far, f, 0f, 0f, w - 18f, d - 18f, H, 7, false, false, true, Steel);
            Cy(near, f, 0f, H, 0f, 0.35f, 0.08f, 16f, 6, Red, false);
            Cy(far, f, 0f, H, 0f, 0.5f, 0.1f, 16f, 4, Red, false);
            // window-washing gantry on the first setback
            Bx(near, f, 0f, y1, 0f, w - 12f, 1.2f, 1.4f, Steel);
            // lobby: glass doors, steel canopy and the name sign above it
            Bx(near, f, 0f, 0.1f, d * 0.5f + 0.1f, 12f, 4.2f, 0.2f, DarkGlass);
            Bx(near, f, 0f, 4.6f, d * 0.5f + 3.2f, 14f, 0.4f, 6.4f, Steel);
            Posts(near, f, 0f, d * 0.5f + 3.2f, 14f, 6.4f, 4.6f, Steel);
            SignPanel(geo, f.P(0f, 10f, d * 0.5f - 1.9f), f.Dir(0f, 0f, 1f), 16f, 8f, SignKind.Office, false);
        }

        // ---------------------------------------------------------------- mall: wide low box, glass atrium, big roof sign, parking lot with light poles

        static void Mall(MapGeometry geo, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            float w = b.size.x, d = b.size.y, H = b.height;
            var cream = new Color32(216, 206, 190, 255);
            var roof = NoGlow(Shade(cream, 0.6f));
            Body(near, far, f, 0f, 0f, w, d, 0f, H, 6f, 5.5f, cream, 1, 0, true, roof);
            Bx(near, f, 0f, H - 1.6f, 0f, w + 0.4f, 1.3f, d + 0.4f, new Color32(190, 62, 58, 0));
            RoofKit(near, far, f, -w * 0.28f, -d * 0.1f, w * 0.3f, d * 0.5f, H, 5, false, false, true, Steel);
            RoofKit(near, far, f, w * 0.25f, -d * 0.1f, w * 0.3f, d * 0.5f, H, 8, true, false, false, Steel);
            // atrium: glass box in front of the entrance with a white roof slab
            Bx(near, f, 0f, 0f, d * 0.5f + 5f, 22f, 9f, 10f, new Color32(112, 152, 172, 0));
            Bx(far, f, 0f, 0f, d * 0.5f + 5f, 22f, 9f, 10f, new Color32(112, 152, 172, 0));
            Bx(near, f, 0f, 9f, d * 0.5f + 5f, 22.8f, 0.5f, 10.8f, White);
            Bx(near, f, 0f, 0.1f, d * 0.5f + 10.05f, 14f, 3.6f, 0.2f, DarkGlass);
            // the big roof sign on a dark frame
            Bx(near, f, 0f, H, d * 0.5f - 3f, 26f, 14f, 0.7f, new Color32(40, 42, 48, 0));
            Bx(far, f, 0f, H, d * 0.5f - 3f, 26f, 14f, 0.7f, new Color32(40, 42, 48, 0));
            SignPanel(geo, f.P(0f, H + 7f, d * 0.5f - 2.6f), f.Dir(0f, 0f, 1f), 24f, 12f, SignKind.Mall, false);
            // parking lot light poles
            foreach (float x in new[] { -32f, -11f, 11f, 32f })
            {
                Cy(near, f, x, 0f, d * 0.5f + 17f, 0.14f, 0.1f, 8f, 6, Steel);
                Bx(near, f, x, 8f, d * 0.5f + 17f, 0.9f, 0.18f, 0.5f, MetalLight);
            }
        }

        // ---------------------------------------------------------------- hospital: white block, red cross, name sign, canopy, helipad on the roof

        static void Hospital(MapGeometry geo, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            float w = b.size.x, d = b.size.y;
            float bodyH = 22f;
            var white = new Color32(232, 232, 236, 255);
            var roof = NoGlow(Shade(white, 0.72f));
            Body(near, far, f, 0f, 0f, w, d, 0f, bodyH, 3.5f, 3.7f, white, 0, 0, true, roof);
            Bx(near, f, 0f, bodyH, 0f, w + 0.4f, 0.5f, d + 0.4f, new Color32(190, 192, 198, 0));
            Parapet(near, f, 0f, 0f, w, d, bodyH + 0.5f, new Color32(214, 214, 220, 0));
            // helipad: dark disc with a white ring and an H
            float hy = bodyH + 0.5f, hxc = -w * 0.25f;
            Cy(near, f, hxc, hy, 0f, 8.4f, 8.4f, 0.4f, 20, new Color32(62, 66, 72, 0));
            Cy(near, f, hxc, hy + 0.4f, 0f, 7.4f, 7.4f, 0.04f, 20, new Color32(246, 246, 240, 0));
            Cy(near, f, hxc, hy + 0.4f, 0f, 6.7f, 6.7f, 0.09f, 20, new Color32(62, 66, 72, 0));
            float hh = hy + 0.49f;
            Bx(near, f, hxc - 2.2f, hh, 0f, 0.9f, 0.05f, 5.4f, new Color32(246, 246, 240, 0));
            Bx(near, f, hxc + 2.2f, hh, 0f, 0.9f, 0.05f, 5.4f, new Color32(246, 246, 240, 0));
            Bx(near, f, hxc, hh, 0f, 3.6f, 0.05f, 0.9f, new Color32(246, 246, 240, 0));
            Bx(far, f, hxc, bodyH, 0f, 16f, 0.6f, 16f, new Color32(62, 66, 72, 0));
            // red cross on a white panel, upper right of the front
            float fz = d * 0.5f;
            Bx(near, f, w * 0.30f, 11.5f, fz + 0.05f, 10.5f, 10.5f, 0.2f, new Color32(246, 246, 246, 0));
            Bx(near, f, w * 0.30f, 12.5f, fz + 0.25f, 3f, 8.5f, 0.3f, Red);
            Bx(near, f, w * 0.30f, 15.0f, fz + 0.25f, 8.5f, 3f, 0.3f, Red);
            SignPanel(geo, f.P(-w * 0.2f, 15.5f, fz + 0.15f), f.Dir(0f, 0f, 1f), 20f, 10f, SignKind.Hospital, false);
            // entrance canopy with a red stripe, ambulance bay marking
            Bx(near, f, 0f, 0.1f, fz + 0.1f, 9f, 3.6f, 0.2f, DarkGlass);
            Bx(near, f, 0f, 4.4f, fz + 3.6f, 14f, 0.5f, 7.2f, White);
            Bx(near, f, 0f, 4.9f, fz + 3.6f, 14.2f, 0.3f, 7.4f, Red);
            Posts(near, f, 0f, fz + 3.6f, 14f, 7.2f, 4.4f, MetalLight);
        }

        // ---------------------------------------------------------------- home: a house with hip roof, porch, garage, hedges, driveway (lot) and a name sign

        static void Home(MapGeometry geo, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            float w = b.size.x, d = b.size.y, H = b.height;
            var wall = new Color32(244, 228, 168, 255);      // PROMPT_35: warm yellow walls and a blue roof, no other house has this combination (the others are cream / red tile)
            var tile = new Color32(36, 92, 150, 255);
            Body(near, far, f, 0f, 0f, w, d, 0f, H, 3.0f, 3.2f, wall, 2, 1, true, NoGlow(tile));
            SlopedRoof(near, f, 0f, 0f, w, d, H, 3.6f, false, tile, wall);
            far.AddQuad(f.P(-w * 0.5f, H, -d * 0.5f), f.P(w * 0.5f, H, -d * 0.5f), f.P(w * 0.5f, H, d * 0.5f), f.P(-w * 0.5f, H, d * 0.5f), Vector3.up, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, NoGlow(tile));
            float fz = d * 0.5f;
            Bx(near, f, -3f, 0f, fz + 0.06f, 1.2f, 2.2f, 0.12f, new Color32(96, 66, 44, 0));                // front door
            Bx(near, f, -3f, 2.6f, fz + 1.1f, 3.8f, 0.2f, 2.2f, tile);                                       // porch roof
            Bx(near, f, -4.7f, 0f, fz + 2f, 0.16f, 2.6f, 0.16f, White); Bx(near, f, -1.3f, 0f, fz + 2f, 0.16f, 2.6f, 0.16f, White);
            Bx(near, f, 4.2f, 0f, fz + 0.06f, 4.2f, 2.5f, 0.12f, new Color32(214, 212, 204, 0));              // garage door
            Bx(near, f, 4.4f, H, -2.5f, 0.9f, 3.4f, 0.9f, new Color32(150, 100, 86, 0));                      // chimney
            // garden: hedges along both sides of the lawn, a low front hedge with a gap for the path
            var green = new Color32(52, 104, 48, 0);
            float lawn = 13f;
            Bx(near, f, -w * 0.5f - 2.2f, 0f, fz + lawn * 0.5f, 0.9f, 0.9f, lawn, green);
            Bx(near, f, w * 0.5f + 2.2f, 0f, fz + lawn * 0.5f, 0.9f, 0.9f, lawn, green);
            // low white picket fence along the front of the garden, with a gap for the path and a gap for the driveway; flower beds under the windows
            var picket = new Color32(240, 240, 232, 0);
            foreach (var seg in new[] { new Vector2(-w * 0.5f - 2.2f, -4.4f), new Vector2(-1.6f, 3.0f), new Vector2(7.6f, w * 0.5f + 2.2f) })
                Bx(near, f, (seg.x + seg.y) * 0.5f, 0f, fz + lawn, seg.y - seg.x, 0.9f, 0.1f, picket);
            Bx(near, f, -5.2f, 0f, fz + 0.9f, 1.8f, 0.45f, 0.9f, new Color32(214, 82, 120, 0));
            Bx(near, f, 0.2f, 0f, fz + 0.9f, 1.8f, 0.45f, 0.9f, new Color32(236, 196, 60, 0));
            Bx(near, f, -w * 0.5f - 0.9f, 0f, -1f, 0.5f, 0.45f, 4f, new Color32(214, 82, 120, 0));
            // name sign on a post near the road
            Cy(near, f, -w * 0.5f - 0.2f, 0f, fz + lawn - 0.6f, 0.05f, 0.05f, 1.7f, 5, Steel, false);
            SignPanel(geo, f.P(-w * 0.5f - 0.2f, 1.45f, fz + lawn - 0.5f), f.Dir(0f, 0f, 1f), 2.6f, 1.3f, SignKind.Home, true);
            Bx(near, f, w * 0.5f - 0.5f, 0f, fz + lawn - 0.5f, 0.4f, 1.1f, 0.3f, new Color32(60, 70, 130, 0));   // mailbox
        }

        // ---------------------------------------------------------------- factory: big hall with a sloped roof, two chimneys, tanks, loading dock

        static void Factory(MapGeometry geo, BuildingPlacement b, Frame f, MeshBucket near, MeshBucket far)
        {
            float w = b.size.x, d = b.size.y, H = b.height;
            var wall = new Color32(132, 138, 144, 255);
            Body(near, far, f, 0f, 0f, w, d, 0f, H, 7f, 6.5f, wall, 1, 1, true, NoGlow(Shade(wall, 0.6f)));
            ShedRoof(near, f, 0f, 0f, w, d, H, 2.6f, 0, new Color32(104, 110, 118, 255), wall);
            // dock doors on the front
            for (int i = -1; i <= 1; i++) Bx(near, f, i * 15f, 0f, d * 0.5f + 0.07f, 6f, 4.6f, 0.14f, new Color32(66, 72, 80, 0));
            SignPanel(geo, f.P(0f, 8.6f, d * 0.5f + 0.2f), f.Dir(0f, 0f, 1f), 16f, 8f, SignKind.Factory, false);
            Chimney(near, far, f, -w * 0.38f, -d * 0.3f, 0f, 2.1f, 1.5f, 40f);
            Chimney(near, far, f, -w * 0.24f, -d * 0.36f, 0f, 1.7f, 1.2f, 32f);
            // storage tanks behind the hall
            Cy(near, f, w * 0.3f, 0f, -d * 0.5f - 5f, 4f, 4f, 9f, 12, new Color32(170, 172, 176, 0));
            Cy(far, f, w * 0.3f, 0f, -d * 0.5f - 5f, 4f, 4f, 9f, 6, new Color32(170, 172, 176, 0));
            Cy(near, f, w * 0.1f, 0f, -d * 0.5f - 5f, 3.2f, 3.2f, 7f, 12, new Color32(188, 160, 120, 0));
            Bx(near, f, w * 0.2f, 8.6f, -d * 0.5f - 5f, w * 0.2f + 3f, 0.4f, 0.5f, Steel);            // pipe between the tanks
            // loading dock on the right side: platform, doors, two trailers
            float dockX = w * 0.5f + 1.5f;
            Bx(near, f, dockX, 0f, 0f, 3f, 1.2f, 30f, new Color32(168, 168, 162, 0));
            Bx(far, f, dockX, 0f, 0f, 3f, 1.2f, 30f, new Color32(168, 168, 162, 0));
            for (int i = -1; i <= 1; i++) Bx(near, f, w * 0.5f + 0.07f, 1.2f, i * 9f, 0.14f, 3.4f, 4.2f, new Color32(66, 72, 80, 0));
            Bx(near, f, dockX + 0.2f, 0f, -9f, 2.6f, 3.4f, 12.5f, new Color32(214, 214, 208, 0));
            Bx(near, f, dockX + 0.2f, 0f, 9f, 2.6f, 3.4f, 12.5f, new Color32(60, 100, 150, 0));
        }
    }
}
