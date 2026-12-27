using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>Traffic and parked car LOD rules in one place (pure functions, unit tested).
    /// LOD0 = full model under 25 m (moving cars only, the nearest few). LOD1 = about 3,000 triangles for as long as the car is at least <see cref="FarBelowPixels"/> pixels high on a
    /// 720-line screen at the current vertical field of view (about 85 m for a 1.4 m car at 60 degrees, never less than 70 m, never more than 110 m), for moving and parked cars alike.
    /// Far = about 1,200 triangles, one mesh, beyond that. Moving cars are drawn to 230 m (PROMPT_58: they fade in and out beyond 175 m), parked cars to 120 m. Only cars closer than 30 m (parked: 22 m) cast shadows.
    /// PROMPT_41: fixed distances made parked cars use the far mesh from 22 m, where they were still 40 pixels high and read as boxes.</summary>
    public static class TrafficLodRules
    {
        public const float Lod0Distance = 25f, Lod2Distance = 230f, ShadowDistance = 30f;
        public const float FarBelowPixels = 10f, ReferenceLines = 720f;
        public const float MinLod1Reach = 70f, MaxLod1Reach = 110f;
        public const int MaxFullDetailCars = 3;
        public const int Lod1Triangles = 3000, Lod2Triangles = 1200;
        public const int Culled = 3;

        /// <summary>Metres to which a car of this height keeps the 3,000-triangle mesh, seen with this vertical field of view (degrees).</summary>
        public static float Lod1Reach(float carHeight, float verticalFov) =>
            Mathf.Clamp(carHeight * ReferenceLines / (2f * Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad) * FarBelowPixels), MinLod1Reach, MaxLod1Reach);

        public static bool CastsShadow(float distance) => distance < ShadowDistance;

        /// <summary>Metres a car must pass a LOD boundary by before it switches (PROMPT_37: no flicker at the swap distance).</summary>
        public const float Hysteresis = 4f;

        /// <summary>0 full, 1 medium, 2 far, 3 not drawn. With `current` (the tier the car has now) the car stays there until it is `Hysteresis` metres beyond the boundary
        /// (to a cheaper tier) or inside it (to a richer one); without it (-1) the boundaries are exact.</summary>
        public static int TierFor(float distance, float lod1Reach, int current = -1)
        {
            if (current < 0 || current > Culled) return distance < Lod0Distance ? 0 : distance < lod1Reach ? 1 : distance < Lod2Distance ? 2 : Culled;
            int lod = current;
            while (lod < Culled && distance >= Boundary(lod, lod1Reach) + Hysteresis) lod++;
            while (lod > 0 && distance < Boundary(lod - 1, lod1Reach) - Hysteresis) lod--;
            return lod;
        }

        static float Boundary(int lod, float lod1Reach) => lod == 0 ? Lod0Distance : lod == 1 ? lod1Reach : Lod2Distance;
    }

    /// <summary>The paint colours of ambient traffic. LOD1/LOD2 use one shared material per colour (no property block, so the SRP batcher and instancing keep working).</summary>
    public static class TrafficPaint
    {
        public static readonly Color[] Palette =
        {
            new Color(0.75f, 0.08f, 0.08f), new Color(0.1f, 0.25f, 0.65f), new Color(0.9f, 0.9f, 0.88f), new Color(0.08f, 0.08f, 0.09f),
            new Color(0.55f, 0.56f, 0.6f), new Color(0.9f, 0.7f, 0.1f), new Color(0.1f, 0.5f, 0.25f), new Color(0.85f, 0.4f, 0.08f),
            new Color(0.45f, 0.2f, 0.55f), new Color(0.3f, 0.35f, 0.4f), new Color(0.8f, 0.8f, 0.5f), new Color(0.6f, 0.3f, 0.2f),
        };

        public static int NearestIndex(Color c)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < Palette.Length; i++)
            {
                var p = Palette[i]; float d = (p.r - c.r) * (p.r - c.r) + (p.g - c.g) * (p.g - c.g) + (p.b - c.b) * (p.b - c.b);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
    }
}
