using NUnit.Framework;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Tests
{
    public class VehicleDynamicsHelperTests
    {
        CarDefinition _def;
        [SetUp] public void SetUp() => _def = ScriptableObject.CreateInstance<CarDefinition>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(_def);

        [Test] public void Steering_AngleShrinksWithSpeed()
        {
            var s = new VehicleSteering(_def);
            Assert.AreEqual(_def.maxSteerAngle, s.MaxAngleAt(0f), 1e-3f);
            Assert.AreEqual(_def.highSpeedSteerAngle, s.MaxAngleAt(_def.highSpeedKmh / 3.6f), 1e-3f);
            Assert.AreEqual(_def.highSpeedSteerAngle, s.MaxAngleAt(200f), 1e-3f);
            float mid = s.MaxAngleAt(_def.highSpeedKmh / 3.6f * 0.5f);
            Assert.Greater(mid, _def.highSpeedSteerAngle);
            Assert.Less(mid, _def.maxSteerAngle);
        }

        [Test] public void Steering_IsRateLimited()
        {
            var s = new VehicleSteering(_def);
            float a = s.Step(0.02f, 1f, 0f);
            Assert.AreEqual(_def.steerSpeed * 0.02f, a, 1e-3f);
        }

        [Test] public void Steering_ReachesTarget_AndReturnsToCentre()
        {
            var s = new VehicleSteering(_def);
            for (int i = 0; i < 100; i++) s.Step(0.02f, -1f, 0f);
            Assert.AreEqual(-_def.maxSteerAngle, s.Angle, 1e-3f);
            for (int i = 0; i < 100; i++) s.Step(0.02f, 0f, 0f);
            Assert.AreEqual(0f, s.Angle, 1e-3f);
        }

        [Test] public void Steering_ReturnsFasterThanItTurns()
        {
            var s = new VehicleSteering(_def);
            for (int i = 0; i < 100; i++) s.Step(0.02f, 1f, 0f);
            float before = s.Angle;
            s.Step(0.02f, 0f, 0f);
            Assert.AreEqual(_def.steerReturnSpeed * 0.02f, before - s.Angle, 1e-3f);
        }

        [Test] public void Ackermann_InnerWheelTurnsMore_RightTurn()
        {
            VehicleSteering.Ackermann(20f, 2.65f, 1.8f, out float left, out float right);
            Assert.Greater(right, left);
            Assert.Greater(left, 0f);
        }

        [Test] public void Ackermann_IsSymmetric_AndStraightIsZero()
        {
            VehicleSteering.Ackermann(20f, 2.65f, 1.8f, out float l1, out float r1);
            VehicleSteering.Ackermann(-20f, 2.65f, 1.8f, out float l2, out float r2);
            Assert.AreEqual(l1, -r2, 1e-3f);
            Assert.AreEqual(r1, -l2, 1e-3f);
            VehicleSteering.Ackermann(0f, 2.65f, 1.8f, out float l0, out float r0);
            Assert.AreEqual(0f, l0); Assert.AreEqual(0f, r0);
        }

        [Test] public void Braking_FrontAndRearSumToTotal_WithBias()
        {
            var b = new VehicleBraking(_def);
            b.Compute(1f, 0f, false, out float f, out float r);
            Assert.AreEqual(_def.maxBrakeTorque, (f + r) * 2f, 0.01f);
            Assert.AreEqual(_def.brakeBias, f * 2f / _def.maxBrakeTorque, 1e-4f);
        }

        [Test] public void Braking_HandbrakeOnlyAffectsRear()
        {
            var b = new VehicleBraking(_def);
            b.Compute(0f, 1f, false, out float f, out float r);
            Assert.AreEqual(0f, f);
            Assert.AreEqual(_def.handbrakeTorque * 0.5f, r, 0.01f);
        }

        [Test] public void Braking_ParkingHold_AddsTorque_OnlyWhenRequested()
        {
            var b = new VehicleBraking(_def);
            b.Compute(0f, 0f, false, out float f0, out float r0);
            b.Compute(0f, 0f, true, out float f1, out float r1);
            Assert.AreEqual(0f, f0); Assert.AreEqual(0f, r0);
            Assert.AreEqual(_def.parkingHoldTorque, f1); Assert.AreEqual(_def.parkingHoldTorque, r1);
        }

        [Test] public void AntiRoll_OpposesRoll_AndIsZeroWhenLevel()
        {
            Assert.AreEqual(0f, VehicleSuspension.AntiRollForce(0.5f, 0.5f, 6000f));
            Assert.AreEqual(-1800f, VehicleSuspension.AntiRollForce(0.2f, 0.5f, 6000f), 1e-2f);
            Assert.AreEqual(1800f, VehicleSuspension.AntiRollForce(0.5f, 0.2f, 6000f), 1e-2f);
        }
    }
}
