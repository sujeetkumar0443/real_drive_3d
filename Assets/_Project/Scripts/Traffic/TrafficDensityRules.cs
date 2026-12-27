using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>PROMPT_37 pure rules (unit tested): the draw-call budget of the traffic, how dense it is by place and time of day, colour variety, deadlock recovery.</summary>
    public static class TrafficBudget
    {
        /// <summary>Draw calls that the moving traffic may add to a frame (LOD0 at its real cost, LOD1 at 2 with its shadow proxy, far-tier cars at 1).</summary>
        public const int DefaultDrawBudget = 110;
        public const int FarCost = 1, MidCost = 2;
        public const int AverageFullCost = 15;     // measured: 11-18 draws, 14.9 on average (car_lod_stats.txt)

        /// <summary>Largest number of simultaneous cars the budget pays for: `fullDetail` cars at their real cost, every other car at the far-tier cost (1). Never more than the pool holds (minus a spare).</summary>
        public static int MaxCars(int drawBudget, int fullDetail, int fullCost, int poolSize)
        {
            int full = Mathf.Max(0, fullDetail);
            int rest = Mathf.Max(0, drawBudget - full * fullCost);
            int byBudget = full + rest / FarCost;
            return Mathf.Max(0, Mathf.Min(byBudget, poolSize - 1));
        }

        /// <summary>May one more car get the full model: fewer than the cap, and its draw calls fit in what the frame has left.</summary>
        public static bool FullModelFits(int fullSoFar, int usedDraws, int fullDraws, int budget) => fullSoFar < TrafficLodRules.MaxFullDetailCars && usedDraws + Mathf.Max(1, fullDraws) <= budget;

        /// <summary>Priority factor on the squared distance: 1 in the middle of the view, up to 4 at 45 degrees off it and beyond, so cars at the edge of the screen give way first.</summary>
        public static float OffCentreWeight(Vector3 camForward, Vector3 toCar)
        {
            float m = toCar.magnitude;
            if (m < 1e-3f) return 1f;
            float cos = Vector3.Dot(camForward, toCar) / m;
            return 1f + 3f * Mathf.Clamp01((1f - cos) / (1f - 0.7071f));
        }

        /// <summary>Draw calls of one car at a LOD (0 full, 1 medium with its shadow proxy, 2 far instanced, 3 culled).</summary>
        public static int CostOf(int lod, int fullDraws) => lod <= 0 ? Mathf.Max(1, fullDraws) : lod == 1 ? MidCost : lod == 2 ? FarCost : 0;
    }

    public static class TrafficDensityRules
    {
        public const float NightFactor = 0.5f, HighwayFactor = 0.6f;

        /// <summary>Share of the full traffic (1 = as dense as the budget allows) for a kind of district.</summary>
        public static float DistrictFactor(District d)
        {
            switch (d)
            {
                case District.Downtown: return 1.00f;
                case District.Commercial: return 0.90f;
                case District.Industrial: return 0.60f;
                case District.Residential: return 0.55f;
                case District.Port: return 0.55f;
                case District.Suburb: return 0.54f;
                default: return 0.20f;   // Farm
            }
        }

        /// <summary>1 by day, 0.5 in the middle of the night (darkness 0..1 from the existing time system), smooth in between.</summary>
        public static float TimeFactor(float darkness01) => Mathf.Lerp(1f, NightFactor, Mathf.Clamp01(darkness01));

        /// <summary>PROMPT_58: the traffic setting of a level (0.1 .. 0.8) as the density on the street: even the first levels drive through a living city (0.5), the busiest keep their 0.8. 0 stays 0.</summary>
        public static float LevelDensity(float setting) => setting <= 0f ? 0f : Mathf.Max(setting, Mathf.Lerp(0.5f, 0.8f, setting / 0.8f));

        /// <summary>Highways have fewer, faster cars.</summary>
        public static float RoadFactor(float laneSpeedLimit) => laneSpeedLimit >= 20f ? HighwayFactor : 1f;

        /// <summary>The number of moving cars wanted around the player. `dense` is the district factor averaged around the player.</summary>
        public static int TargetCars(int maxCars, float density, float dense, float darkness01) =>
            Mathf.Clamp(Mathf.RoundToInt(maxCars * Mathf.Clamp01(density) * Mathf.Clamp01(dense) * TimeFactor(darkness01)), 0, maxCars);

        /// <summary>District factor around a ground point: the point itself and four probes 100 m away (so the edge of a district blends).</summary>
        public static float DenseAround(Vector2 p)
        {
            float sum = DistrictFactor(DistrictMap.Of(p)) * 2f;
            sum += DistrictFactor(DistrictMap.Of(p + new Vector2(100f, 0f)));
            sum += DistrictFactor(DistrictMap.Of(p + new Vector2(-100f, 0f)));
            sum += DistrictFactor(DistrictMap.Of(p + new Vector2(0f, 100f)));
            sum += DistrictFactor(DistrictMap.Of(p + new Vector2(0f, -100f)));
            return sum / 6f;
        }
    }

    public static class TrafficVariety
    {
        /// <summary>Lane-speed factor of heavy / slow vehicle kinds, found by model id (the pool has pickups; bus, van and truck ids are handled if they are added).</summary>
        public static float KindSpeedFactor(string modelId)
        {
            if (string.IsNullOrEmpty(modelId)) return 1f;
            string id = modelId.ToLowerInvariant();
            if (id.Contains("bus")) return 0.72f;
            if (id.Contains("truck")) return 0.78f;
            if (id.Contains("van")) return 0.85f;
            if (id.Contains("pickup")) return 0.88f;
            return 1f;
        }

        public static bool IsUtility(string modelId) => KindSpeedFactor(modelId) < 1f;

        /// <summary>A palette index that is not set in `usedMask` (the colours of the last cars in the lane); any index when every colour is used.</summary>
        public static int PickColour(System.Random rng, int paletteSize, int usedMask)
        {
            int start = rng.Next(paletteSize);
            for (int k = 0; k < paletteSize; k++)
            {
                int i = (start + k) % paletteSize;
                if ((usedMask & (1 << i)) == 0) return i;
            }
            return start;
        }
    }

    /// <summary>Deadlock recovery: a car that has not moved for 25 s is removed when nobody can see it (it comes back at a free lane point out of view through the normal spawn pass); in view it gets 15 s more.</summary>
    public static class TrafficDeadlock
    {
        public const float StuckSeconds = 25f, StuckSecondsInView = 40f;
        public static bool ShouldRecover(float stuckTime, bool inView) => stuckTime > (inView ? StuckSecondsInView : StuckSeconds);
    }
}
