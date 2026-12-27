using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>PROMPT_64: the light 3D map of a city for the map box of the HUD: ground, roads and buildings as coloured boxes, in a few pieces, one material. Built by "Real Drive > Map > Build map box model"; nothing of the real city is drawn for the map.</summary>
    public sealed class MapBoxModel : ScriptableObject
    {
        public const string ResourceName = "MapBoxModel";
        public Mesh[] pieces = new Mesh[0];
        public Material material;
        /// <summary>Every building box: centre of the foot, half size, yaw (degrees), height. For the tests and for a look at the data.</summary>
        [Serializable] public struct Box { public Vector2 centre, half; public float yaw, height; }
        public Box[] boxes = new Box[0];
        [Tooltip("Hash of the road network the model was built from.")] public int networkHash;
        public int triangles;
        public static MapBoxModel Load() => Resources.Load<MapBoxModel>(RealDrive.Core.SceneNames.WorldAsset(ResourceName));
    }

    /// <summary>Vertices of the map: position, colour, (route distance, grass pattern).</summary>
    public sealed class MapMeshData
    {
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Color32> c = new List<Color32>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
        public const float NotRoute = 1e9f;
        public void Clear() { v.Clear(); c.Clear(); uv.Clear(); t.Clear(); }
        public int Add(Vector3 p, Color32 col, float along = NotRoute, float pattern = 0f) { v.Add(p); c.Add(col); uv.Add(new Vector2(along, pattern)); return v.Count - 1; }
        public void Tri(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }
        /// <summary>A flat triangle that is seen from above, whatever order its corners have.</summary>
        public void Flat(Vector3 a, Vector3 b, Vector3 d, Color32 col, float pattern = 0f) { bool up = Vector3.Cross(b - a, d - a).y >= 0f; int i = Add(a, col, NotRoute, pattern); Add(up ? b : d, col, NotRoute, pattern); Add(up ? d : b, col, NotRoute, pattern); Tri(i, i + 1, i + 2); }
        public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color32 col) { int i = Add(a, col); Add(b, col); Add(d, col); Add(e, col); Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3); }
    }

    /// <summary>
    /// The shapes of the map: strips with mitred corners, round joints, and all roads of a network. A road is drawn three times, each a little higher: white edge, dark road, yellow dashes. As every white layer lies under every dark one,
    /// roads run into each other without a line, gap or step.
    /// </summary>
    public static class MapBoxGeometry
    {
        public const float Layer = 0.07f, EdgeWidth = 1.5f, DashLength = 6f, DashGap = 6f, DashHalf = 0.42f, DeckThickness = 1.4f;
        /// <summary>Heights of the flat layers (m), from the lowest.</summary>
        public const float YGrass = 0f, YWater = Layer, YLand = 2 * Layer, YSand = 3 * Layer, YPaved = 4 * Layer, YAsphalt = 5 * Layer, YSport = 6 * Layer, YEdge = 7 * Layer, YRoad = 8 * Layer, YDash = 9 * Layer, YRoute = 10 * Layer;
        public static readonly Color32 Edge = new Color32(232, 234, 236, 255), Road = new Color32(64, 69, 84, 255), Dash = new Color32(232, 190, 62, 255), DeckSide = new Color32(118, 124, 138, 255);
        public static readonly Color32 RouteEdge = new Color32(10, 44, 110, 255), RouteBlue = new Color32(18, 160, 255, 255), RouteCore = new Color32(190, 240, 255, 255);

        /// <summary>The middle line of a road from node to node, with heights only on a flyover (the city is flat). Lines that start beside their node (separate carriageways) are led to it, so there is no gap.</summary>
        public static List<Vector3> RoadLine(RoadNetworkData net, int i, float tolerance = 0.12f)
        {
            var s = net.segments[i]; var pts = new List<Vector3>(); if (s.HasLine) foreach (var q in s.line) pts.Add(new Vector3(q.x, s.elevated ? Mathf.Max(0f, q.y) : 0f, q.z)); else foreach (var q in net.Centerline(i, 4f).Points) pts.Add(new Vector3(q.x, 0f, q.y));
            Vector3 a = new Vector3(net.nodes[s.a].pos.x, 0f, net.nodes[s.a].pos.y), b = new Vector3(net.nodes[s.b].pos.x, 0f, net.nodes[s.b].pos.y);
            if (Flat(a, pts[0]) > 0.05f) pts.Insert(0, a); if (Flat(b, pts[pts.Count - 1]) > 0.05f) pts.Add(b); return Simplify(pts, tolerance);
        }
        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>Leaves out points that lie nearer than `tolerance` to the line between their neighbours (Douglas-Peucker).</summary>
        public static List<Vector3> Simplify(List<Vector3> p, float tolerance)
        {
            var keep = new bool[p.Count]; keep[0] = keep[p.Count - 1] = true; var open = new Stack<(int, int)>(); open.Push((0, p.Count - 1));
            while (open.Count > 0)
            {
                var (a, b) = open.Pop(); float worst = tolerance; int at = -1; Vector3 d = p[b] - p[a]; float l2 = d.sqrMagnitude;
                for (int i = a + 1; i < b; i++) { float t = l2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p[i] - p[a], d) / l2) : 0f, e = (p[i] - (p[a] + d * t)).magnitude; if (e > worst) { worst = e; at = i; } }
                if (at >= 0) { keep[at] = true; open.Push((a, at)); open.Push((at, b)); }
            }
            var r = new List<Vector3>(); for (int i = 0; i < p.Count; i++) if (keep[i]) r.Add(p[i]); return r;
        }

        /// <summary>Flat strip along a line; the corners are cut on the bisector, sharp ones get a round piece as well. `along0` >= 0: route distance at the first point (it grows along the strip).</summary>
        public static void Strip(MapMeshData m, IReadOnlyList<Vector3> p, float half, float y, Color32 col, float along0 = -1f)
        {
            int n = p.Count, left = -1; float along = along0;
            for (int i = 0; i < n; i++)
            {
                Vector2 q = new Vector2(p[i].x, p[i].z), d0 = i > 0 ? (q - new Vector2(p[i - 1].x, p[i - 1].z)).normalized : Vector2.zero, d1 = i < n - 1 ? (new Vector2(p[i + 1].x, p[i + 1].z) - q).normalized : Vector2.zero; if (i == 0) d0 = d1; if (i == n - 1) d1 = d0;
                Vector2 mid = d0 + d1; float cut = 1f; if (mid.sqrMagnitude < 0.05f) mid = d0; else { mid.Normalize(); cut = Mathf.Min(1.6f, 1f / Mathf.Max(0.2f, Vector2.Dot(mid, d0))); }
                if (i > 0 && along0 >= 0f) along += (q - new Vector2(p[i - 1].x, p[i - 1].z)).magnitude;
                Vector2 side = new Vector2(-mid.y, mid.x) * (half * cut); float a = along0 >= 0f ? along : MapMeshData.NotRoute; int l = m.Add(new Vector3(q.x + side.x, p[i].y + y, q.y + side.y), col, a); m.Add(new Vector3(q.x - side.x, p[i].y + y, q.y - side.y), col, a);
                if (left >= 0) { m.Tri(left, l, left + 1); m.Tri(left + 1, l, l + 1); }
                if (i > 0 && i < n - 1 && Vector2.Dot(d0, d1) < 0.98f) Disc(m, p[i], half, y, col, 12, a);
                left = l;
            }
        }

        public static void Disc(MapMeshData m, Vector3 at, float r, float y, Color32 col, int corners = 16, float along = MapMeshData.NotRoute)
        {
            int first = m.v.Count; for (int k = 0; k < corners; k++) { float a = k * Mathf.PI * 2f / corners; m.Add(new Vector3(at.x + Mathf.Sin(a) * r, at.y + y, at.z + Mathf.Cos(a) * r), col, along); }
            for (int k = 1; k < corners - 1; k++) m.Tri(first, first + k, first + k + 1);
        }

        /// <summary>One road: edge, surface, dashes (not in the junctions: `from` and `to` metres are left out at the ends); a flyover also gets its sides.</summary>
        public static void AddRoad(MapMeshData m, RoadNetworkData net, int i, float from, float to)
        {
            var line = RoadLine(net, i); float half = net.WidthOf(i) * 0.5f; Strip(m, line, half + EdgeWidth, YEdge, Edge); Strip(m, line, half, YRoad, Road);
            if (net.segments[i].elevated) for (int k = 0; k + 1 < line.Count; k++) foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 Corner(int j) { Vector3 a = line[Mathf.Max(0, j - 1)], b = line[Mathf.Min(line.Count - 1, j + 1)]; Vector2 d = new Vector2(b.x - a.x, b.z - a.z).normalized; return line[j] + new Vector3(-d.y, 0f, d.x) * (side * (half + EdgeWidth)) + Vector3.up * YEdge; }
                        Vector3 p = Corner(k), q = Corner(k + 1); Vector3 Low(Vector3 w) => new Vector3(w.x, Mathf.Max(0f, w.y - Mathf.Max(DeckThickness, 0f)), w.z); if (side > 0) m.Quad(p, q, Low(q), Low(p), DeckSide); else m.Quad(q, p, Low(p), Low(q), DeckSide);
                    }
            float total = 0f; for (int k = 1; k < line.Count; k++) total += Flat(line[k - 1], line[k]); float room = total - from - to; int count = Mathf.FloorToInt((room + DashGap) / (DashLength + DashGap)); if (count < 1) return; float s = from + (room - count * DashLength - (count - 1) * DashGap) * 0.5f;
            for (int k = 0; k < count; k++, s += DashLength + DashGap) { Vector3 a = At(line, s), b = At(line, s + DashLength); Vector2 d = new Vector2(b.x - a.x, b.z - a.z).normalized * DashHalf; Vector3 side = new Vector3(-d.y, 0f, d.x), up = Vector3.up * YDash; m.Quad(a + side + up, b + side + up, b - side + up, a - side + up, Dash); }
        }

        public static Vector3 At(List<Vector3> line, float s)
        {
            for (int k = 1; k < line.Count; k++) { float d = Flat(line[k - 1], line[k]); if (s <= d || k == line.Count - 1) return Vector3.LerpUnclamped(line[k - 1], line[k], d > 1e-4f ? Mathf.Clamp01(s / d) : 0f); s -= d; } return line[0];
        }

        /// <summary>The round pieces where roads meet: as wide as the second widest road there, so a wide road that ends at a narrow one makes no bulge on the other side.</summary>
        public static void AddNode(MapMeshData m, RoadNetworkData net, int node)
        {
            float half = 0f, widest = 0f; int roads = 0; for (int i = 0; i < net.segments.Count; i++) if (net.segments[i].a == node || net.segments[i].b == node) { float w = net.WidthOf(i) * 0.5f; roads++; if (w > widest) { half = widest; widest = w; } else half = Mathf.Max(half, w); } if (roads == 0) return; if (roads == 1) half = widest;
            var p = new Vector3(net.nodes[node].pos.x, 0f, net.nodes[node].pos.y); Disc(m, p, half + EdgeWidth, YEdge, Edge); Disc(m, p, half, YRoad, Road);
        }
    }
}