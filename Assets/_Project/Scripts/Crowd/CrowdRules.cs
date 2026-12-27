using RealDrive.World;
using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>PROMPT_38 pure rules of the crowd (unit tested): counts, density by district and hour, spawn rules, LOD tiers and the step-aside rule.</summary>
    public static class CrowdRules
    {
        public const int MaxActive = 32, PoolSize = 40, ModelCount = 20;
        public const int MaxTrianglesLod0Male = 1800, MaxTrianglesLod0Female = 2500, MaxTrianglesLod1 = 800, MaxTriangles = 40000;
        public const float RingMin = 15f, RingMax = 95f, NoSpawnViewRange = 45f, DespawnRadius = 115f, MissionClear = 12f, PassengerClear = 8f, MinPersonGap = 4f;
        public const float Lod0Distance = 20f, DrawDistance = 100f, FadeBand = 10f, FadeSeconds = 0.8f, ShadowDistance = 12f, LodHysteresis = 3f, AnimLowRateDistance = 40f;     // full-rate animation to here, every second frame beyond
        public const float AsideDistance = 6f, AsideReleaseDistance = 9f, AsideKmh = 20f;
        public const float NightFactor = 0.3f, VisitorShare = 0.12f;
        public const float MinWalkSpeed = 1.1f, MaxWalkSpeed = 1.4f, ClipWalkSpeed = 1.2f;    // ClipWalkSpeed: fallback only, each model has its own measured stride speed
        public const float MinAnimSpeed = 0.85f, MaxAnimSpeed = 1.2f;
        public const float WalkLateralRoad = -0.35f, WalkLateralWall = 0.1f, AsideLateral = 0.6f;

        public const float AheadShare = 0.7f;      // of the people around the player: in the half he drives towards
        public const float CrossSpeed = 1.45f, HurrySpeed = 2.4f, KerbPatience = 45f;

        /// <summary>The model of pool slot i: the 20 characters (10 male, 10 female) twice.</summary>
        public static int PoolModel(int slot)
        {
            return slot % ModelCount;
        }
        public static bool IsFemale(int model) => model >= 10;

        /// <summary>People per kind of district (1 = the full crowd). Downtown and commercial high, residential medium, industrial / port / suburb low, farm none.</summary>
        public static float DistrictFactor(District d)
        {
            switch (d)
            {
                case District.Downtown: return 1.00f;
                case District.Commercial: return 0.90f;
                case District.Residential: return 0.50f;
                case District.Industrial: return 0.20f;
                case District.Port: return 0.20f;
                case District.Suburb: return 0.25f;
                default: return 0f;     // Farm
            }
        }

        /// <summary>1 by day, 0.3 at night (from the darkness 0..1 of the time system), and nobody in the darkest hours (01:30 to 04:30, ramping in and out for an hour).</summary>
        public static float TimeFactor(float hours, float darkness01)
        {
            float f = Mathf.Lerp(1f, NightFactor, Mathf.Clamp01(darkness01));
            float h = ((hours % 24f) + 24f) % 24f;
            float d = Mathf.Abs(h - 3f);
            float deep = d <= 1.5f ? 0f : d >= 2.5f ? 1f : d - 1.5f;
            return f * deep;
        }

        public static int TargetCount(float density, float districtFactor, float hours, float darkness01)
        {
            float v = MaxActive * Mathf.Clamp01(density) * Mathf.Clamp01(districtFactor) * TimeFactor(hours, darkness01);
            return Mathf.Clamp(Mathf.RoundToInt(v), 0, MaxActive);
        }

        /// <summary>District factor around a ground point: the point itself and four probes 60 m away (the edge of a district blends).</summary>
        public static float DenseAround(Vector2 p)
        {
            float sum = DistrictFactor(DistrictMap.Of(p)) * 2f;
            sum += DistrictFactor(DistrictMap.Of(p + new Vector2(60f, 0f))); sum += DistrictFactor(DistrictMap.Of(p + new Vector2(-60f, 0f)));
            sum += DistrictFactor(DistrictMap.Of(p + new Vector2(0f, 60f))); sum += DistrictFactor(DistrictMap.Of(p + new Vector2(0f, -60f)));
            return sum / 6f;
        }

        public struct SpawnContext
        {
            public Vector2 player, camPos, camForward; public float halfFovDeg;
            public bool hasRingA, hasRingB, hasPassenger; public Vector2 ringA, ringB, passenger;
        }

        /// <summary>Whether a new person may appear at a sidewalk point: inside the ring around the player, never inside the camera view within 45 m, 12 m clear of the mission rings, 8 m clear of the waiting passenger.</summary>
        public static bool IsValidSpawn(Vector2 spot, in SpawnContext c)
        {
            float d = Vector2.Distance(spot, c.player);
            if (d < RingMin || d > RingMax) return false;
            if (InViewWithin(spot, c.camPos, c.camForward, c.halfFovDeg, NoSpawnViewRange)) return false;
            return !InClearZone(spot, c);
        }

        public static bool InClearZone(Vector2 p, in SpawnContext c)
        {
            if (c.hasRingA && Vector2.Distance(p, c.ringA) < MissionClear) return true;
            if (c.hasRingB && Vector2.Distance(p, c.ringB) < MissionClear) return true;
            if (c.hasPassenger && Vector2.Distance(p, c.passenger) < PassengerClear) return true;
            return false;
        }

        /// <summary>Inside the camera's view cone and nearer than `range`.</summary>
        public static bool InViewWithin(Vector2 p, Vector2 camPos, Vector2 camForward, float halfFovDeg, float range)
        {
            Vector2 d = p - camPos; float dist = d.magnitude;
            if (dist > range) return false;
            if (dist < 1.5f) return true;
            return Vector2.Dot(d / dist, camForward.normalized) > Mathf.Cos(halfFovDeg * Mathf.Deg2Rad);
        }

        /// <summary>0 = full mesh (shadow within 12 m), 1 = light mesh, 2 = not drawn. Hysteresis keeps a person from flickering at a border.</summary>
        public static int LodFor(float dist, int current)
        {
            float h = LodHysteresis;
            switch (current)
            {
                case 0: if (dist < Lod0Distance + h) return 0; break;
                case 1: if (dist < DrawDistance + h) return dist < Lod0Distance - h ? 0 : 1; break;
                case 2: if (dist > DrawDistance - h) return 2; return dist < Lod0Distance ? 0 : 1;
            }
            if (dist < Lod0Distance) return 0;
            return dist < DrawDistance ? 1 : 2;
        }

        public static bool CastsShadow(float dist, bool current) => current ? dist < ShadowDistance + 2f : dist < ShadowDistance;

        /// <summary>A car that is fast (more than 20 km/h) and within 6 m makes the person step away from the road; the person waits until it is more than 9 m away (or slow).</summary>
        public static bool ShouldStepAside(float distance, float carKmh, bool alreadyAside)
        {
            if (carKmh <= AsideKmh) return false;
            return distance < (alreadyAside ? AsideReleaseDistance : AsideDistance);
        }

        // ---- PROMPT_58: the player's car at a zebra ----
        public enum Reaction : byte { Go, Hold, Hurry, Back }

        /// <summary>May somebody step out? Not when the player would have to brake (a second of reaction, a normal braking distance and 5 m), and not right in front of his standing car.</summary>
        public static bool PlayerLetsCross(Vector2 from, Vector2 to, Vector2 car, Vector2 velocity)
        {
            Vector2 d = to - from; float t = Mathf.Clamp01(Vector2.Dot(car - from, d) / Mathf.Max(0.01f, d.sqrMagnitude)); Vector2 rel = from + d * t - car; float dist = rel.magnitude, v = velocity.magnitude;
            if (v < 1f) return dist > 3.5f;
            if (Vector2.Dot(velocity, rel) <= 0f) return dist > 4f;
            return dist > SafeStop(v);
        }
        public static float SafeStop(float v) => v * 1.2f + v * v / 10f + 5f;

        /// <summary>Somebody on the stripes and the player's car: walk on, stand still (the car passes in front), run out of its way, or step back.</summary>
        public static Reaction React(Vector2 p, Vector2 walk, Vector2 car, Vector2 carForward, Vector2 velocity)
        {
            const float Side = 1.9f, Nose = 3.1f; float v = velocity.magnitude; bool moving = v > 0.8f; Vector2 f = moving ? velocity / v : carForward.sqrMagnitude > 0.01f ? carForward.normalized : Vector2.up; Vector2 rel = p - car;
            float ahead = Vector2.Dot(rel, f), lat = rel.x * f.y - rel.y * f.x, closing = walk.x * f.y - walk.y * f.x, abs = Mathf.Abs(lat); bool towards = lat * closing < 0f;
            if (!moving) return Mathf.Abs(ahead) < Nose - 0.4f && abs < Side + 0.4f && abs > 1.1f && towards ? Reaction.Hold : Mathf.Abs(ahead) < Nose && Vector2.Dot(rel, walk) < -1f && abs < Side ? Reaction.Hold : Reaction.Go;
            if (ahead < -Nose || ahead > SafeStop(v)) return Reaction.Go;
            if (abs >= Side)
            {
                if (!towards) return Reaction.Go; float clear = (abs + Side) / Mathf.Max(0.3f, Mathf.Abs(closing)) / CrossSpeed;
                return ahead > 0f && (ahead - Nose) / v > clear + 0.5f ? Reaction.Go : abs > Side + 3f ? Reaction.Go : Reaction.Hold;
            }
            return towards && abs > 0.8f ? Reaction.Back : Reaction.Hurry;      // the shorter way out of the car's path
        }

        public static float WalkSpeedFor(float u) => WalkSpeedFor(u, ClipWalkSpeed);
        /// <summary>A walking speed in 1.1 to 1.4 m/s that keeps the clip (stride speed `clipSpeed`) between 0.85x and 1.2x.</summary>
        public static float WalkSpeedFor(float u, float clipSpeed) =>
            Mathf.Lerp(Mathf.Max(MinWalkSpeed, MinAnimSpeed * clipSpeed), Mathf.Min(MaxWalkSpeed, MaxAnimSpeed * clipSpeed), Mathf.Clamp01(u));
    }
}
