using System;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Lighting/sky/fog values for one of the three sky looks (day, sunset/dawn, night).</summary>
    [Serializable]
    public struct SkyState
    {
        public Color sunColor;
        public float sunIntensity;
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;
        public Color fogColor;
        public float fogDensity;
        [Tooltip("Multiplier applied to this sky's HDRI.")] public float exposure;
        [Tooltip("Reflection probe intensity for the car/metal surfaces.")] public float reflection;
        [Tooltip("Cloud layer colour (rgb) and opacity (a).")] public Color cloud;
    }

    /// <summary>
    /// All tunables of the time-of-day look. Three SkyStates are blended by sun elevation, so dawn and dusk share
    /// the "sunset" look and everything (sky, sun, ambient, fog, clouds) is driven by the same three weights.
    /// </summary>
    [CreateAssetMenu(fileName = "TimeOfDayProfile", menuName = "Real Drive/Time Of Day Profile")]
    public sealed class TimeOfDayProfile : ScriptableObject
    {
        [Header("Sun path")]
        [Tooltip("Sun elevation at noon. 48 matches the 48-degree sun painted in the day HDRI.")]
        public float maxSunElevation = 48f;

        [Header("Blend ranges (sun elevation, degrees)")]
        public float dayFullElevation = 25f;
        public float dayStartElevation = 2f;
        public float nightStartElevation = -3f;
        public float nightFullElevation = -14f;

        [Header("Painted body direction in each HDRI (set by the Phase 06 builder; unit vectors in sky space)")]
        public Vector3 dayBody = new Vector3(0f, 0.74f, 0.67f);
        public Vector3 sunsetBody = new Vector3(0f, 0.05f, 1f);
        public Vector3 nightBody = new Vector3(0f, 0.5f, 0.86f);

        [Header("Looks")]
        public SkyState day = new SkyState
        {
            sunColor = new Color(1f, 0.96f, 0.88f), sunIntensity = 1.25f,
            ambientSky = new Color(0.50f, 0.62f, 0.80f), ambientEquator = new Color(0.55f, 0.58f, 0.60f), ambientGround = new Color(0.28f, 0.27f, 0.25f),
            fogColor = new Color(0.70f, 0.80f, 0.92f), fogDensity = 0.0012f, exposure = 1f, reflection = 1f,
            cloud = new Color(1f, 1f, 1f, 0.85f)
        };
        public SkyState sunset = new SkyState
        {
            sunColor = new Color(1f, 0.58f, 0.30f), sunIntensity = 0.9f,
            ambientSky = new Color(0.35f, 0.33f, 0.45f), ambientEquator = new Color(0.45f, 0.30f, 0.25f), ambientGround = new Color(0.18f, 0.14f, 0.13f),
            fogColor = new Color(0.85f, 0.55f, 0.40f), fogDensity = 0.0018f, exposure = 1f, reflection = 0.55f,
            cloud = new Color(1f, 0.62f, 0.45f, 0.85f)
        };
        public SkyState night = new SkyState
        {
            sunColor = Color.black, sunIntensity = 0f,
            ambientSky = new Color(0.03f, 0.04f, 0.08f), ambientEquator = new Color(0.025f, 0.03f, 0.05f), ambientGround = new Color(0.01f, 0.012f, 0.02f),
            fogColor = new Color(0.02f, 0.03f, 0.06f), fogDensity = 0.0025f, exposure = 1.5f, reflection = 0.12f,
            cloud = new Color(0.10f, 0.13f, 0.22f, 0.55f)
        };

        [Header("Fog colour from the sky (PROMPT_56; off = the fogColor of the three looks)")]
        [Tooltip("The fog takes the colour of the sky at the horizon at every hour: the three horizon colours below, blended and exposed exactly like the sky picture.")] public bool fogFollowsSky;
        [Tooltip("Mean colour of each sky picture at the horizon, linear, before exposure (measured by MegaCityNight).")] public Color dayHorizon = Color.black, sunsetHorizon = Color.black, nightHorizon = Color.black;

        [Tooltip("Tint of the night sky picture (white = as painted).")] public Color nightSkyTint = Color.white;

        [Header("Moon")]
        public Color moonColor = new Color(0.55f, 0.65f, 1f);
        public float moonIntensity = 0.18f;
    }
}
