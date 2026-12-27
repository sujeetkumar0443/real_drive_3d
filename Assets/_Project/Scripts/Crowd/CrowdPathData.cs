using System;
using UnityEngine;

namespace RealDrive.Crowd
{
    public enum CrowdPoiKind : byte { BusStop = 0, Shop = 1, Bench = 2, Landmark = 3 }

    /// <summary>
    /// PROMPT_38: the baked sidewalk paths of the map. A chain is a polyline along the sidewalk of one side of the roads (closed loop around a block, or open with dead ends); the walkers follow one chain,
    /// so at every corner they stay on the same side of the road. Pure data (no scene access); built by <see cref="CrowdPathBuilder"/> from the road network + layout and saved as an asset next to the map data.
    /// </summary>
    [CreateAssetMenu(fileName = "CrowdPaths", menuName = "Real Drive/Crowd Paths")]
    public sealed class CrowdPathData : ScriptableObject
    {
        public const float CellSize = 32f, SampleStep = 4f;

        [Tooltip("Height of the top of the sidewalk (m).")] public float walkY = 0.19f;
        public Vector2[] points = Array.Empty<Vector2>();
        [Tooltip("Unit vector at every point that points away from the road (toward the buildings).")] public Vector2[] outward = Array.Empty<Vector2>();
        [Tooltip("PROMPT_55: ground height at every point; empty = walkY everywhere.")] public float[] heights = Array.Empty<float>();
        public int[] chainStart = Array.Empty<int>();
        public int[] chainCount = Array.Empty<int>();
        public bool[] chainClosed = Array.Empty<bool>();
        public int[] poiChain = Array.Empty<int>();
        public float[] poiS = Array.Empty<float>();
        public Vector2[] poiFace = Array.Empty<Vector2>();
        public byte[] poiKind = Array.Empty<byte>();
        public int bakedHash;

        // ---- derived at Prepare() ----
        [NonSerialized] float[] _cum; [NonSerialized] float[] _length; [NonSerialized] float _total;
        [NonSerialized] System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>> _grid;   // cell -> entries (chain << 16 | sample index)
        [NonSerialized] int[] _entryChain; [NonSerialized] float[] _entryS;
        [NonSerialized] bool _prepared;
        [NonSerialized] int[][] _poiOfChain;

        public int ChainCount => chainStart.Length;
        public int PoiCount => poiChain.Length;
        public float TotalLength { get { Prepare(); return _total; } }
        public float ChainLength(int c) { Prepare(); return _length[c]; }

        public void Prepare()
        {
            if (_prepared) return;
            _prepared = true;
            _cum = new float[points.Length]; _length = new float[chainStart.Length]; _total = 0f;
            for (int c = 0; c < chainStart.Length; c++)
            {
                int s0 = chainStart[c], n = chainCount[c]; float acc = 0f;
                for (int i = 1; i < n; i++) { acc += (points[s0 + i] - points[s0 + i - 1]).magnitude; _cum[s0 + i] = acc; }
                if (chainClosed[c] && n > 1) acc += (points[s0] - points[s0 + n - 1]).magnitude;
                _length[c] = acc; _total += acc;
            }
            // spatial grid of samples every SampleStep metres
            _grid = new System.Collections.Generic.Dictionary<long, System.Collections.Generic.List<int>>();
            var ec = new System.Collections.Generic.List<int>(); var es = new System.Collections.Generic.List<float>();
            for (int c = 0; c < chainStart.Length; c++)
            {
                float len = _length[c];
                for (float s = 0f; s < len; s += SampleStep)
                {
                    PointAt(c, s, out Vector2 p, out _, out _);
                    long key = Key(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.y / CellSize));
                    if (!_grid.TryGetValue(key, out var l)) _grid[key] = l = new System.Collections.Generic.List<int>(8);
                    l.Add(ec.Count); ec.Add(c); es.Add(s);
                }
            }
            _entryChain = ec.ToArray(); _entryS = es.ToArray();
            var per = new System.Collections.Generic.List<int>[chainStart.Length];
            for (int i = 0; i < poiChain.Length; i++) { int c = poiChain[i]; (per[c] ?? (per[c] = new System.Collections.Generic.List<int>())).Add(i); }
            _poiOfChain = new int[chainStart.Length][];
            for (int c = 0; c < per.Length; c++) _poiOfChain[c] = per[c] != null ? per[c].ToArray() : Array.Empty<int>();
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Point, unit tangent (in the direction of increasing s) and outward vector at arc length s of a chain (s wraps on a closed chain, clamps on an open one).</summary>
        public void PointAt(int chain, float s, out Vector2 p, out Vector2 tangent, out Vector2 outv)
        {
            int s0 = chainStart[chain], n = chainCount[chain];
            float len = _length != null ? _length[chain] : 0f;
            if (chainClosed[chain] && len > 0f) { s %= len; if (s < 0f) s += len; } else s = Mathf.Max(0f, s);
            // find segment by binary search on the cumulative lengths of this chain
            int lo = 0, hi = n - 1;
            if (s >= _cum[s0 + n - 1])
            {
                if (chainClosed[chain] && n > 1) { SegmentAt(s0 + n - 1, s0, _cum[s0 + n - 1], len, s, out p, out tangent, out outv); return; }
                int e = s0 + n - 1; p = points[e]; outv = outward[e]; tangent = n > 1 ? (points[e] - points[e - 1]).normalized : Vector2.right; return;
            }
            while (lo < hi - 1) { int mid = (lo + hi) >> 1; if (_cum[s0 + mid] <= s) lo = mid; else hi = mid; }
            SegmentAt(s0 + lo, s0 + lo + 1, _cum[s0 + lo], _cum[s0 + lo + 1], s, out p, out tangent, out outv);
        }

        /// <summary>Height of the walking surface at arc length s of a chain.</summary>
        public float HeightAt(int chain, float s)
        {
            if (heights == null || heights.Length != points.Length) return walkY;
            Prepare();
            int s0 = chainStart[chain], n = chainCount[chain]; float len = _length[chain];
            if (chainClosed[chain] && len > 0f) { s %= len; if (s < 0f) s += len; } else s = Mathf.Clamp(s, 0f, len);
            int i = 0, hi = n - 1;
            while (i < hi) { int mid = (i + hi + 1) >> 1; if (_cum[s0 + mid] <= s) i = mid; else hi = mid - 1; }
            int j = i + 1 < n ? i + 1 : chainClosed[chain] ? 0 : i;
            float end = i + 1 < n ? _cum[s0 + i + 1] : len, seg = end - _cum[s0 + i];
            return Mathf.Lerp(heights[s0 + i], heights[s0 + j], seg > 1e-5f ? Mathf.Clamp01((s - _cum[s0 + i]) / seg) : 0f);
        }

        void SegmentAt(int ia, int ib, float sa, float sb, float s, out Vector2 p, out Vector2 tangent, out Vector2 outv)
        {
            float seg = sb - sa; float t = seg > 1e-5f ? Mathf.Clamp01((s - sa) / seg) : 0f;
            Vector2 d = points[ib] - points[ia];
            p = Vector2.Lerp(points[ia], points[ib], t);
            outv = Vector2.Lerp(outward[ia], outward[ib], t); if (outv.sqrMagnitude > 1e-6f) outv.Normalize();
            tangent = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.right;
        }

        /// <summary>Collects (chain, s) entries of path samples whose distance from `centre` is within [minR, maxR] into the caller's arrays; returns the count (at most the arrays' length).</summary>
        public int CollectRing(Vector2 centre, float minR, float maxR, int[] chains, float[] ss)
        {
            Prepare();
            int n = 0;
            int x0 = Mathf.FloorToInt((centre.x - maxR) / CellSize), x1 = Mathf.FloorToInt((centre.x + maxR) / CellSize);
            int z0 = Mathf.FloorToInt((centre.y - maxR) / CellSize), z1 = Mathf.FloorToInt((centre.y + maxR) / CellSize);
            float min2 = minR * minR, max2 = maxR * maxR;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!_grid.TryGetValue(Key(x, z), out var list)) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int e = list[k];
                        PointAt(_entryChain[e], _entryS[e], out Vector2 p, out _, out _);
                        float d2 = (p - centre).sqrMagnitude;
                        if (d2 < min2 || d2 > max2) continue;
                        if (n >= chains.Length) return n;
                        chains[n] = _entryChain[e]; ss[n] = _entryS[e]; n++;
                    }
                }
            return n;
        }

        public int[] PoisOfChain(int chain) { Prepare(); return _poiOfChain[chain]; }

        public int ComputeHash()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + points.Length; h = h * 31 + chainStart.Length; h = h * 31 + poiChain.Length;
                for (int i = 0; i < points.Length; i++) { h = h * 31 + Mathf.RoundToInt(points[i].x * 100f); h = h * 31 + Mathf.RoundToInt(points[i].y * 100f); }
                for (int i = 0; i < chainStart.Length; i++) { h = h * 31 + chainStart[i]; h = h * 31 + chainCount[i]; h = h * 31 + (chainClosed[i] ? 1 : 0); }
                for (int i = 0; i < poiChain.Length; i++) { h = h * 31 + poiChain[i]; h = h * 31 + Mathf.RoundToInt(poiS[i] * 10f); h = h * 31 + poiKind[i]; }
                return h;
            }
        }

        /// <summary>Replaces the content (editor bake / tests).</summary>
        public void Set(CrowdPathData src)
        {
            walkY = src.walkY; heights = src.heights; points = src.points; outward = src.outward; chainStart = src.chainStart; chainCount = src.chainCount; chainClosed = src.chainClosed;
            poiChain = src.poiChain; poiS = src.poiS; poiFace = src.poiFace; poiKind = src.poiKind; bakedHash = ComputeHash(); _prepared = false;
        }

        public void Invalidate() { _prepared = false; }
    }
}
