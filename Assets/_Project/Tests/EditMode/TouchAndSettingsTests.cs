using System;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Tests
{
    public class TouchDriveMapperTests
    {
        TouchDriveMapper _m;
        [SetUp] public void SetUp() => _m = new TouchDriveMapper();

        DriveInput Hold(float seconds, bool l = false, bool r = false, bool gas = false, bool brake = false, bool hand = false,
                        float tilt = 0f, ControlScheme scheme = ControlScheme.Buttons, float sens = 1f)
        {
            DriveInput d = default;
            for (float t = 0; t < seconds; t += 0.02f) d = _m.Step(0.02f, l, r, gas, brake, hand, tilt, scheme, sens);
            return d;
        }

        [Test] public void NothingHeld_AllZero()
        {
            var d = Hold(0.5f);
            Assert.AreEqual(0f, d.Steering); Assert.AreEqual(0f, d.Throttle); Assert.AreEqual(0f, d.Brake); Assert.IsFalse(d.Handbrake);
        }

        [Test] public void Right_RampsToPlusOne_Left_ToMinusOne()
        {
            Assert.AreEqual(1f, Hold(1f, r: true).Steering, 1e-4f);
            _m.Reset();
            Assert.AreEqual(-1f, Hold(1f, l: true).Steering, 1e-4f);
        }

        [Test] public void Steering_IsSmoothed_NotInstant()
        {
            var d = _m.Step(0.02f, false, true, false, false, false, 0f, ControlScheme.Buttons, 1f);
            Assert.Greater(d.Steering, 0f);
            Assert.Less(d.Steering, 0.2f);
        }

        [Test] public void Steering_ReturnsToCentre_WhenReleased()
        {
            Hold(1f, r: true);
            Assert.AreEqual(0f, Hold(1f).Steering, 1e-4f);
        }

        [Test] public void BothSteerButtons_Cancel() => Assert.AreEqual(0f, Hold(1f, l: true, r: true).Steering, 1e-4f);

        [Test] public void Sensitivity_ChangesSteeringSpeed()
        {
            float slow = _m.Step(0.1f, false, true, false, false, false, 0f, ControlScheme.Buttons, 0.5f).Steering;
            _m.Reset();
            float fast = _m.Step(0.1f, false, true, false, false, false, 0f, ControlScheme.Buttons, 2f).Steering;
            Assert.Greater(fast, slow * 2f);
        }

        [Test] public void Pedals_RampAndRelease()
        {
            var d = Hold(1f, gas: true, brake: true);
            Assert.AreEqual(1f, d.Throttle, 1e-4f); Assert.AreEqual(1f, d.Brake, 1e-4f);
            d = Hold(1f);
            Assert.AreEqual(0f, d.Throttle, 1e-4f); Assert.AreEqual(0f, d.Brake, 1e-4f);
        }

        [Test] public void SteerAndGasAtTheSameTime_MultiTouchSemantics()
        {
            var d = Hold(1f, r: true, gas: true);
            Assert.AreEqual(1f, d.Steering, 1e-4f); Assert.AreEqual(1f, d.Throttle, 1e-4f);
        }

        [Test] public void Handbrake_PassesThroughImmediately() => Assert.IsTrue(Hold(0.02f, hand: true).Handbrake);

        [Test] public void Tilt_UsesTiltValue_ScaledAndClamped_IgnoringButtons()
        {
            Assert.AreEqual(0.4f, Hold(0.1f, l: true, tilt: 0.4f, scheme: ControlScheme.Tilt).Steering, 1e-4f);
            Assert.AreEqual(0.8f, Hold(0.1f, tilt: 0.4f, scheme: ControlScheme.Tilt, sens: 2f).Steering, 1e-4f);
            Assert.AreEqual(1f, Hold(0.1f, tilt: 0.9f, scheme: ControlScheme.Tilt, sens: 2f).Steering, 1e-4f);
        }
    }

    public class TiltSteeringTests
    {
        static float Roll(Vector3 g, ScreenOrientation o, bool compensated = true) { Assert.IsTrue(TiltSteering.TryRoll(g, o, compensated, out float d)); return d; }
        static Vector3 Lean(float degrees, float back = 0f) { float x = Mathf.Sin(degrees * Mathf.Deg2Rad), rest = Mathf.Sqrt(1f - x * x); return new Vector3(x, -rest * Mathf.Cos(back * Mathf.Deg2Rad), -rest * Mathf.Sin(back * Mathf.Deg2Rad)); }

        [Test] public void Level_IsZero() => Assert.AreEqual(0f, Roll(new Vector3(0f, -1f, 0f), ScreenOrientation.LandscapeLeft), 1e-3f);

        [Test] public void Compensated_RightEdgeDown_IsPositive_InBothLandscapes_AndBackwardLeanDoesNotSteer()
        {
            Assert.AreEqual(15f, Roll(Lean(15f, 40f), ScreenOrientation.LandscapeLeft), 0.05f);
            Assert.AreEqual(15f, Roll(Lean(15f, 40f), ScreenOrientation.LandscapeRight), 0.05f);
            Assert.AreEqual(0f, Roll(Lean(0f, 70f), ScreenOrientation.LandscapeRight), 0.05f);
        }

        [Test] public void RawDeviceAxes_FlipWithTheOrientation()
        {
            var g = new Vector3(-0.9f, 0.4f, 0f);
            Assert.Greater(Roll(g, ScreenOrientation.LandscapeRight, false), 0f);
            Assert.Less(Roll(g, ScreenOrientation.LandscapeLeft, false), 0f);
        }

        [Test] public void DeadZoneFourDegrees_FullLockAtTwentyFive_Clamped()
        {
            Assert.AreEqual(0f, TiltSteering.FromAngle(4f, 0f)); Assert.AreEqual(0f, TiltSteering.FromAngle(-3.9f, 0f));
            Assert.AreEqual(0.5f, TiltSteering.FromAngle(14.5f, 0f), 1e-4f); Assert.AreEqual(1f, TiltSteering.FromAngle(25f, 0f), 1e-4f); Assert.AreEqual(-1f, TiltSteering.FromAngle(-60f, 0f), 1e-4f);
        }

        [Test] public void Calibration_MakesTheStartingTiltNeutral()
        {
            var f = new TiltFilter();
            Assert.AreEqual(0f, f.Step(0.02f, Lean(10f), ScreenOrientation.LandscapeLeft, true));
            Assert.AreEqual(10f, f.NeutralDegrees, 0.05f);
            for (int i = 0; i < 100; i++) f.Step(0.02f, Lean(10f), ScreenOrientation.LandscapeLeft, true);
            Assert.AreEqual(0f, f.Value, 1e-3f);
            for (int i = 0; i < 100; i++) f.Step(0.02f, Lean(35f), ScreenOrientation.LandscapeLeft, true);
            Assert.AreEqual(1f, f.Value, 1e-3f);
            f.Calibrate(); f.Step(0.02f, Lean(35f), ScreenOrientation.LandscapeLeft, true);
            Assert.AreEqual(35f, f.NeutralDegrees, 0.05f); Assert.AreEqual(0f, f.Value);
        }

        [Test] public void Smoothing_TakesAboutEightHundredthsOfASecond()
        {
            var f = new TiltFilter(); f.Step(0.02f, Lean(0f), ScreenOrientation.LandscapeLeft, true);
            f.Step(TiltSteering.SmoothSeconds, Lean(30f), ScreenOrientation.LandscapeLeft, true);
            Assert.AreEqual(1f - Mathf.Exp(-1f), f.Value, 1e-3f);
        }

        [Test] public void NoReading_IsZero_AndDoesNotCalibrate()
        {
            Assert.IsFalse(TiltSteering.TryRoll(Vector3.zero, ScreenOrientation.LandscapeLeft, true, out _));
            var f = new TiltFilter(); Assert.AreEqual(0f, f.Step(0.02f, Vector3.zero, ScreenOrientation.LandscapeLeft, true)); Assert.IsTrue(f.Calibrating);
        }

        [Test] public void UnitsDoNotMatter() => Assert.AreEqual(Roll(Lean(12f), ScreenOrientation.LandscapeRight), Roll(Lean(12f) * 9.81f, ScreenOrientation.LandscapeRight), 1e-3f);
    }

    public class CameraModeTests
    {
        [Test] public void Next_CyclesThroughAllFourModes()
        {
            var m = CameraMode.ChaseFar;
            var seen = new System.Collections.Generic.List<CameraMode>();
            for (int i = 0; i < CameraModeExtensions.Count; i++) { seen.Add(m); m = m.Next(); }
            CollectionAssert.AreEqual(new[] { CameraMode.ChaseFar, CameraMode.ChaseClose, CameraMode.Hood, CameraMode.Cockpit }, seen);
            Assert.AreEqual(CameraMode.ChaseFar, m);
        }
    }

    public class NewSettingsTests
    {
        string _dir;
        [SetUp] public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "rd_settings4_" + Guid.NewGuid().ToString("N"));
        [TearDown] public void TearDown() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        GameSettingsService Make() => new GameSettingsService(new SaveService(_dir), false);

        [Test] public void Defaults()
        {
            var s = Make();
            Assert.AreEqual(ControlScheme.Buttons, s.ControlScheme);
            Assert.AreEqual(1f, s.SteeringSensitivity);
            Assert.AreEqual(CameraMode.ChaseFar, s.CameraMode);
            Assert.IsTrue(s.HudEnabled);
            Assert.IsFalse(s.DebugTouchUi);
            Assert.IsFalse(s.DebugReadout);
        }

        [Test] public void NewSettings_PersistAcrossRestart()
        {
            var a = Make();
            a.SetControlScheme(ControlScheme.Tilt);
            a.SetSteeringSensitivity(1.6f);
            a.SetCameraMode(CameraMode.Cockpit);
            a.SetHudEnabled(false);
            a.SetDebugTouchUi(true);
            a.SetDebugReadout(true);

            var b = Make(); // simulated restart
            Assert.AreEqual(ControlScheme.Tilt, b.ControlScheme);
            Assert.AreEqual(1.6f, b.SteeringSensitivity, 1e-5f);
            Assert.AreEqual(CameraMode.Cockpit, b.CameraMode);
            Assert.IsFalse(b.HudEnabled);
            Assert.IsTrue(b.DebugTouchUi);
            Assert.IsTrue(b.DebugReadout);
        }

        [Test] public void Sensitivity_IsClamped()
        {
            var s = Make();
            s.SetSteeringSensitivity(10f);
            Assert.AreEqual(GameSettingsService.MaxSensitivity, s.SteeringSensitivity);
            s.SetSteeringSensitivity(0f);
            Assert.AreEqual(GameSettingsService.MinSensitivity, s.SteeringSensitivity);
        }

        [Test] public void InvalidEnumValues_AreSanitisedOnSet()
        {
            var s = Make();
            s.SetCameraMode((CameraMode)99);
            Assert.AreEqual(CameraMode.ChaseFar, s.CameraMode);
            s.SetControlScheme((ControlScheme)42);
            Assert.AreEqual(ControlScheme.Buttons, s.ControlScheme);
        }

        [Test] public void OldSaveFile_WithoutNewFields_LoadsWithDefaults()
        {
            var save = new SaveService(_dir);
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "settings.json"), "{\"version\":1,\"quality\":2,\"masterVolume\":0.5,\"musicVolume\":0.5,\"sfxVolume\":0.5}");
            var s = new GameSettingsService(save, false);
            Assert.AreEqual(QualityPreset.High, s.Quality);
            Assert.IsTrue(s.HudEnabled);
            Assert.AreEqual(CameraMode.ChaseFar, s.CameraMode);
            Assert.AreEqual(1f, s.SteeringSensitivity);
        }

        [Test] public void Changed_RaisedForNewSettings()
        {
            var s = Make();
            int n = 0; s.Changed += () => n++;
            s.SetCameraMode(CameraMode.Hood); s.SetHudEnabled(false); s.SetControlScheme(ControlScheme.Tilt);
            Assert.AreEqual(3, n);
        }
    }
}
