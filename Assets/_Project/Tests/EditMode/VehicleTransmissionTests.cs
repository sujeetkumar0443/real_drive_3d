using NUnit.Framework;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Tests
{
    public class VehicleTransmissionTests
    {
        CarDefinition _def;
        VehicleTransmission _tx;

        [SetUp] public void SetUp() { _def = ScriptableObject.CreateInstance<CarDefinition>(); _tx = new VehicleTransmission(_def); }
        [TearDown] public void TearDown() => Object.DestroyImmediate(_def);

        void Run(float seconds, float rpm, float throttle)
        {
            for (float t = 0; t < seconds; t += 0.02f) _tx.Step(0.02f, rpm, throttle);
        }

        [Test] public void StartsInFirst_Automatic_ClutchEngaged()
        {
            Assert.AreEqual(1, _tx.Gear);
            Assert.AreEqual(TransmissionMode.Automatic, _tx.Mode);
            Assert.AreEqual(1f, _tx.Clutch);
            Assert.AreEqual(3.6f * 3.7f, _tx.TotalRatio, 1e-4f);
        }

        [Test] public void Auto_UpshiftsAtHighRpm_AndOpensClutch()
        {
            _tx.Step(0.02f, 6500f, 1f);
            Assert.AreEqual(2, _tx.Gear);
            Assert.IsTrue(_tx.IsShifting);
            Assert.AreEqual(0f, _tx.Clutch);
        }

        [Test] public void Auto_DoesNotShift_InMidRange()
        {
            Run(3f, 4000f, 0.5f);
            Assert.AreEqual(1, _tx.Gear);
        }

        [Test] public void Clutch_ReengagesAfterShift()
        {
            _tx.Step(0.02f, 6500f, 1f);
            Run(0.6f, 4000f, 0.5f);
            Assert.IsFalse(_tx.IsShifting);
            Assert.AreEqual(1f, _tx.Clutch, 1e-4f);
        }

        [Test] public void Auto_RespectsMinimumShiftInterval()
        {
            _tx.Step(0.02f, 6500f, 1f);       // 1 -> 2
            Run(0.5f, 6500f, 1f);              // still within the 0.8 s interval
            Assert.AreEqual(2, _tx.Gear);
            Run(0.6f, 6500f, 1f);              // interval elapsed
            Assert.AreEqual(3, _tx.Gear);
        }

        [Test] public void Auto_DownshiftsAtLowRpm()
        {
            _tx.Step(0.02f, 6500f, 1f);       // to 2nd
            Run(1.0f, 4000f, 0.5f);
            Assert.AreEqual(2, _tx.Gear);
            Run(0.1f, 1800f, 0.2f);
            Assert.AreEqual(1, _tx.Gear);
        }

        [Test] public void Auto_DoesNotUpshift_IfNextGearWouldFallBelowDownshiftPoint()
        {
            // Last gear: no gear above.
            for (int i = 0; i < 10; i++) { _tx.Step(0.02f, 6500f, 1f); Run(1.0f, 4000f, 0.5f); }
            Assert.AreEqual(_tx.GearCount, _tx.Gear);
            Run(2f, 7000f, 1f);
            Assert.AreEqual(_tx.GearCount, _tx.Gear);
        }

        [Test] public void Manual_DoesNotAutoShift_ButShiftsOnRequest()
        {
            _tx.Mode = TransmissionMode.Manual;
            Run(2f, 7000f, 1f);
            Assert.AreEqual(1, _tx.Gear);
            Assert.IsTrue(_tx.ShiftUp());
            Assert.AreEqual(2, _tx.Gear);
            Assert.IsFalse(_tx.ShiftUp(), "cannot shift while a shift is in progress");
            Run(0.5f, 4000f, 0.5f);
            Assert.IsTrue(_tx.ShiftDown());
            Assert.AreEqual(1, _tx.Gear);
        }

        [Test] public void Manual_ShiftBounds()
        {
            _tx.Mode = TransmissionMode.Manual;
            Assert.IsFalse(_tx.ShiftDown(), "already in first");
            for (int i = 0; i < 12; i++) { _tx.ShiftUp(); Run(0.5f, 4000f, 0.5f); }
            Assert.AreEqual(_tx.GearCount, _tx.Gear);
            Assert.IsFalse(_tx.ShiftUp());
        }

        [Test] public void ToggleMode_SwitchesBetweenAutoAndManual()
        {
            _tx.ToggleMode();
            Assert.AreEqual(TransmissionMode.Manual, _tx.Mode);
            _tx.ToggleMode();
            Assert.AreEqual(TransmissionMode.Automatic, _tx.Mode);
        }

        [Test] public void Reverse_HasNegativeRatio_AndReturnsToFirst()
        {
            _tx.SetReverse(true);
            Assert.AreEqual(-1, _tx.Gear);
            Assert.IsTrue(_tx.IsReverse);
            Assert.Less(_tx.TotalRatio, 0f);
            _tx.SetReverse(false);
            Assert.AreEqual(1, _tx.Gear);
        }

        [Test] public void Auto_DoesNotShiftInReverse()
        {
            _tx.SetReverse(true);
            Run(2f, 7000f, 1f);
            Assert.AreEqual(-1, _tx.Gear);
        }

        [Test] public void PedalLogic_ForwardThrottleAndBrake()
        {
            var r = PedalLogic.Resolve(1f, 0f, 10f, false);
            Assert.AreEqual(1f, r.Throttle); Assert.AreEqual(0f, r.Brake); Assert.IsFalse(r.Reverse);
            r = PedalLogic.Resolve(0f, 1f, 10f, false);
            Assert.AreEqual(0f, r.Throttle); Assert.AreEqual(1f, r.Brake); Assert.IsFalse(r.Reverse);
        }

        [Test] public void PedalLogic_PushedAgainstTheGear_PedalsStillStopTheCar()
        {
            var r = PedalLogic.Resolve(0f, 1f, -4f, false);   // bounced backwards, brake pressed
            Assert.IsFalse(r.Reverse); Assert.AreEqual(1f, r.Brake); Assert.AreEqual(0f, r.Throttle);
            r = PedalLogic.Resolve(1f, 0f, -4f, false);       // bounced backwards, gas pressed
            Assert.IsFalse(r.Reverse); Assert.AreEqual(1f, r.Brake); Assert.AreEqual(0f, r.Throttle);
            r = PedalLogic.Resolve(0f, 1f, 4f, true);         // in reverse, pushed forwards, brake pressed
            Assert.IsFalse(r.Reverse); Assert.AreEqual(1f, r.Brake); Assert.AreEqual(0f, r.Throttle);
        }

        [Test] public void PedalLogic_BrakeWhenStopped_SelectsReverse()
        {
            var r = PedalLogic.Resolve(0f, 1f, 0.1f, false);
            Assert.IsTrue(r.Reverse);
            Assert.AreEqual(1f, r.Throttle);
            Assert.AreEqual(0f, r.Brake);
        }

        [Test] public void PedalLogic_InReverse_ThrottleBrakesWhileRollingBack_ThenGoesForward()
        {
            var r = PedalLogic.Resolve(1f, 0f, -5f, true);
            Assert.IsTrue(r.Reverse);
            Assert.AreEqual(1f, r.Brake);
            Assert.AreEqual(0f, r.Throttle);
            r = PedalLogic.Resolve(1f, 0f, -0.1f, true);
            Assert.IsFalse(r.Reverse);
            Assert.AreEqual(1f, r.Throttle);
        }
    }
}
