using System;
using NUnit.Framework;
using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Tests
{
    public class AudioParameterMapTests
    {
        [Test] public void Engine_Off_IsSilent()
        {
            var m = AudioParameterMap.Engine(0.5f, 1f, false);
            Assert.AreEqual(0f, m.IdleVolume + m.MidVolume + m.HighVolume);
        }

        [Test] public void Engine_AtIdle_IdleLayerDominates()
        {
            var m = AudioParameterMap.Engine(0.14f, 0f, true);
            Assert.Greater(m.IdleVolume, m.MidVolume);
            Assert.Greater(m.IdleVolume, m.HighVolume);
            Assert.AreEqual(1f, m.IdlePitch, 0.01f);
        }

        [Test] public void Engine_AtRedline_HighLayerDominates()
        {
            var m = AudioParameterMap.Engine(1f, 1f, true);
            Assert.Greater(m.HighVolume, m.MidVolume);
            Assert.Greater(m.HighVolume, m.IdleVolume);
        }

        [Test] public void Engine_MidRange_MidLayerDominates()
        {
            var m = AudioParameterMap.Engine(0.5f, 0.5f, true);
            Assert.Greater(m.MidVolume, m.IdleVolume);
            Assert.Greater(m.MidVolume, m.HighVolume);
            Assert.AreEqual(1f, m.MidPitch, 0.01f);
        }

        [Test] public void Engine_Pitch_RisesWithRpm_ForEveryLayer()
        {
            // Compare inside each layer's unclamped pitch range (pitch = rpm01 / reference, clamped to 0.6..1.8).
            Assert.Greater(AudioParameterMap.Engine(0.20f, 0.5f, true).IdlePitch, AudioParameterMap.Engine(0.10f, 0.5f, true).IdlePitch);
            Assert.Greater(AudioParameterMap.Engine(0.60f, 0.5f, true).MidPitch, AudioParameterMap.Engine(0.30f, 0.5f, true).MidPitch);
            Assert.Greater(AudioParameterMap.Engine(0.90f, 0.5f, true).HighPitch, AudioParameterMap.Engine(0.55f, 0.5f, true).HighPitch);
        }

        [Test] public void Engine_Pitch_IsClamped_AndVolumesInRange()
        {
            for (float r = 0f; r <= 1.0001f; r += 0.05f)
            {
                var m = AudioParameterMap.Engine(r, 1f, true);
                foreach (float p in new[] { m.IdlePitch, m.MidPitch, m.HighPitch }) { Assert.GreaterOrEqual(p, 0.6f); Assert.LessOrEqual(p, 1.8f); }
                foreach (float v in new[] { m.IdleVolume, m.MidVolume, m.HighVolume }) { Assert.GreaterOrEqual(v, 0f); Assert.LessOrEqual(v, 1f); }
            }
        }

        [Test] public void Engine_Crossfade_IsEqualPower()
        {
            for (float r = 0f; r <= 1.0001f; r += 0.05f)
            {
                var m = AudioParameterMap.Engine(r, 1f, true);
                float loud = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(0.7f + r * 0.3f));
                float power = m.IdleVolume * m.IdleVolume + m.MidVolume * m.MidVolume + m.HighVolume * m.HighVolume;
                Assert.AreEqual(loud * loud, power, 0.02f, "rpm01 " + r);
            }
        }

        [Test] public void Engine_ThrottleMakesItLouder()
        {
            var off = AudioParameterMap.Engine(0.5f, 0f, true);
            var on = AudioParameterMap.Engine(0.5f, 1f, true);
            Assert.Greater(on.MidVolume, off.MidVolume);
        }

        [Test] public void Squeal_SilentWhenGripping_FullWhenSliding_AndMonotonic()
        {
            Assert.AreEqual(0f, AudioParameterMap.SquealVolume(0.1f));
            Assert.AreEqual(0f, AudioParameterMap.SquealVolume(0.4f), 1e-4f);
            Assert.AreEqual(1f, AudioParameterMap.SquealVolume(1.0f), 1e-4f);
            Assert.AreEqual(1f, AudioParameterMap.SquealVolume(2.0f), 1e-4f);
            float prev = -1f;
            for (float s = 0f; s <= 1.2f; s += 0.05f) { float v = AudioParameterMap.SquealVolume(s); Assert.GreaterOrEqual(v, prev); prev = v; }
        }

        [Test] public void Squeal_PitchRisesWithSlip() => Assert.Greater(AudioParameterMap.SquealPitch(1f), AudioParameterMap.SquealPitch(0.2f));

        [Test] public void Wind_ZeroAtStandstill_MonotonicAndBounded()
        {
            Assert.AreEqual(0f, AudioParameterMap.WindVolume(0f));
            float prev = -1f;
            for (float v = 0f; v <= 300f; v += 20f) { float w = AudioParameterMap.WindVolume(v); Assert.GreaterOrEqual(w, prev); Assert.LessOrEqual(w, 0.9001f); prev = w; }
            Assert.Greater(AudioParameterMap.WindPitch(200f), AudioParameterMap.WindPitch(20f));
        }

        [Test] public void BrakeSound_NeedsPressureAndSpeed()
        {
            Assert.AreEqual(0f, AudioParameterMap.BrakeVolume(0.2f, 100f));
            Assert.AreEqual(0f, AudioParameterMap.BrakeVolume(1f, 5f));
            Assert.Greater(AudioParameterMap.BrakeVolume(1f, 80f), 0.3f);
        }

        [Test] public void Impact_VolumeUpAndPitchDownWithStrength()
        {
            Assert.Greater(AudioParameterMap.ImpactVolume(1f), AudioParameterMap.ImpactVolume(0.1f));
            Assert.Less(AudioParameterMap.ImpactPitch(1f), AudioParameterMap.ImpactPitch(0.1f));
            Assert.LessOrEqual(AudioParameterMap.ImpactVolume(5f), 1f);
        }

        [Test] public void ImpactMapping_ThresholdsAndMonotonic()
        {
            Assert.AreEqual(0f, ImpactMapping.Strength01(ImpactMapping.MinImpulse * 0.5f));
            Assert.AreEqual(1f, ImpactMapping.Strength01(ImpactMapping.MaxImpulse * 2f));
            float prev = -1f;
            for (float i = 0f; i <= 20000f; i += 500f) { float s = ImpactMapping.Strength01(i); Assert.GreaterOrEqual(s, prev); prev = s; }
        }
    }

    public class SkidMarkSystemTests
    {
        GameObject _root;
        SkidMarkSystem _sys;
        SkidMarkSystem.Settings _s;
        const float Now = 0f;

        [SetUp] public void SetUp()
        {
            _root = new GameObject("skid_test_root");
            _s = new SkidMarkSystem.Settings { maxChunks = 4, quadsPerChunk = 5, minSegment = 0.15f, width = 0.26f, holdSeconds = 2f, fadeSeconds = 2f, lift = 0.02f };
            var pool = new PoolService(_root.transform);
            var template = SkidMarkSystem.CreateTemplate(null, _root.transform);
            _sys = new SkidMarkSystem(pool, template, 4, _s, Color.black);
        }

        [TearDown] public void TearDown()
        {
            _sys.Dispose();
            UnityEngine.Object.DestroyImmediate(_root);
        }

        void Drive(int wheel, int points, float startX = 0f, float now = Now)
        {
            for (int i = 0; i < points; i++)
                _sys.AddPoint(wheel, new Vector3(startX + i * 0.2f, 0f, wheel), Vector3.up, Vector3.right, 1f, now);
        }

        int TotalObjects() => _root.transform.childCount + _sys.ActiveChunkCount;

        [Test] public void Construction_PrewarmsPool_NothingActive()
        {
            Assert.AreEqual(0, _sys.ActiveChunkCount);
            Assert.AreEqual(_s.maxChunks + 1, _root.transform.childCount); // pooled chunks + template
            Assert.AreEqual(_s.maxChunks * _s.quadsPerChunk, _sys.MaxQuads);
        }

        [Test] public void FirstPoint_OnlyAnchors_ThenQuadsAreAdded()
        {
            Drive(0, 1);
            Assert.AreEqual(0, _sys.TotalQuadCount);
            Drive(0, 4);
            Assert.AreEqual(3, _sys.TotalQuadCount);
            Assert.AreEqual(1, _sys.ActiveChunkCount);
        }

        [Test] public void PointsCloserThanMinSegment_AreIgnored()
        {
            _sys.AddPoint(0, Vector3.zero, Vector3.up, Vector3.right, 1f, Now);
            for (int i = 0; i < 20; i++) _sys.AddPoint(0, new Vector3(0.005f * i, 0f, 0f), Vector3.up, Vector3.right, 1f, Now);
            Assert.AreEqual(0, _sys.TotalQuadCount);
        }

        [Test] public void LongTrail_SpansChunks_ButNeverExceedsTheCap()
        {
            for (int i = 0; i < 600; i++)
            {
                _sys.AddPoint(0, new Vector3(i * 0.2f, 0f, 0f), Vector3.up, Vector3.right, 1f, i * 0.02f);
                _sys.Tick(i * 0.02f);
                Assert.LessOrEqual(_sys.ActiveChunkCount, _s.maxChunks);
                Assert.LessOrEqual(_sys.TotalQuadCount, _sys.MaxQuads);
            }
            Assert.AreEqual(_s.maxChunks, _sys.ActiveChunkCount);
        }

        [Test] public void FourWheelsSkidding_RespectCap_AndCreateNoNewObjects()
        {
            int before = TotalObjects();
            for (int i = 0; i < 300; i++)
            {
                for (int w = 0; w < 4; w++)
                    _sys.AddPoint(w, new Vector3(i * 0.2f, 0f, w * 2f), Vector3.up, Vector3.right, 1f, i * 0.02f);
                _sys.Tick(i * 0.02f);
                Assert.LessOrEqual(_sys.ActiveChunkCount, _s.maxChunks);
                Assert.AreEqual(before, TotalObjects(), "pool must not create or lose objects at runtime");
            }
        }

        [Test] public void WheelsUseSeparateChunks()
        {
            Drive(0, 3); Drive(1, 3); Drive(2, 3);
            Assert.AreEqual(3, _sys.ActiveChunkCount);
        }

        [Test] public void EndedTrail_StaysDuringHold_ThenFadesAndReturnsToPool()
        {
            int before = TotalObjects();
            Drive(0, 4);
            _sys.EndTrail(0, 10f);
            _sys.Tick(10f);
            Assert.AreEqual(1, _sys.ActiveChunkCount);
            _sys.Tick(10f + _s.holdSeconds * 0.9f);
            Assert.AreEqual(1, _sys.ActiveChunkCount, "still visible during hold");
            _sys.Tick(10f + _s.holdSeconds + _s.fadeSeconds * 0.5f);
            Assert.AreEqual(1, _sys.ActiveChunkCount, "still fading");
            _sys.Tick(10f + _s.holdSeconds + _s.fadeSeconds + 0.1f);
            Assert.AreEqual(0, _sys.ActiveChunkCount);
            Assert.AreEqual(before, TotalObjects());
        }

        [Test] public void NewTrailAfterEnd_StartsFresh_NotConnected()
        {
            Drive(0, 4);
            _sys.EndTrail(0, 1f);
            Drive(0, 1, 50f, 1f);   // anchors a new trail far away
            Assert.AreEqual(2, _sys.ActiveChunkCount);
            Assert.AreEqual(3, _sys.TotalQuadCount);
        }

        [Test] public void Mesh_KeepsConsistentVertexCount_WhileQuadsGrow()
        {
            // Regression: partial uploads used to shrink the vertex arrays below what the index buffer referenced
            // ("Mesh.vertices is too small", "Mesh.colors/uv is out of bounds"). Unity logs those as errors,
            // which fail the test.
            int fullVerts = 2 * (_s.quadsPerChunk + 1);
            for (int i = 0; i < 40; i++)
            {
                _sys.AddPoint(0, new Vector3(i * 0.2f, 0f, 0f), Vector3.up, Vector3.right, 1f, i * 0.02f);
                _sys.Tick(i * 0.02f);
                for (int c = 0; c < _sys.ActiveChunkCount; c++)
                {
                    var mesh = _sys.GetActiveMesh(c);
                    Assert.AreEqual(fullVerts, mesh.vertexCount, "vertex count must stay fixed");
                    Assert.LessOrEqual(mesh.GetSubMesh(0).indexCount, _s.quadsPerChunk * 6);
                    Assert.AreEqual(0, mesh.GetSubMesh(0).indexCount % 6);
                }
            }
            var first = _sys.GetActiveMesh(0);
            Assert.AreEqual(fullVerts, first.vertexCount);
            Assert.AreEqual(fullVerts, first.uv.Length);
            Assert.AreEqual(fullVerts, first.colors32.Length);
        }

        [Test] public void Clear_ReturnsEverythingToThePool()
        {
            Drive(0, 30); Drive(1, 30);
            _sys.Clear();
            Assert.AreEqual(0, _sys.ActiveChunkCount);
            Assert.AreEqual(_s.maxChunks + 1, _root.transform.childCount);
        }

        [Test] public void Steady_State_DoesNotAllocatePerCall()
        {
            // warm up (first use of mesh uploads / lists)
            for (int i = 0; i < 100; i++) { for (int w = 0; w < 4; w++) _sys.AddPoint(w, new Vector3(i * 0.2f, 0f, w * 2f), Vector3.up, Vector3.right, 1f, i * 0.02f); _sys.Tick(i * 0.02f); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 100; i < 400; i++) { for (int w = 0; w < 4; w++) _sys.AddPoint(w, new Vector3(i * 0.2f, 0f, w * 2f), Vector3.up, Vector3.right, 1f, i * 0.02f); _sys.Tick(i * 0.02f); }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            // 1200 AddPoint + 300 Tick calls: anything per-call would be many KB.
            Assert.Less(allocated, 8 * 1024, "allocated bytes: " + allocated);
        }
    }

    public class LightsAndIgnitionTests
    {
        [Test] public void BrakeLights_OnForBrakeOrHandbrake()
        {
            Assert.IsFalse(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry()));
            Assert.IsTrue(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry { Brake = 0.5f }));
            Assert.IsTrue(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry { Handbrake = 0.5f }));
            Assert.IsFalse(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry { Throttle = 1f }));
        }

        [Test] public void ReverseLights_OnlyInReverseGear()
        {
            Assert.IsTrue(VehicleLightLogic.ReverseLightsOn(new VehicleTelemetry { Gear = -1 }));
            Assert.IsFalse(VehicleLightLogic.ReverseLightsOn(new VehicleTelemetry { Gear = 1 }));
        }

        [Test] public void Indicators_Blink_AtTheConfiguredRate()
        {
            Assert.IsTrue(VehicleLightLogic.BlinkOn(0f, 1.5f));
            Assert.IsFalse(VehicleLightLogic.BlinkOn(1f / 3f + 0.01f, 1.5f));
            Assert.IsTrue(VehicleLightLogic.BlinkOn(2f / 3f + 0.01f, 1.5f));
        }

        [Test] public void LightGroup_SwapsEmissiveMaterials_AndTogglesRealLights()
        {
            var shader = Shader.Find("Sprites/Default");
            var on = new Material(shader) { name = "on" };
            var dim = new Material(shader) { name = "dim" };
            var off = new Material(shader) { name = "off" };
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var lightGo = new GameObject("l");
            var light = lightGo.AddComponent<Light>();
            try
            {
                var g = new LightGroup { renderers = new[] { go.GetComponent<Renderer>() }, onMaterial = on, dimMaterial = dim, offMaterial = off, lights = new[] { light } };
                g.Set(2);
                Assert.AreSame(on, go.GetComponent<Renderer>().sharedMaterial);
                Assert.IsTrue(light.enabled);
                g.Set(1);
                Assert.AreSame(dim, go.GetComponent<Renderer>().sharedMaterial);
                Assert.IsFalse(light.enabled);
                g.Set(0);
                Assert.AreSame(off, go.GetComponent<Renderer>().sharedMaterial);

                g.dimMaterial = null;
                g.Set(1);
                Assert.AreSame(off, go.GetComponent<Renderer>().sharedMaterial);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(lightGo);
                UnityEngine.Object.DestroyImmediate(on); UnityEngine.Object.DestroyImmediate(dim); UnityEngine.Object.DestroyImmediate(off);
            }
        }

        [Test] public void Engine_Off_WindsDownToZero_NoTorque_ThenCranksBackToIdle()
        {
            var def = ScriptableObject.CreateInstance<CarDefinition>();
            try
            {
                var e = new VehicleEngine(def);
                e.SetRunning(false);
                for (int i = 0; i < 100; i++) e.Step(0.02f, 1f, 3000f, 1f);
                Assert.AreEqual(0f, e.Rpm, 0.01f);
                Assert.AreEqual(0f, e.Torque);
                e.SetRunning(true);
                e.Step(0.02f, 1f, 0f, 1f);
                Assert.Less(e.Rpm, def.idleRpm);
                Assert.AreEqual(0f, e.Torque, "no torque while cranking");
                for (int i = 0; i < 60; i++) e.Step(0.02f, 0f, 0f, 1f);
                Assert.AreEqual(def.idleRpm, e.Rpm, 30f);
                for (int i = 0; i < 50; i++) e.Step(0.02f, 1f, 0f, 1f);
                Assert.Greater(e.Torque, 0f);
            }
            finally { UnityEngine.Object.DestroyImmediate(def); }
        }
    }
}
