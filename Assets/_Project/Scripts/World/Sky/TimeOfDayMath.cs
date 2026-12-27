using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Everything the sky system needs for one moment in time. Plain struct, no allocation.</summary>
    public struct SkyEnvironment
    {
        public float SunElevationDeg, SunAzimuthDeg;
        public float DayWeight, SunsetWeight, NightWeight;
        public Vector3 ToSun, ToMoon;
        public Color SunColor; public float SunIntensity;
        public Color MoonColor; public float MoonIntensity;
        public Color AmbientSky, AmbientEquator, AmbientGround;
        public Color FogColor; public float FogDensity;
        public float Exposure, Reflection;
        public Color Cloud;
        public float Daylight01, Darkness01;
    }

    /// <summary>Pure time-of-day maths (unit-tested). All looks are functions of the hour.</summary>
    public static class TimeOfDayMath
    {
        /// <summary>Sun elevation: 0 at 06:00 and 18:00, maxElevation at noon, -maxElevation at midnight.</summary>
        public static float SunElevationDeg(float hours, float maxElevation)
            => Mathf.Sin((hours - 6f) * 15f * Mathf.Deg2Rad) * maxElevation;

        /// <summary>Compass azimuth of the sun (0 = +Z, 90 = +X): east at 06:00, south at 12:00, west at 18:00.</summary>
        public static float SunAzimuthDeg(float hours) => Mathf.Repeat(90f + (hours - 6f) * 15f, 360f);

        /// <summary>Unit vector pointing from the world towards a body at the given azimuth/elevation.</summary>
        public static Vector3 Direction(float azimuthDeg, float elevationDeg)
        {
            float az = azimuthDeg * Mathf.Deg2Rad, el = elevationDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(el);
            return new Vector3(Mathf.Sin(az) * c, Mathf.Sin(el), Mathf.Cos(az) * c);
        }

        /// <summary>Azimuth (degrees, 0..360) of a direction, same convention as SunAzimuthDeg.</summary>
        public static float AzimuthOf(Vector3 dir) => Mathf.Repeat(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 360f);

        public static float ElevationOf(Vector3 dir)
            => Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>Sky look weights from sun elevation. They always sum to 1 and change smoothly.</summary>
        public static void Weights(TimeOfDayProfile p, float elevationDeg, out float day, out float sunset, out float night)
        {
            day = Smooth(p.dayStartElevation, p.dayFullElevation, elevationDeg);
            night = 1f - Smooth(p.nightFullElevation, p.nightStartElevation, elevationDeg);
            sunset = Mathf.Max(0f, 1f - day - night);
        }

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        public static SkyEnvironment Evaluate(TimeOfDayProfile p, float hours)
        {
            var e = new SkyEnvironment();
            hours = TimeOfDayClock.Wrap(hours);
            e.SunElevationDeg = SunElevationDeg(hours, p.maxSunElevation);
            e.SunAzimuthDeg = SunAzimuthDeg(hours);
            Weights(p, e.SunElevationDeg, out e.DayWeight, out e.SunsetWeight, out e.NightWeight);
            float wd = e.DayWeight, ws = e.SunsetWeight, wn = e.NightWeight;

            e.ToSun = Direction(e.SunAzimuthDeg, e.SunElevationDeg);
            e.ToMoon = Direction(e.SunAzimuthDeg + 180f, -e.SunElevationDeg);

            float horizonFade = Smooth(-1.5f, 3f, e.SunElevationDeg);
            e.SunColor = p.day.sunColor * wd + p.sunset.sunColor * ws + p.night.sunColor * wn;
            e.SunIntensity = (p.day.sunIntensity * wd + p.sunset.sunIntensity * ws + p.night.sunIntensity * wn) * horizonFade;

            e.MoonColor = p.moonColor;
            e.MoonIntensity = p.moonIntensity * Smooth(1f, 10f, -e.SunElevationDeg);

            e.AmbientSky = p.day.ambientSky * wd + p.sunset.ambientSky * ws + p.night.ambientSky * wn;
            e.AmbientEquator = p.day.ambientEquator * wd + p.sunset.ambientEquator * ws + p.night.ambientEquator * wn;
            e.AmbientGround = p.day.ambientGround * wd + p.sunset.ambientGround * ws + p.night.ambientGround * wn;
            e.FogColor = p.day.fogColor * wd + p.sunset.fogColor * ws + p.night.fogColor * wn;
            e.FogDensity = p.day.fogDensity * wd + p.sunset.fogDensity * ws + p.night.fogDensity * wn;
            e.Exposure = p.day.exposure * wd + p.sunset.exposure * ws + p.night.exposure * wn;
            if (p.fogFollowsSky) { var h = (p.dayHorizon * wd + p.sunsetHorizon * ws + p.nightHorizon * p.nightSkyTint * wn) * e.Exposure; h.a = 1f; e.FogColor = h.gamma; }
            e.Reflection = p.day.reflection * wd + p.sunset.reflection * ws + p.night.reflection * wn;
            e.Cloud = p.day.cloud * wd + p.sunset.cloud * ws + p.night.cloud * wn;

            e.Daylight01 = Smooth(2f, 14f, e.SunElevationDeg);
            e.Darkness01 = 1f - Smooth(-8f, 6f, e.SunElevationDeg);
            return e;
        }

        /// <summary>Rotation (degrees about Y) that moves a body painted at paintedDir onto targetAzimuthDeg.</summary>
        public static float SkyYawDeg(float targetAzimuthDeg, Vector3 paintedDir)
            => Mathf.DeltaAngle(AzimuthOf(paintedDir), targetAzimuthDeg);
    }
}
