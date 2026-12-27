using System;
using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>One passenger: where they wait, where they go, and the trip's time limit (start of trip to drop-off).</summary>
    [Serializable]
    public struct TripDefinition
    {
        public Vector3 pickup;
        public Vector3 drop;
        [Tooltip("Heading (yaw degrees) of the road at the pickup; the waiting passenger stands on its right side.")] public float pickupHeading;
        [Tooltip("Route length (m): from the previous point (start or last drop-off) via the pickup to the drop-off.")] public float routeLength;
        [Tooltip("Catalog id of the pickup stop (PROMPT_34), e.g. pk_west_street. Empty on old levels.")] public string pickupId;
        [Tooltip("Catalog id of the destination landmark, e.g. hotel.")] public string destinationId;
        [Tooltip("Name shown on the HUD for the destination, e.g. GRAND HOTEL.")] public string destinationName;
        [Tooltip("Seconds for this trip: route length / 8 m/s + 25 percent (computed by the level builder).")] public float timeLimit;
    }

    /// <summary>One taxi level: 1-3 passengers in a row in the open city (World_Test). Plain data; assets live in Data/Levels. Positions are world coordinates on the road graph.</summary>
    [CreateAssetMenu(fileName = "Level", menuName = "Real Drive/Level Definition")]
    public sealed class LevelDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string levelId = "level_01";
        public string title = "Level";
        [TextArea] public string description = "";

        [Header("Start")]
        public Vector3 startPosition;
        [Tooltip("Heading in degrees (yaw) of the car at the start.")] public float startHeading;
        [Tooltip("Hour of the day (0-24).")] public float startHour = 12f;
        [Range(0f, 1f), Tooltip("Ambient traffic density.")] public float trafficDensity = 0.3f;
        [Range(0.5f, 1f), Tooltip("PROMPT_58: share of the usual street traffic in this level (1 = all). For short trips where a few queues eat the whole time limit.")] public float trafficShare = 1f;

        [Header("Trips")]
        public TripDefinition[] trips = new TripDefinition[0];

        [Header("Rewards")]
        [Tooltip("coins = coinsPerStar * stars + floor(mood / 10) * moodBonus")] public int coinsPerStar = 50;
        public int moodBonus = 10;

        [Header("Rules")]
        [Tooltip("Level that must have at least 1 star first (empty = always unlocked).")] public string unlockRequiresLevelId = "";
        [Tooltip("Empty = the default car; otherwise the player car id the level is played with.")] public string carRestriction = "";

        public int TripCount => trips != null ? trips.Length : 0;
    }
}
