using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// PROMPT_49: a lighter DRAW mesh for a fine terrain chunk (the collider keeps the full mesh). Blocks of 2 x 2 cells that are flat (within <see cref="HeightTolerance"/>) and evenly coloured
    /// (within <see cref="ColourTolerance"/> of the straight blend) become 2 triangles; the middle of an edge is kept wherever the neighbour keeps it, so there are no cracks.
    /// The skirt is left out on sides that touch another fine chunk (both sides keep every border vertex, so nothing can open there). No LOD swap, so nothing can pop.
    /// </summary>
    public static class TerrainRenderSimplifier
    {
        public const float HeightTolerance = 0.03f;
        public const int ColourTolerance = 8;      // per channel, 0..255

        /// <summary>Triangle indices for a chunk mesh made by <see cref="MapTerrainMesh.BuildChunk"/> with `cells` cells per side. Null when the mesh does not have that layout.
        /// Skirt flags: south (-z), north (+z), west (-x), east (+x).</summary>
        public static List<int> Indices(Vector3[] v, Color32[] c, int[] full, int cells, bool south, bool north, bool west, bool east)
        {
            int n = cells, stride = n + 1;
            if (n < 2 || (n & 1) != 0 || v.Length != stride * stride + 8 * n || full.Length != n * n * 6 + n * 24) return null;
            int blocks = n / 2;
            var flat = new bool[blocks, blocks];
            int At(int x, int z) => z * stride + x;
            bool Mid(int m, int a, int b)
            {
                if (Mathf.Abs(v[m].y - (v[a].y + v[b].y) * 0.5f) > HeightTolerance) return false;
                return Mathf.Abs(c[m].r * 2 - c[a].r - c[b].r) <= ColourTolerance * 2 && Mathf.Abs(c[m].g * 2 - c[a].g - c[b].g) <= ColourTolerance * 2
                    && Mathf.Abs(c[m].b * 2 - c[a].b - c[b].b) <= ColourTolerance * 2;
            }
            for (int bz = 0; bz < blocks; bz++)
                for (int bx = 0; bx < blocks; bx++)
                {
                    int x = bx * 2, z = bz * 2;
                    int p00 = At(x, z), p20 = At(x + 2, z), p02 = At(x, z + 2), p22 = At(x + 2, z + 2), mid = At(x + 1, z + 1);
                    flat[bx, bz] = Mid(At(x + 1, z), p00, p20) && Mid(At(x + 1, z + 2), p02, p22) && Mid(At(x, z + 1), p00, p02) && Mid(At(x + 2, z + 1), p20, p22)
                        && Mid(mid, p00, p22) && Mid(mid, p02, p20);
                }

            var tris = new List<int>(full.Length);
            var ring = new List<int>(8);
            for (int bz = 0; bz < blocks; bz++)
                for (int bx = 0; bx < blocks; bx++)
                {
                    int x = bx * 2, z = bz * 2;
                    if (!flat[bx, bz])
                    {
                        for (int iz = z; iz < z + 2; iz++)
                            for (int ix = x; ix < x + 2; ix++)
                            {
                                int o = (iz * n + ix) * 6;
                                for (int k = 0; k < 6; k++) tris.Add(full[o + k]);
                            }
                        continue;
                    }
                    // the outline, seen from above clockwise: up the west side, east along the north, down the east side, back along the south
                    ring.Clear();
                    ring.Add(At(x, z)); if (bx == 0 || !flat[bx - 1, bz]) ring.Add(At(x, z + 1));
                    ring.Add(At(x, z + 2)); if (bz == blocks - 1 || !flat[bx, bz + 1]) ring.Add(At(x + 1, z + 2));
                    ring.Add(At(x + 2, z + 2)); if (bx == blocks - 1 || !flat[bx + 1, bz]) ring.Add(At(x + 2, z + 1));
                    ring.Add(At(x + 2, z)); if (bz == 0 || !flat[bx, bz - 1]) ring.Add(At(x + 1, z));
                    if (ring.Count == 4) { tris.Add(ring[0]); tris.Add(ring[1]); tris.Add(ring[2]); tris.Add(ring[0]); tris.Add(ring[2]); tris.Add(ring[3]); continue; }
                    int centre = At(x + 1, z + 1);
                    for (int i = 0; i < ring.Count; i++) { tris.Add(centre); tris.Add(ring[i]); tris.Add(ring[(i + 1) % ring.Count]); }
                }
            // the skirt: BuildChunk writes, for every step i, the south, north, west and east pieces (6 indices each)
            for (int i = 0; i < n; i++)
                for (int side = 0; side < 4; side++)
                {
                    if (!(side == 0 ? south : side == 1 ? north : side == 2 ? west : east)) continue;
                    int o = n * n * 6 + (i * 4 + side) * 6;
                    for (int k = 0; k < 6; k++) tris.Add(full[o + k]);
                }
            return tris;
        }
    }
}
