using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Tests
{
    public class TimeOfDayClockTests
    {
        [Test] public void Advance_MovesTimeByDayLength()
        {
            var c = new TimeOfDayClock(0f, 24f);          // 24 real minutes = 24 game hours -> 1 game hour per 60 s
            c.Advance(60f);
            Assert.AreEqual(1f, c.Hours, 1e-4f);
            c.Advance(30f);
            Assert.AreEqual(1.5f, c.Hours, 1e-4f);
        }

        [Test] public void Advance_WrapsPastMidnight_AndCountsDays()
        {
            var c = new TimeOfDayClock(23.9f, 24f);
            c.Advance(12f); // +0.2 h
            Assert.AreEqual(0.1f, c.Hours, 1e-3f);
            Assert.AreEqual(1, c.Day);
        }

        [Test] public void Advance_CanWrapManyDaysInOneStep()
        {
            var c = new TimeOfDayClock(12f, 1f);
            c.Advance(60f * 3.5f);   // 3.5 days
            Assert.AreEqual(0f, c.Hours, 1e-2f);
            Assert.AreEqual(4, c.Day);
        }

        [Test] public void Paused_DoesNotAdvance()
        {
            var c = new TimeOfDayClock(10f, 24f) { Paused = true };
            c.Advance(1000f);
            Assert.AreEqual(10f, c.Hours);
        }

        [Test] public void SetHours_WrapsIntoRange()
        {
            var c = new TimeOfDayClock();
            c.SetHours(25.5f); Assert.AreEqual(1.5f, c.Hours, 1e-4f);
            c.SetHours(-1f); Assert.AreEqual(23f, c.Hours, 1e-4f);
            c.SetHours(24f); Assert.AreEqual(0f, c.Hours, 1e-4f);
        }

        [Test] public void Speed_StepsClampAndCycleWraps()
        {
            var c = new TimeOfDayClock();
            Assert.AreEqual(1f, c.SpeedMultiplier);
            c.StepSpeed(-1); Assert.AreEqual(1f, c.SpeedMultiplier);
            for (int i = 0; i < 10; i++) c.StepSpeed(+1);
            Assert.AreEqual(TimeOfDayClock.SpeedSteps[TimeOfDayClock.SpeedSteps.Length - 1], c.SpeedMultiplier);
            c.CycleSpeed(); Assert.AreEqual(1f, c.SpeedMultiplier);
            c.SetSpeedIndex(2);
            var a = new TimeOfDayClock(0f, 24f); var b = new TimeOfDayClock(0f, 24f); b.SetSpeedIndex(2);
            a.Advance(10f); b.Advance(10f);
            Assert.AreEqual(a.Hours * TimeOfDayClock.SpeedSteps[2], b.Hours, 1e-4f);
        }

        [Test] public void SaveAndLoad_RoundTripsTime()
        {
            string dir = Path.Combine(Path.GetTempPath(), "rd_tod_test_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var save = new SaveService(dir);
                var a = new TimeOfDayClock(17.25f, 24f);
                a.Advance(60f * 24f * 2f);                 // two full days later, still 17.25
                Assert.IsTrue(save.Save(TimeOfDaySystem.SaveKey, a.ToSave()));

                var b = new TimeOfDayClock(3f, 24f);
                Assert.IsTrue(save.TryLoad<TimeOfDaySaveData>(TimeOfDaySystem.SaveKey, out var data));
                b.Restore(data);
                Assert.AreEqual(a.Hours, b.Hours, 1e-3f);
                Assert.AreEqual(a.Day, b.Day);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Test] public void Restore_RejectsGarbage()
        {
            var c = new TimeOfDayClock(8f);
            c.Restore(new TimeOfDaySaveData { hours = float.NaN, day = -5 });
            Assert.AreEqual(9f, c.Hours);
            Assert.AreEqual(0, c.Day);
            c.Restore(null);
            Assert.AreEqual(9f, c.Hours);
            c.Restore(new TimeOfDaySaveData { hours = 51f, day = 2 });
            Assert.AreEqual(3f, c.Hours, 1e-4f);
        }

        [Test] public void ClockFormat()
        {
            Assert.AreEqual("00:00", TimeOfDayFormat.Clock(0f));
            Assert.AreEqual("06:30", TimeOfDayFormat.Clock(6.5f));
            Assert.AreEqual("23:59", TimeOfDayFormat.Clock(23.999f));
            Assert.AreEqual("01:00", TimeOfDayFormat.Clock(25f));
        }
    }

    public class TimeOfDayMathTests
    {
        TimeOfDayProfile _p;
        [SetUp] public void SetUp() { _p = ScriptableObject.CreateInstance<TimeOfDayProfile>(); }
        [TearDown] public void TearDown() { Object.DestroyImmediate(_p); }

        [Test] public void SunElevation_KeyTimes()
        {
            Assert.AreEqual(0f, TimeOfDayMath.SunElevationDeg(6f, 48f), 1e-3f);        // dawn
            Assert.AreEqual(48f, TimeOfDayMath.SunElevationDeg(12f, 48f), 1e-3f);      // noon
            Assert.AreEqual(0f, TimeOfDayMath.SunElevationDeg(18f, 48f), 1e-3f);       // sunset
            Assert.AreEqual(-48f, TimeOfDayMath.SunElevationDeg(0f, 48f), 1e-3f);      // midnight
            Assert.Greater(TimeOfDayMath.SunElevationDeg(9f, 48f), 0f);
            Assert.Less(TimeOfDayMath.SunElevationDeg(21f, 48f), 0f);
        }

        [Test] public void SunAzimuth_EastSouthWest()
        {
            Assert.AreEqual(90f, TimeOfDayMath.SunAzimuthDeg(6f), 1e-3f);
            Assert.AreEqual(180f, TimeOfDayMath.SunAzimuthDeg(12f), 1e-3f);
            Assert.AreEqual(270f, TimeOfDayMath.SunAzimuthDeg(18f), 1e-3f);
            Assert.AreEqual(0f, TimeOfDayMath.SunAzimuthDeg(0f), 1e-3f);
        }

        [Test] public void Direction_AndBack()
        {
            var d = TimeOfDayMath.Direction(135f, 30f);
            Assert.AreEqual(1f, d.magnitude, 1e-4f);
            Assert.AreEqual(135f, TimeOfDayMath.AzimuthOf(d), 1e-2f);
            Assert.AreEqual(30f, TimeOfDayMath.ElevationOf(d), 1e-2f);
        }

        [Test] public void Weights_AtKeyTimes()
        {
            var noon = TimeOfDayMath.Evaluate(_p, 12f);
            Assert.AreEqual(1f, noon.DayWeight, 1e-3f); Assert.AreEqual(0f, noon.NightWeight, 1e-3f);
            var dawn = TimeOfDayMath.Evaluate(_p, 6f);
            Assert.AreEqual(1f, dawn.SunsetWeight, 1e-3f);
            var dusk = TimeOfDayMath.Evaluate(_p, 18f);
            Assert.AreEqual(1f, dusk.SunsetWeight, 1e-3f);
            var mid = TimeOfDayMath.Evaluate(_p, 0f);
            Assert.AreEqual(1f, mid.NightWeight, 1e-3f); Assert.AreEqual(0f, mid.DayWeight, 1e-3f);
        }

        [Test] public void Weights_AlwaysSumToOne_AndStayInRange()
        {
            for (float h = 0f; h < 24f; h += 0.05f)
            {
                var e = TimeOfDayMath.Evaluate(_p, h);
                Assert.AreEqual(1f, e.DayWeight + e.SunsetWeight + e.NightWeight, 1e-3f, "hour " + h);
                Assert.GreaterOrEqual(e.DayWeight, 0f); Assert.GreaterOrEqual(e.SunsetWeight, 0f); Assert.GreaterOrEqual(e.NightWeight, 0f);
            }
        }

        [Test] public void Sun_IsOffBelowHorizon_Moon_OnlyAtNight()
        {
            var noon = TimeOfDayMath.Evaluate(_p, 12f);
            Assert.Greater(noon.SunIntensity, 1f);
            Assert.AreEqual(0f, noon.MoonIntensity, 1e-4f);
            var mid = TimeOfDayMath.Evaluate(_p, 0f);
            Assert.AreEqual(0f, mid.SunIntensity, 1e-4f);
            Assert.Greater(mid.MoonIntensity, 0.1f);
            Assert.Greater(mid.ToMoon.y, 0.5f);
            Assert.Less(mid.ToSun.y, -0.5f);
            // Sun and moon are opposite each other.
            Assert.AreEqual(-1f, Vector3.Dot(mid.ToSun, mid.ToMoon), 1e-3f);
        }

        [Test] public void Sunrise_IsWarmer_ThanNoon()
        {
            var noon = TimeOfDayMath.Evaluate(_p, 12f);
            var low = TimeOfDayMath.Evaluate(_p, 6.6f);
            Assert.Greater(low.SunColor.r / Mathf.Max(0.01f, low.SunColor.b), noon.SunColor.r / Mathf.Max(0.01f, noon.SunColor.b));
        }

        [Test] public void Fog_And_Ambient_FollowSky_AtNight()
        {
            var noon = TimeOfDayMath.Evaluate(_p, 12f);
            var mid = TimeOfDayMath.Evaluate(_p, 0f);
            Assert.Less(mid.FogColor.maxColorComponent, noon.FogColor.maxColorComponent);
            Assert.Less(mid.AmbientSky.maxColorComponent, noon.AmbientSky.maxColorComponent);
            Assert.Greater(mid.FogDensity, noon.FogDensity);
            Assert.AreEqual(1f, noon.Daylight01, 1e-3f);
            Assert.AreEqual(0f, mid.Daylight01, 1e-3f);
            Assert.AreEqual(1f, mid.Darkness01, 1e-3f);
            Assert.AreEqual(0f, noon.Darkness01, 1e-3f);
        }

        [Test] public void NoPops_EverythingChangesSmoothlyThroughTheDay()
        {
            // Step one game minute at a time (a 24 min day runs at 1 game minute per second, so a 60 fps frame is far smaller).
            var prev = TimeOfDayMath.Evaluate(_p, 0f);
            for (float h = 1f / 60f; h <= 24f + 1e-3f; h += 1f / 60f)
            {
                var e = TimeOfDayMath.Evaluate(_p, h);
                string at = " at hour " + h.ToString("0.00");
                Assert.Less(Mathf.Abs(e.DayWeight - prev.DayWeight), 0.03f, "day weight" + at);
                Assert.Less(Mathf.Abs(e.NightWeight - prev.NightWeight), 0.03f, "night weight" + at);
                Assert.Less(Mathf.Abs(e.SunIntensity - prev.SunIntensity), 0.08f, "sun intensity" + at);
                Assert.Less(Mathf.Abs(e.MoonIntensity - prev.MoonIntensity), 0.02f, "moon intensity" + at);
                Assert.Less(Mathf.Abs(e.FogDensity - prev.FogDensity), 0.0002f, "fog" + at);
                Assert.Less(Mathf.Abs(e.Exposure - prev.Exposure), 0.03f, "exposure" + at);
                Assert.Less(Vector3.Angle(e.ToSun, prev.ToSun), 0.5f, "sun direction" + at);
                Assert.Less(Mathf.Abs(e.FogColor.r - prev.FogColor.r), 0.03f, "fog colour" + at);
                prev = e;
            }
        }

        [Test] public void MidnightWrap_IsContinuous()
        {
            var a = TimeOfDayMath.Evaluate(_p, 23.99f);
            var b = TimeOfDayMath.Evaluate(_p, 0.01f);
            Assert.Less(Vector3.Angle(a.ToSun, b.ToSun), 1f);
            Assert.AreEqual(a.NightWeight, b.NightWeight, 1e-3f);
        }

        [Test] public void SkyYaw_RotatesPaintedBodyOntoTheTargetAzimuth()
        {
            var painted = TimeOfDayMath.Direction(40f, 30f);
            float yaw = TimeOfDayMath.SkyYawDeg(200f, painted);
            Assert.AreEqual(200f, Mathf.Repeat(40f + yaw, 360f), 1e-2f);
            Assert.AreEqual(0f, TimeOfDayMath.SkyYawDeg(40f, painted), 1e-3f);
        }
    }

    public class BirdAndCloudTests
    {
        [Test] public void Birds_OnlyInDaylight_AndWithinCap()
        {
            Assert.AreEqual(0, BirdFlock.TargetCount(0f, 8));
            Assert.AreEqual(0, BirdFlock.TargetCount(0.1f, 8));
            Assert.AreEqual(8, BirdFlock.TargetCount(1f, 8));
            Assert.AreEqual(0, BirdFlock.TargetCount(1f, 0));
            for (float d = 0f; d <= 1f; d += 0.05f)
            {
                int n = BirdFlock.TargetCount(d, 5);
                Assert.GreaterOrEqual(n, 0); Assert.LessOrEqual(n, 5);
            }
            int prev = 0;
            for (float d = 0f; d <= 1f; d += 0.02f) { int n = BirdFlock.TargetCount(d, 12); Assert.GreaterOrEqual(n, prev); prev = n; }
        }

        [Test] public void BirdMesh_IsSmall_AndWingsAreFlagged()
        {
            var m = BirdFlock.BuildBirdMesh();
            try
            {
                Assert.AreEqual(6, m.vertexCount);
                Assert.AreEqual(12, m.triangles.Length);
                Assert.AreEqual(2, System.Array.FindAll(m.uv, u => u.x > 0.5f).Length);
            }
            finally { Object.DestroyImmediate(m); }
        }

        [Test] public void CloudDome_IsAnUpperHemisphere()
        {
            var m = CloudLayer.BuildDome(16, 6);
            try
            {
                Assert.AreEqual(17 * 7, m.vertexCount);
                foreach (var v in m.vertices) { Assert.GreaterOrEqual(v.y, -1e-4f); Assert.AreEqual(1f, v.magnitude, 1e-3f); }
            }
            finally { Object.DestroyImmediate(m); }
        }
    }
}
