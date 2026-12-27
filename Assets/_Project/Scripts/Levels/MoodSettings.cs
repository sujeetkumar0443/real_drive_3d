using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>All tunable taxi numbers in one asset (Resources/MoodSettings): mood drops, stop rules, time limits, star thresholds. Defaults match the design brief.</summary>
    [CreateAssetMenu(fileName = "MoodSettings", menuName = "Real Drive/Mood Settings")]
    public sealed class MoodSettings : ScriptableObject
    {
        public const string ResourceName = "MoodSettings";

        [Header("Crashes (VehicleImpactSensor Strength01)")]
        [Tooltip("Impacts weaker than this are ignored.")] public float minImpactStrength = 0.03f;
        [Tooltip("Strength up to this is a light crash.")] public float lightMaxStrength = 0.25f;
        [Tooltip("Strength up to this is a medium crash; above it a hard crash.")] public float mediumMaxStrength = 0.55f;
        public float lightCrashPercent = 3f;
        public float mediumCrashPercent = 8f;
        public float hardCrashPercent = 15f;
        [Tooltip("One crash counts once: impacts within this time of the previous impact belong to the same crash.")] public float crashCooldown = 1f;

        [Header("Other drops")]
        public float pedestrianPercent = 10f;
        public float offRoadPercentPerSecond = 1f;
        [Tooltip("Distance (m) from the nearest road lane centre beyond which the car counts as off the road.")] public float roadHalfWidth = 9f;
        [Tooltip("Hard braking: deceleration (m/s2) above this while faster than the minimum speed.")] public float hardBrakeDecel = 9f;
        public float hardBrakeMinSpeedKmh = 40f;
        public float hardBrakePercent = 2f;
        public float hardBrakeCooldown = 2f;

        [Header("Stops")]
        public float stopSpeedKmh = 3f;
        public float stopSeconds = 1f;
        public float stopZoneRadius = 8f;
        public float boardingSeconds = 2.5f;

        [Header("Time limit (computed by the level builder from the route)")]
        public float limitSpeed = 6.7f;      // PROMPT_58: was 8; the streets are full now, trips take about a fifth longer
        public float limitMargin = 1.25f;

        [Header("Stars")]
        public float threeStarMood = 80f;
        [Tooltip("Three stars also need the total time within this fraction of the limit.")] public float threeStarTimeFraction = 0.7f;
        public float twoStarMood = 50f;

        public static MoodSettings Load() { var s = Resources.Load<MoodSettings>(ResourceName); return s != null ? s : CreateInstance<MoodSettings>(); }
    }
}
