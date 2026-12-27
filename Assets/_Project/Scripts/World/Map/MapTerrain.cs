using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// The one deterministic height field of the map (PROMPT_33). Pure maths, no randomness at runtime, no scene objects.
    /// <list type="bullet">
    /// <item>The city core (|x| and |z| up to <see cref="CoreHalf"/>) is exactly 0, EXCEPT inside the river channel and the lake, which are carved into it.</item>
    /// <item>Outside the core: smooth hills everywhere, ridged mountains up to about 120 m in the north and east, a beach and the sea on the west edge.</item>
    /// <item>River: a spline west to east south of downtown (about 40 m wide at the water line, bed 4 m down, banks blended over about 26 m).</item>
    /// <item>Lake: north-east corner at the foot of the mountains (about 150 m across).</item>
    /// <item>One water level for everything: <see cref="WaterLevel"/>.</item>
    /// </list>
    /// The river path is fixed because the road network is fixed; only the hill / mountain noise depends on the seed.
    /// </summary>
    public static class MapTerrain
    {
        public const int DefaultSeed = 7;
        public const float WaterLevel = -2f;
        public const float CoreHalf = 780f;       // PROMPT_34: the flat city core grew from 470 m to 780 m (roads now reach 700 m)

        // river profile (metres)
        public const float RiverBed = -4f;
        public const float RiverBedHalf = 7f;          // flat bed out to here (times the width factor)
        public const float RiverBankOuter = 33f;       // the bank has blended into the ground by here
        public const float RiverWaterHalf = 20f;       // about where the water line is (bed -4, level -2) for width factor 1

        // lake
        public static readonly Vector2 LakeCentre = new Vector2(880f, 880f);
        public const float LakeWaterRadius = 75f;      // 150 m across
        public const float LakeBank = 26f;
        public const float LakeSurround = 70f;         // the ground is flattened towards the lake out to this distance beyond the water line
        public const float LakeBed = -6f;

        // coast (west edge)
        public const float ShoreX = -(CoreHalf + 30f); // the water line on the beach

        // river path: x, z, width factor (1 = full width). West end is in the sea, east end dies out in the hills.
        // PROMPT_34: the channel is narrowed (width factor 0.74) where the bridges cross so the bridges are about 55-60 m long; the east end keeps flowing (it does not dry out) into the mountain valley.
        static readonly float[] RiverCtrl =
        {
            -1000f, -300f, 1.00f,  -900f, -300f, 1.00f,   -800f, -300f, 1.00f,   -740f, -300f, 0.80f,   -700f, -300f, 0.74f,   -660f, -300f, 0.78f,
            -560f, -302f, 1.00f,   -480f, -303f, 1.00f,   -420f, -306f, 0.70f,   -400f, -308f, 0.64f,
            -365f, -322f, 0.64f,   -335f, -340f, 0.72f,   -290f, -346f, 0.72f,   -235f, -343f, 0.80f,
            -170f, -338f, 0.90f,   -120f, -338f, 0.74f,   -70f,  -334f, 0.92f,   -40f,  -332f, 1.00f,   40f,   -330f, 1.00f,
            80f,   -330f, 0.92f,   120f,  -334f, 0.74f,   145f,  -342f, 0.80f,   168f,  -362f, 0.70f,   188f,  -398f, 0.64f,
            205f,  -432f, 0.74f,   240f,  -452f, 1.00f,   310f,  -456f, 1.00f,   400f,  -452f, 1.00f,
            500f,  -444f, 0.95f,   600f,  -436f, 0.80f,   700f,  -434f, 0.74f,   780f,  -436f, 0.85f,   900f,  -442f, 0.95f,
            1050f, -452f, 0.90f,   1250f, -468f, 0.80f,   1500f, -490f, 0.62f,
        };

        static readonly Vector2[] _rp;      // resampled centre line (about every 6 m)
        static readonly float[] _rk;        // width factor at each point
        static readonly float[] _rs;        // arc length at each point
        static readonly float _minX, _maxX, _minZ, _maxZ;

        static MapTerrain()
        {
            int n = RiverCtrl.Length / 3;
            var ctrl = new Vector2[n]; var kk = new float[n];
            for (int i = 0; i < n; i++) { ctrl[i] = new Vector2(RiverCtrl[i * 3], RiverCtrl[i * 3 + 1]); kk[i] = RiverCtrl[i * 3 + 2]; }
            var pts = new List<Vector2>(); var ks = new List<float>();
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = ctrl[Mathf.Max(0, i - 1)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(n - 1, i + 2)];
                int steps = Mathf.Max(2, Mathf.CeilToInt((p2 - p1).magnitude / 6f));
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
                    Vector2 p = 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    pts.Add(p); ks.Add(Mathf.Lerp(kk[i], kk[i + 1], t * t * (3f - 2f * t)));
                }
            }
            pts.Add(ctrl[n - 1]); ks.Add(kk[n - 1]);
            _rp = pts.ToArray(); _rk = ks.ToArray(); _rs = new float[_rp.Length];
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < _rp.Length; i++)
            {
                if (i > 0) _rs[i] = _rs[i - 1] + (_rp[i] - _rp[i - 1]).magnitude;
                minX = Mathf.Min(minX, _rp[i].x); maxX = Mathf.Max(maxX, _rp[i].x); minZ = Mathf.Min(minZ, _rp[i].y); maxZ = Mathf.Max(maxZ, _rp[i].y);
            }
            _minX = minX - 170f; _maxX = maxX + 170f; _minZ = minZ - 170f; _maxZ = maxZ + 170f;
        }

        // ------------------------------------------------------------------ small maths

        public static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        static float Hash(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(salt * 83492791 + 1013904223);
                h ^= h >> 13; h *= 1274126177u; h ^= h >> 16; h *= 2246822519u; h ^= h >> 13;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Smooth value noise, 0..1.</summary>
        public static float Noise(float x, float z, int salt)
        {
            int xi = Mathf.FloorToInt(x), zi = Mathf.FloorToInt(z);
            float fx = x - xi, fz = z - zi;
            float u = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f), v = fz * fz * fz * (fz * (fz * 6f - 15f) + 10f);
            float a = Hash(xi, zi, salt), b = Hash(xi + 1, zi, salt), c = Hash(xi, zi + 1, salt), d = Hash(xi + 1, zi + 1, salt);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        static float Fbm(float x, float z, int salt, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++) { sum += amp * Noise(x, z, salt + i * 17); norm += amp; x = x * 2.03f + 11.7f; z = z * 2.03f - 5.3f; amp *= 0.5f; }
            return sum / norm;
        }

        /// <summary>Ridged multifractal 0..1 (sharp crests, broad valleys).</summary>
        static float Ridged(float x, float z, int salt)
        {
            float sum = 0f, amp = 0.55f, norm = 0f, weight = 1f;
            for (int i = 0; i < 5; i++)
            {
                float n = 1f - Mathf.Abs(2f * Noise(x, z, salt + i * 31) - 1f);
                n *= n;
                n *= weight; weight = Mathf.Clamp01(n * 1.6f);
                sum += n * amp; norm += amp;
                x = x * 2.1f + 7.9f; z = z * 2.1f - 3.1f; amp *= 0.5f;
            }
            return Mathf.Clamp01(sum / norm * 1.25f);
        }

        // ------------------------------------------------------------------ land

        /// <summary>Hills, mountains and the coast; no river or lake. Exactly 0 inside the core.</summary>
        public static float BaseHeight(float x, float z, int seed = DefaultSeed)
        {
            float ox = Mathf.Max(0f, Mathf.Abs(x) - CoreHalf), oz = Mathf.Max(0f, Mathf.Abs(z) - CoreHalf);
            float o = Mathf.Max(ox, oz);
            if (o <= 0f) return 0f;

            float hillMask = Smooth01(o / 240f);
            float hills = 34f * hillMask * (0.35f + 1.1f * Fbm(x * 0.0045f + seed * 0.37f, z * 0.0045f, seed + 1, 3));

            float wn = Smooth01((z - CoreHalf) / 170f);                                  // north
            float we = Smooth01((x - CoreHalf) / 170f) * Smooth01((z + 250f) / 400f);    // east (not the far south-east)
            float m = 1f - (1f - wn) * (1f - we);
            float mountains = 0f;
            if (m > 0.001f)
            {
                float ridge = Ridged(x * 0.0042f + seed * 0.11f, z * 0.0042f, seed + 2);
                mountains = m * (22f + 106f * ridge);
            }
            float land = hills * (1f - 0.55f * m) + mountains;
            if (land > 92f) land = 92f + 32f * (1f - Mathf.Exp(-(land - 92f) / 32f));   // soft cap: no flat plateaus, never above about 124 m

            float d = -x - CoreHalf;                                                     // distance into the west sea
            if (d > 0f)
            {
                float coast = d <= 30f ? -2f * d / 30f : -(2f + Mathf.Min(14f, (d - 30f) * 0.05f));
                float s = Smooth01(d / 25f);
                return land * (1f - s) + coast * s;
            }
            return land;
        }

        // ------------------------------------------------------------------ river

        /// <summary>Distance to the river centre line, the width factor there and the arc length of the nearest point.</summary>
        public static float RiverDistance(Vector2 p, out float widthFactor, out float arc)
        {
            widthFactor = 0f; arc = 0f;
            if (p.x < _minX || p.x > _maxX || p.y < _minZ || p.y > _maxZ) return 1e9f;
            float best = float.MaxValue;
            for (int i = 0; i < _rp.Length - 1; i++)
            {
                Vector2 a = _rp[i], ab = _rp[i + 1] - a;
                float l2 = ab.sqrMagnitude;
                float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                Vector2 q = a + ab * t;
                float d2 = (p - q).sqrMagnitude;
                if (d2 < best) { best = d2; widthFactor = Mathf.Lerp(_rk[i], _rk[i + 1], t); arc = Mathf.Lerp(_rs[i], _rs[i + 1], t); }
            }
            return Mathf.Sqrt(best);
        }

        public static float RiverDistance(Vector2 p) => RiverDistance(p, out _, out _);

        /// <summary>The resampled river centre line (about 6 m apart) and the width factor at each point.</summary>
        public static int RiverPointCount => _rp.Length;
        public static Vector2 RiverPoint(int i) => _rp[i];
        public static float RiverWidthFactor(int i) => _rk[i];

        /// <summary>Height offset of the river channel relative to the local ground (0 outside the banks).</summary>
        public static float RiverCarve(float distance, float widthFactor)
        {
            if (widthFactor < 0.03f) return 0f;
            float rr = distance / widthFactor;
            if (rr >= RiverBankOuter) return 0f;
            float depth = RiverBed * Mathf.Min(1f, widthFactor * 1.6f);
            if (rr <= RiverBedHalf) return depth;
            return depth * (1f - Smooth01((rr - RiverBedHalf) / (RiverBankOuter - RiverBedHalf)));
        }

        // ------------------------------------------------------------------ lake

        public static float LakeHeight(float distance, float ground)
        {
            float flatBed = LakeWaterRadius - 12f;
            if (distance <= flatBed) return LakeBed;
            if (distance <= LakeWaterRadius) return Mathf.Lerp(LakeBed, WaterLevel, Smooth01((distance - flatBed) / 12f));
            if (distance >= LakeWaterRadius + LakeBank) return ground;
            return Mathf.Lerp(WaterLevel, ground, Smooth01((distance - LakeWaterRadius) / LakeBank));
        }

        // ------------------------------------------------------------------ the height

        public static float Height(float x, float z) => Height(x, z, DefaultSeed);

        public static float Height(float x, float z, int seed)
        {
            float h = BaseHeight(x, z, seed);
            var p = new Vector2(x, z);
            float r = RiverDistance(p, out float k, out _);
            if (k >= 0.08f && r < RiverBankOuter * k + 120f)
            {
                if (h > 0f) h *= Smooth01((r - 45f * k) / (110f * k));   // the hills open into a flat valley around the river
                if (r < RiverBankOuter * k) h += RiverCarve(r, k);
            }
            float lr = Vector2.Distance(p, LakeCentre);
            if (lr < LakeWaterRadius + LakeSurround)
            {
                if (h > 0f) h *= Smooth01((lr - LakeWaterRadius) / LakeSurround);   // the lake sits in a basin, the mountains stand back from the shore
                if (lr < LakeWaterRadius + LakeBank) h = LakeHeight(lr, h);
            }
            return h;
        }

        /// <summary>Surface normal from the height field (central differences).</summary>
        public static Vector3 Normal(float x, float z, int seed, float e = 2f)
        {
            float hx = Height(x - e, z, seed) - Height(x + e, z, seed), hz = Height(x, z - e, seed) - Height(x, z + e, seed);
            return new Vector3(hx, 2f * e, hz).normalized;
        }

        // ------------------------------------------------------------------ water queries (used by layout, bridges, traffic, respawn)

        /// <summary>Inside the river channel plus its banks (plus margin metres).</summary>
        public static bool InRiverCorridor(Vector2 p, float margin = 0f)
        {
            float r = RiverDistance(p, out float k, out _);
            return k >= 0.08f && r < RiverBankOuter * k + margin;
        }

        public static bool InLakeCorridor(Vector2 p, float margin = 0f) => Vector2.Distance(p, LakeCentre) < LakeWaterRadius + LakeBank + margin;

        /// <summary>The beach and the sea: west of the core edge (less margin).</summary>
        public static bool InSeaCorridor(Vector2 p, float margin = 0f) => p.x < -CoreHalf + margin;

        public static bool InWaterCorridor(Vector2 p, float margin = 0f) => InRiverCorridor(p, margin) || InLakeCorridor(p, margin) || InSeaCorridor(p, margin);

        /// <summary>True when the ground at this point is below the water level inside a water body (not a dry hollow).</summary>
        public static bool IsWaterAt(float x, float z, int seed = DefaultSeed)
        {
            var p = new Vector2(x, z);
            if (!(InRiverCorridor(p) || InLakeCorridor(p) || x < -CoreHalf)) return false;
            return Height(x, z, seed) < WaterLevel;
        }

        /// <summary>The respawn rule: the car is in deep water when it is over a water body and its origin is more than half a metre below the water level.</summary>
        public static bool IsDeepWater(Vector3 position, int seed = DefaultSeed)
        {
            if (WorldRules.Active != null) return WorldRules.Active.DeepWater(position);
            if (position.y > WaterLevel - 0.5f) return false;
            return IsWaterAt(position.x, position.z, seed);
        }

        /// <summary>True when traffic should not spawn here (river banks / bridges, lake, beach), with a margin in metres.</summary>
        public static bool IsNearWater(Vector2 p, float margin) => WorldRules.Active != null ? WorldRules.Active.NearWater(p, margin) : InWaterCorridor(p, margin);

        /// <summary>Max total slope helper used by tests: horizontal gradient magnitude.</summary>
        public static float Slope(float x, float z, int seed, float e = 2f)
        {
            float hx = (Height(x + e, z, seed) - Height(x - e, z, seed)) / (2f * e), hz = (Height(x, z + e, seed) - Height(x, z - e, seed)) / (2f * e);
            return Mathf.Sqrt(hx * hx + hz * hz);
        }
    }
}
