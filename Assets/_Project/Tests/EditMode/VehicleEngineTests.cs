using NUnit.Framework;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Tests
{
    public class VehicleEngineTests
    {
        CarDefinition _def;
        VehicleEngine _engine;

        [SetUp] public void SetUp() { _def = ScriptableObject.CreateInstance<CarDefinition>(); _engine = new VehicleEngine(_def); }
        [TearDown] public void TearDown() => Object.DestroyImmediate(_def);

        void Run(float seconds, float throttle, float drivelineRpm, float clutch)
        {
            for (float t = 0; t < seconds; t += 0.02f) _engine.Step(0.02f, throttle, drivelineRpm, clutch);
        }

        [Test] public void DefaultDefinition_IsValid() => Assert.IsNull(_def.Validate());

        [Test] public void StartsAtIdle() => Assert.AreEqual(_def.idleRpm, _engine.Rpm, 0.01f);

        [Test] public void TorqueCurve_HitsKeyValues()
        {
            Assert.AreEqual(390f, _engine.MaxTorqueAt(5500f), 1f);
            Assert.AreEqual(230f, _engine.MaxTorqueAt(900f), 1f);
        }

        [Test] public void TorqueCurve_NeverNegative()
        {
            for (float r = 0; r < 9000; r += 250) Assert.GreaterOrEqual(_engine.MaxTorqueAt(r), 0f);
        }

        [Test] public void Rpm_FollowsDriveline_WhenClutchEngaged()
        {
            Run(2f, 0.5f, 4000f, 1f);
            Assert.AreEqual(4000f, _engine.Rpm, 50f);
        }

        [Test] public void Rpm_FreeRevs_WhenClutchOpenAndThrottleDown()
        {
            Run(2f, 1f, 0f, 0f);
            Assert.Greater(_engine.Rpm, 5000f);
            Assert.LessOrEqual(_engine.Rpm, _def.limiterRpm);
        }

        [Test] public void Rpm_NeverBelowIdle()
        {
            Run(1f, 0f, 0f, 1f);
            Assert.GreaterOrEqual(_engine.Rpm, _def.idleRpm - 0.01f);
        }

        [Test] public void RevLimiter_CutsTorque()
        {
            Run(3f, 1f, 9000f, 1f);
            Assert.IsTrue(_engine.LimiterActive);
            Assert.AreEqual(0f, _engine.Torque, 0.001f);
            Assert.LessOrEqual(_engine.Rpm, _def.limiterRpm);
        }

        [Test] public void RevLimiter_Releases_WhenRpmDrops()
        {
            Run(3f, 1f, 9000f, 1f);
            Run(2f, 1f, 3000f, 1f);
            Assert.IsFalse(_engine.LimiterActive);
            Assert.Greater(_engine.Torque, 0f);
        }

        [Test] public void EngineBraking_NegativeTorque_WhenThrottleClosedAtHighRpm()
        {
            Run(2f, 0f, 5000f, 1f);
            Assert.Less(_engine.Torque, 0f);
        }

        [Test] public void EngineBraking_NearZero_AtIdle()
        {
            Run(2f, 0f, 0f, 1f);
            Assert.AreEqual(0f, _engine.Torque, 1f);
        }

        [Test] public void FullThrottle_GivesPositiveTorque_FollowingCurve()
        {
            Run(2f, 1f, 5500f, 1f);
            Assert.AreEqual(_engine.MaxTorqueAt(_engine.Rpm), _engine.Torque, 1f);
            Assert.Greater(_engine.Torque, 300f);
        }

        [Test] public void Throttle_IsRateLimited()
        {
            _engine.Step(0.02f, 1f, 0f, 1f);
            Assert.Less(_engine.Throttle, 0.5f);
            Assert.Greater(_engine.Throttle, 0f);
        }

        [Test] public void CarDefinition_TotalRatio_SignsAndValues()
        {
            Assert.AreEqual(3.6f * 3.7f, _def.GetTotalRatio(1), 1e-4f);
            Assert.Less(_def.GetTotalRatio(-1), 0f);
            Assert.AreEqual(0f, _def.GetTotalRatio(0));
            Assert.AreEqual(0f, _def.GetTotalRatio(99));
        }

        [Test] public void CarDefinition_Validate_CatchesBadData()
        {
            _def.mass = 0f;
            Assert.IsNotNull(_def.Validate());
            _def.mass = 1000f; _def.gearRatios = new float[0];
            Assert.IsNotNull(_def.Validate());
        }

        [Test] public void TyreFriction_ToCurve_AppliesStiffnessMultiplier()
        {
            var f = new TyreFrictionSettings(0.4f, 1f, 0.8f, 0.5f, 2f).ToCurve(1.5f);
            Assert.AreEqual(3f, f.stiffness, 1e-5f);
            Assert.AreEqual(0.4f, f.extremumSlip, 1e-5f);
        }
    }
}
