using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>One bridge: the part of a road centre line that crosses the river channel (or any water). Roads stay at y = 0, the terrain is carved below them.</summary>
    public sealed class BridgeSpan
    {
        public string name;
        public int segment;
        public RoadKind kind;
        public Polyline2D line;
        public float s0, s1;           // arc length range on the segment centre line
        public float deckHalfWidth;    // from the centre line to the outer edge of the road surface / sidewalk
        public float Length => s1 - s0;
        public Vector2 Start => line.PointAt(s0);
        public Vector2 End => line.PointAt(s1);
        public Vector2 Mid => line.PointAt((s0 + s1) * 0.5f);
        /// <summary>True when the ground point lies on the deck (within the deck width of the centre line between s0 and s1), plus a margin.</summary>
        public bool Contains(Vector2 p, float margin = 0f)
        {
            float r = deckHalfWidth + margin;
            for (float s = s0; s <= s1 + 0.01f; s += 2f) if ((line.PointAt(Mathf.Min(s, s1)) - p).sqrMagnitude <= r * r) return true;
            return false;
        }
    }

    /// <summary>Finds the bridges of a road network and builds their meshes (deck slab, parapets, piers). All PLACEHOLDER concrete, vertex colours only.</summary>
    public static class MapBridges
    {
        public const float DeckThickness = 0.9f;
        public const float DeckTop = 0.0f;           // just below the road surface (0.04)
        public const float ParapetHeight = 0.95f;
        public const float Pad = 5f;                 // bridge runs this far onto dry, flat ground at both ends
        public const float SectionStep = 2.5f;

        static readonly Color32 DeckTopColour = new Color32(150, 150, 146, 0);
        static readonly Color32 DeckUnderColour = new Color32(104, 104, 102, 0);
        static readonly Color32 ParapetColour = new Color32(176, 176, 170, 0);
        static readonly Color32 ParapetCapColour = new Color32(198, 198, 192, 0);
        static readonly Color32 PierColour = new Color32(128, 128, 124, 0);

        public static float DeckHalfWidth(RoadNetworkData net, RoadKind kind)
        {
            float half = net.HalfWidth(kind);
            return half + (RoadNetworkData.HasSidewalk(kind) ? net.sidewalkWidth : 1.0f);
        }

        static bool Wet(Vector2 p) => MapTerrain.InRiverCorridor(p, 0f) || MapTerrain.InLakeCorridor(p, 0f);

        public static List<BridgeSpan> Find(RoadNetworkData net)
        {
            var result = new List<BridgeSpan>();
            for (int i = 0; i < net.segments.Count; i++)
            {
                var seg = net.segments[i];
                var line = net.Centerline(i, 3f);
                float len = line.Length;
                float start = -1f;
                for (float s = 0f; s <= len + 0.001f; s += 1.5f)
                {
                    bool wet = Wet(line.PointAt(Mathf.Min(s, len)));
                    if (wet && start < 0f) start = s;
                    if ((!wet || s + 1.5f > len) && start >= 0f)
                    {
                        float end = wet ? len : s;
                        result.Add(new BridgeSpan
                        {
                            segment = i, kind = seg.kind, line = line,
                            s0 = Mathf.Max(0f, start - Pad), s1 = Mathf.Min(len, end + Pad),
                            deckHalfWidth = DeckHalfWidth(net, seg.kind),
                        });
                        start = -1f;
                    }
                }
            }
            // merge spans of the same segment that are very close, name them west to east
            result.Sort((a, b) => a.Mid.x.CompareTo(b.Mid.x));
            for (int i = 0; i < result.Count; i++) result[i].name = $"Bridge_{i + 1}_{result[i].kind}";
            return result;
        }

        /// <summary>Piers of one bridge: positions along the span (arc length) - at least two.</summary>
        public static float[] PierPositions(BridgeSpan b)
        {
            int count = Mathf.Max(2, Mathf.RoundToInt(b.Length / 22f));
            var s = new float[count];
            for (int j = 0; j < count; j++) s[j] = b.s0 + b.Length * (j + 1) / (count + 1);
            return s;
        }

        /// <summary>Deck, parapets and piers as one bucket (world coordinates).</summary>
        public static MeshBucket Build(BridgeSpan b, int terrainSeed = MapTerrain.DefaultSeed)
        {
            var bucket = new MeshBucket();
            int n = Mathf.Max(2, Mathf.CeilToInt(b.Length / SectionStep));
            var c = new Vector2[n + 1]; var nrm = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float s = Mathf.Lerp(b.s0, b.s1, i / (float)n);
                c[i] = b.line.PointAt(s);
                Vector2 t = b.line.SmoothTangentAt(s, 2f);
                nrm[i] = new Vector2(-t.y, t.x);                      // left of the direction of travel
            }
            float w = b.deckHalfWidth, wo = w + 0.35f;               // slab is a little wider than the road
            float yTop = DeckTop, yBot = DeckTop - DeckThickness;
            Vector3 V(int i, float lateral, float y) => new Vector3(c[i].x + nrm[i].x * lateral, y, c[i].y + nrm[i].y * lateral);
            Vector3 Nrm3(int i, float sign) => new Vector3(nrm[i].x * sign, 0f, nrm[i].y * sign);
            var uv = Vector2.zero;
            float pw = 0.32f, ph = ParapetHeight;                    // parapet wall: 0.32 m thick, centred on the slab edge line w

            for (int i = 0; i < n; i++)
            {
                int j = i + 1;
                // slab: top, underside, outer sides
                bucket.AddQuad(V(i, wo, yTop), V(j, wo, yTop), V(j, -wo, yTop), V(i, -wo, yTop), Vector3.up, uv, uv, uv, uv, DeckTopColour);
                bucket.AddQuad(V(i, wo, yBot), V(j, wo, yBot), V(j, -wo, yBot), V(i, -wo, yBot), Vector3.down, uv, uv, uv, uv, DeckUnderColour);
                bucket.AddQuad(V(i, wo, yBot), V(j, wo, yBot), V(j, wo, yTop), V(i, wo, yTop), (Nrm3(i, 1f) + Nrm3(j, 1f)).normalized, uv, uv, uv, uv, DeckUnderColour);
                bucket.AddQuad(V(i, -wo, yBot), V(j, -wo, yBot), V(j, -wo, yTop), V(i, -wo, yTop), (Nrm3(i, -1f) + Nrm3(j, -1f)).normalized, uv, uv, uv, uv, DeckUnderColour);
                // parapets on both sides (inner face, outer face, top)
                foreach (float side in new[] { 1f, -1f })
                {
                    float a = side * (wo - pw * 0.5f - 0.05f), bb = side * (wo + pw * 0.5f - 0.05f);   // inner / outer lateral
                    Vector3 nIn = (Nrm3(i, -side) + Nrm3(j, -side)).normalized, nOut = -nIn;
                    bucket.AddQuad(V(i, a, yTop), V(j, a, yTop), V(j, a, yTop + ph), V(i, a, yTop + ph), nIn, uv, uv, uv, uv, ParapetColour);
                    bucket.AddQuad(V(i, bb, yTop), V(j, bb, yTop), V(j, bb, yTop + ph), V(i, bb, yTop + ph), nOut, uv, uv, uv, uv, ParapetColour);
                    bucket.AddQuad(V(i, a, yTop + ph), V(j, a, yTop + ph), V(j, bb, yTop + ph), V(i, bb, yTop + ph), Vector3.up, uv, uv, uv, uv, ParapetCapColour);
                }
            }
            // arched fascia girders on both sides (PROMPT_34): a deep girder that is deepest at the middle, with an arched underside, drawn outside the slab edge
            var girder = new Color32(122, 126, 132, 0); var girderTop = new Color32(168, 170, 174, 0);
            for (int i = 0; i < n; i++)
            {
                int j = i + 1;
                float ti = Mathf.Sin(Mathf.PI * i / n), tj = Mathf.Sin(Mathf.PI * j / n);
                float di = 0.5f + 1.6f * ti, dj = 0.5f + 1.6f * tj;                     // girder depth below the deck top: 0.5 m at the ends, 2.1 m in the middle
                foreach (float side in new[] { 1f, -1f })
                {
                    float o = side * (wo + 0.12f), q = side * (wo - 0.1f);
                    Vector3 nOut = (Nrm3(i, side) + Nrm3(j, side)).normalized;
                    bucket.AddQuad(V(i, o, yTop - di), V(j, o, yTop - dj), V(j, o, yTop + ph * 0.55f), V(i, o, yTop + ph * 0.55f), nOut, uv, uv, uv, uv, girder);
                    bucket.AddQuad(V(i, o, yTop - di), V(i, q, yTop - di), V(j, q, yTop - dj), V(j, o, yTop - dj), Vector3.down, uv, uv, uv, uv, DeckUnderColour);
                    bucket.AddQuad(V(i, o, yTop + ph * 0.55f), V(j, o, yTop + ph * 0.55f), V(j, q, yTop + ph * 0.55f), V(i, q, yTop + ph * 0.55f), Vector3.up, uv, uv, uv, uv, girderTop);
                }
            }
            // end faces of the slab and parapet ends (closed solid)
            foreach (int e in new[] { 0, n })
            {
                float dirSign = e == 0 ? -1f : 1f;
                Vector2 t = new Vector2(nrm[e].y, -nrm[e].x) * dirSign;     // outward along the road
                Vector3 outN = new Vector3(t.x, 0f, t.y);
                bucket.AddQuad(V(e, wo, yBot), V(e, -wo, yBot), V(e, -wo, yTop), V(e, wo, yTop), outN, uv, uv, uv, uv, DeckUnderColour);
                foreach (float side in new[] { 1f, -1f })
                {
                    float a = side * (wo - pw * 0.5f - 0.05f), bb = side * (wo + pw * 0.5f - 0.05f);
                    bucket.AddQuad(V(e, a, yTop), V(e, bb, yTop), V(e, bb, yTop + ph), V(e, a, yTop + ph), outN, uv, uv, uv, uv, ParapetColour);
                }
            }

            // piers: two columns per pier line, from below the ground up to the underside of the deck
            foreach (float s in PierPositions(b))
            {
                Vector2 p = b.line.PointAt(s), t = b.line.SmoothTangentAt(s, 2f), nn = new Vector2(-t.y, t.x);
                float yaw = Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg;
                foreach (float side in new[] { 0.55f, -0.55f })
                {
                    Vector2 q = p + nn * (w * side);
                    float low = float.MaxValue;
                    for (int k = 0; k < 5; k++)
                    {
                        Vector2 r = q + new Vector2(k == 1 ? 1f : k == 2 ? -1f : 0f, k == 3 ? 1f : k == 4 ? -1f : 0f);
                        low = Mathf.Min(low, MapTerrain.Height(r.x, r.y, terrainSeed));
                    }
                    float bottom = low - 1.2f;
                    float height = yBot - bottom;
                    if (height < 0.5f) continue;
                    bucket.AddBox(new Vector3(q.x, bottom, q.y), new Vector3(2.4f, height, 1.9f), yaw, PierColour);
                }
            }
            return bucket;
        }
    }
}
