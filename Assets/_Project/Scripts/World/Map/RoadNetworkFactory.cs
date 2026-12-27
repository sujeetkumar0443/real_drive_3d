using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// Builds the default first-world road network (the old 1 km core, PROMPT_34: plus the outer band, about 1.5 km x 1.5 km): a 5x5 street grid with two curved streets and
    /// one removed link (3-way junctions), a ring road whose south side is the long straight "highway", eight spokes
    /// joining grid and ring, and one cul-de-sac. Deterministic for a seed (the seed only varies the street curvature).
    /// </summary>
    public static class RoadNetworkFactory
    {
        public const float GridStep = 120f;
        public const int GridCount = 5;                 // 5 x 5 nodes, coordinates -240..240
        public const float RingHalf = 400f;
        public const float RingCorner = 250f;

        public static RoadNetworkData CreateDefault(int seed)
        {
            var net = ScriptableObject.CreateInstance<RoadNetworkData>();
            net.seed = seed;
            net.name = "RoadNetwork_Default";
            FillDefault(net);
            return net;
        }

        public static void FillDefault(RoadNetworkData net)
        {
            net.nodes.Clear(); net.segments.Clear();
            var rng = new System.Random(net.seed * 7919 + 13);
            var index = new Dictionary<Vector2Int, int>();

            int Node(float x, float z, bool cul = false)
            {
                var key = new Vector2Int(Mathf.RoundToInt(x * 10f), Mathf.RoundToInt(z * 10f));
                if (index.TryGetValue(key, out int id)) return id;
                id = net.nodes.Count;
                net.nodes.Add(new RoadNode { pos = new Vector2(x, z), culDeSac = cul });
                index[key] = id;
                return id;
            }
            void Road(int a, int b, RoadKind kind) => net.segments.Add(new RoadSegment { a = a, b = b, kind = kind });
            void Curve(int a, int b, RoadKind kind, float controlX, float controlZ) =>
                net.segments.Add(new RoadSegment { a = a, b = b, kind = kind, curved = true, control = new Vector2(controlX, controlZ) });
            System.Func<float, float, bool, int> nodeFn = Node;
            System.Action<int, int, RoadKind> roadFn = Road;
            System.Action<int, int, RoadKind, float, float> curveFn = Curve;

            float G(int i) => (i - (GridCount - 1) * 0.5f) * GridStep;

            // --- grid (5 x 5 nodes) ---
            for (int i = 0; i < GridCount; i++)
                for (int j = 0; j < GridCount; j++) Node(G(i), G(j));

            for (int i = 0; i < GridCount; i++)
                for (int j = 0; j < GridCount; j++)
                {
                    int me = Node(G(i), G(j));
                    // link east
                    if (i + 1 < GridCount && !(i == 2 && j == 2))   // removed link (0,0)-(120,0): makes two 3-way junctions
                    {
                        int to = Node(G(i + 1), G(j));
                        if (j == GridCount - 1 && i == 1)            // curved north street (-120,240)-(0,240)
                        {
                            float bulge = 26f + rng.Next(0, 9);
                            Curve(me, to, RoadKind.Street, (G(i) + G(i + 1)) * 0.5f, G(j) + bulge * 2f);
                        }
                        else Road(me, to, RoadKind.Street);
                    }
                    // link north
                    if (j + 1 < GridCount)
                    {
                        int to = Node(G(i), G(j + 1));
                        if (i == GridCount - 1 && j == 1)            // curved east street (240,-120)-(240,0)
                        {
                            float bulge = 22f + rng.Next(0, 9);
                            Curve(me, to, RoadKind.Street, G(i) + bulge * 2f, (G(j) + G(j + 1)) * 0.5f);
                        }
                        else Road(me, to, RoadKind.Street);
                    }
                }

            // --- ring road: straight sides with junction nodes at the spokes, curved corners ---
            float R = RingHalf, C = RingCorner;
            float s1 = G(1), s3 = G(3);
            // south (highway straight), east, north, west
            int[] south = { Node(-C, -R), Node(s1, -R), Node(s3, -R), Node(C, -R) };
            int[] east = { Node(R, -C), Node(R, s1), Node(R, s3), Node(R, C) };
            int[] north = { Node(C, R), Node(s3, R), Node(s1, R), Node(-C, R) };
            int[] west = { Node(-R, C), Node(-R, s3), Node(-R, s1), Node(-R, -C) };
            for (int k = 0; k < 3; k++)
            {
                Road(south[k], south[k + 1], RoadKind.Highway);
                Road(east[k], east[k + 1], RoadKind.Ring);
                Road(north[k], north[k + 1], RoadKind.Ring);
                Road(west[k], west[k + 1], RoadKind.Ring);
            }
            Curve(south[3], east[0], RoadKind.Ring, R, -R);
            Curve(east[3], north[0], RoadKind.Ring, R, R);
            Curve(north[3], west[0], RoadKind.Ring, -R, R);
            Curve(west[3], south[0], RoadKind.Ring, -R, -R);

            // --- spokes: grid perimeter -> ring ---
            float e = G(GridCount - 1); // 240
            Road(Node(e, s1), Node(R, s1), RoadKind.Street);
            Road(Node(e, s3), Node(R, s3), RoadKind.Street);
            Road(Node(-e, s1), Node(-R, s1), RoadKind.Street);
            Road(Node(-e, s3), Node(-R, s3), RoadKind.Street);
            Road(Node(s1, e), Node(s1, R), RoadKind.Street);
            Road(Node(s3, e), Node(s3, R), RoadKind.Street);
            Road(Node(s1, -e), Node(s1, -R), RoadKind.Street);
            Road(Node(s3, -e), Node(s3, -R), RoadKind.Street);

            // --- the one deliberate cul-de-sac: diagonal lane from the south-west grid corner ---
            int corner = Node(-e, -e);
            int end = Node(-e - 62f, -e - 62f, true);
            Road(corner, end, RoadKind.Lane);

            // PROMPT_34: the outer districts. New nodes and roads are only APPENDED, so every existing node / segment keeps its index.
            AddOuterBand(net, nodeFn, roadFn, curveFn);

            net.mapHalfSize = 800f;
        }

        public const float MidRing = 550f, OuterRing = 700f, SouthRoad = -560f;

        /// <summary>
        /// The 1.5 km x 1.5 km extension: a mid ring (550 m, streets with sidewalks; only the north, east and west sides plus a south road) and an outer ring (700 m, ring roads with rounded corners),
        /// joined to the old ring by 8 spokes (at +-120 m) and by short connectors. The river splits the south from the north, so the outer ring crosses it twice (2 new bridges, west and east);
        /// the mid ring never touches the river (its east and west sides stop north of it and join the outer ring).
        /// </summary>
        static void AddOuterBand(RoadNetworkData net, System.Func<float, float, bool, int> node, System.Action<int, int, RoadKind> road, System.Action<int, int, RoadKind, float, float> curve)
        {
            int N(float x, float z) => node(x, z, false);
            const float O = OuterRing, M = MidRing, S = SouthRoad, R = RingHalf;

            // ---- outer ring ----
            float[] northX = { -560f, -330f, -120f, 120f, 330f, 560f };
            for (int i = 0; i + 1 < northX.Length; i++) road(N(northX[i], O), N(northX[i + 1], O), RoadKind.Ring);          // north side
            for (int i = 0; i + 1 < northX.Length; i++) road(N(northX[i], -O), N(northX[i + 1], -O), RoadKind.Ring);        // south side
            float[] eastZ = { 560f, 330f, 120f, -120f, -300f, -560f };                                                       // east side: the last segment crosses the river (new bridge)
            for (int i = 0; i + 1 < eastZ.Length; i++) road(N(O, eastZ[i]), N(O, eastZ[i + 1]), RoadKind.Ring);
            float[] westZ = { 560f, 330f, 120f, -120f, -200f, -560f };                                                       // west side: the last segment crosses the river (new bridge)
            for (int i = 0; i + 1 < westZ.Length; i++) road(N(-O, westZ[i]), N(-O, westZ[i + 1]), RoadKind.Ring);
            curve(N(560f, O), N(O, 560f), RoadKind.Ring, O, O);
            curve(N(-560f, O), N(-O, 560f), RoadKind.Ring, -O, O);
            curve(N(560f, -O), N(O, -560f), RoadKind.Ring, O, -O);
            curve(N(-560f, -O), N(-O, -560f), RoadKind.Ring, -O, -O);

            // ---- mid ring: north side, east side (stops at z = -300), west side (stops at z = -200) ----
            float[] midX = { -M, -330f, -120f, 120f, 330f, M };
            for (int i = 0; i + 1 < midX.Length; i++) road(N(midX[i], M), N(midX[i + 1], M), RoadKind.Street);
            float[] midEastZ = { M, 330f, 120f, -120f, -300f };
            for (int i = 0; i + 1 < midEastZ.Length; i++) road(N(M, midEastZ[i]), N(M, midEastZ[i + 1]), RoadKind.Street);
            float[] midWestZ = { M, 330f, 120f, -120f, -200f };
            for (int i = 0; i + 1 < midWestZ.Length; i++) road(N(-M, midWestZ[i]), N(-M, midWestZ[i + 1]), RoadKind.Street);
            road(N(M, -300f), N(O, -300f), RoadKind.Street);          // the east side joins the outer ring
            road(N(-M, -200f), N(-O, -200f), RoadKind.Street);        // the west side joins the outer ring

            // ---- south road (south of the river) ----
            float[] southX = { -M, -330f, -120f, 120f, 330f, M };
            for (int i = 0; i + 1 < southX.Length; i++) road(N(southX[i], S), N(southX[i + 1], S), RoadKind.Street);
            road(N(-M, S), N(-O, S), RoadKind.Street);                 // meets the outer ring at its south-west corner node
            road(N(M, S), N(O, S), RoadKind.Street);                   // and at its south-east corner node

            // ---- spokes from the old ring to the outer ring ----
            foreach (float s in new[] { -120f, 120f })
            {
                road(N(s, R), N(s, M), RoadKind.Street); road(N(s, M), N(s, O), RoadKind.Street);          // north
                road(N(s, -R), N(s, S), RoadKind.Street); road(N(s, S), N(s, -O), RoadKind.Street);        // south
                road(N(R, s), N(M, s), RoadKind.Street); road(N(M, s), N(O, s), RoadKind.Street);          // east
                road(N(-R, s), N(-M, s), RoadKind.Street); road(N(-M, s), N(-O, s), RoadKind.Street);      // west
            }

            // ---- connectors from the mid ring / south road to the outer ring ----
            road(N(-330f, M), N(-330f, O), RoadKind.Street); road(N(330f, M), N(330f, O), RoadKind.Street);
            road(N(M, 330f), N(O, 330f), RoadKind.Street); road(N(-M, 330f), N(-O, 330f), RoadKind.Street);
            road(N(-330f, S), N(-330f, -O), RoadKind.Street); road(N(330f, S), N(330f, -O), RoadKind.Street);
        }
    }
}
