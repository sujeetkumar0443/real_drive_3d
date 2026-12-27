using System;
using RealDrive.Traffic;
using UnityEngine;

namespace RealDrive.Navigation
{
    /// <summary>
    /// The minimap's picture of the city: roads drawn once from the lane graph into a small texture (light grey roads on a dark background). The moving parts (player, markers, route) are drawn on top as UI,
    /// so the minimap costs no extra camera, no extra geometry and no per-frame rendering work.
    /// </summary>
    public sealed class MinimapData
    {
        public Texture2D roads;
        public Texture2D route;
        public float halfSize;           // world half extent (m): the texture covers [-halfSize, halfSize] in x and z
        Color32[] _routePixels;
        public int RouteSize => route.width;

        static readonly Color32 Bg = new Color32(16, 20, 26, 255), Road = new Color32(178, 182, 190, 255), RouteColor = new Color32(40, 210, 255, 255);

        public static MinimapData Bake(LaneGraphData g, int size = 768, int routeSize = 512)
        {
            if (g.lanes.Length > 0 && g.lanes[0].cum == null) g.Prepare();
            float extent = 100f;
            foreach (var l in g.lanes) foreach (var p in l.points) extent = Mathf.Max(extent, Mathf.Abs(p.x), Mathf.Abs(p.y));
            var d = new MinimapData { halfSize = extent + 40f };
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = Bg;
            float ppm = size / (2f * d.halfSize);
            int radius = Mathf.Max(1, Mathf.RoundToInt(4.2f * ppm));
            foreach (var l in g.lanes)
                for (int i = 0; i + 1 < l.points.Length; i++) Line(px, size, d.halfSize, l.points[i], l.points[i + 1], radius, Road);
            d.roads = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "MinimapRoads", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            d.roads.SetPixels32(px); d.roads.Apply(false, true);
            d._routePixels = new Color32[routeSize * routeSize];
            d.route = new Texture2D(routeSize, routeSize, TextureFormat.RGBA32, false) { name = "MinimapRoute", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            d.route.SetPixels32(d._routePixels); d.route.Apply(false, false);
            return d;
        }

        /// <summary>Redraws the route layer (only when the route changed). Clears the buffer, stamps the polyline, uploads once.</summary>
        public void DrawRoute(NavRoute r)
        {
            Array.Clear(_routePixels, 0, _routePixels.Length);
            if (r != null && r.Valid)
            {
                int size = route.width; float ppm = size / (2f * halfSize);
                int radius = Mathf.Max(1, Mathf.RoundToInt(3.6f * ppm));
                for (int i = 0; i + 1 < r.points.Count; i++) Line(_routePixels, size, halfSize, r.points[i], r.points[i + 1], radius, RouteColor);
            }
            route.SetPixels32(_routePixels); route.Apply(false, false);
        }

        static void Line(Color32[] px, int size, float half, Vector2 a, Vector2 b, int radius, Color32 c)
        {
            float k = size / (2f * half);
            float ax = (a.x + half) * k, ay = (a.y + half) * k, bx = (b.x + half) * k, by = (b.y + half) * k;
            float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(1f, radius * 0.6f)));
            int r2 = radius * radius;
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps; int cx = Mathf.RoundToInt(Mathf.Lerp(ax, bx, t)), cy = Mathf.RoundToInt(Mathf.Lerp(ay, by, t));
                for (int y = -radius; y <= radius; y++)
                {
                    int yy = cy + y; if (yy < 0 || yy >= size) continue;
                    for (int x = -radius; x <= radius; x++)
                    {
                        if (x * x + y * y > r2) continue;
                        int xx = cx + x; if (xx < 0 || xx >= size) continue;
                        px[yy * size + xx] = c;
                    }
                }
            }
        }
    }
}
