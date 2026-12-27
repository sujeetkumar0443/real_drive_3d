using NUnit.Framework;
using RealDrive.Traffic;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_41: car LOD by size on screen (moving and parked), hysteresis, never richer farther away, the draw budget only limits the full model.</summary>
    public class Traffic41Tests
    {
        static float PixelsHigh(float height, float fov, float distance) => height * TrafficLodRules.ReferenceLines / (2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * distance);

        [Test]
        public void TheFarMesh_IsUsedOnlyWhenTheCarIsSmallOnScreen()
        {
            foreach (var h in new[] { 1.1f, 1.4f, 1.8f, 2.4f })
                foreach (var fov in new[] { 60f, 74f, 88f })
                {
                    float reach = TrafficLodRules.Lod1Reach(h, fov);
                    Assert.That(reach, Is.InRange(TrafficLodRules.MinLod1Reach, TrafficLodRules.MaxLod1Reach));
                    if (reach < TrafficLodRules.MaxLod1Reach - 0.01f)
                        Assert.LessOrEqual(PixelsHigh(h, fov, reach), TrafficLodRules.FarBelowPixels + 1e-3f, $"height {h} fov {fov}");
                }
            Assert.AreEqual(87.3f, TrafficLodRules.Lod1Reach(1.4f, 60f), 0.2f);
            Assert.Greater(TrafficLodRules.Lod1Reach(1.8f, 60f), TrafficLodRules.Lod1Reach(1.4f, 60f), "a taller car keeps the detail longer");
        }

        [Test]
        public void TheTier_NeverGetsRicher_FartherFromTheCamera()
        {
            foreach (var reach in new[] { 70f, 87f, 110f })
                for (int current = -1; current <= TrafficLodRules.Culled; current++)
                {
                    int last = 0;
                    for (float d = 0f; d <= 200f; d += 0.5f)
                    {
                        int tier = TrafficLodRules.TierFor(d, reach, current);
                        Assert.GreaterOrEqual(tier, last, $"reach {reach}, current {current}, {d} m");
                        last = tier;
                    }
                }
        }

        [Test]
        public void ParkedCars_SwapMeshAtTheSameDistanceAsMovingCars_WithHysteresis()
        {
            float reach = TrafficLodRules.Lod1Reach(1.4f, 60f), h = TrafficLodRules.Hysteresis;
            Assert.AreEqual(0, ParkedCarField.TierFor(45f, reach), "45 m is well inside: the 3,000-triangle mesh (it was the far mesh from 22 m)");
            Assert.AreEqual(0, ParkedCarField.TierFor(reach - 0.1f, reach)); Assert.AreEqual(1, ParkedCarField.TierFor(reach + 0.1f, reach));
            Assert.AreEqual(0, ParkedCarField.TierFor(reach + h - 0.1f, reach, 0), "keeps its mesh a little past the boundary");
            Assert.AreEqual(1, ParkedCarField.TierFor(reach + h, reach, 0));
            Assert.AreEqual(1, ParkedCarField.TierFor(reach - h + 0.1f, reach, 1));
            Assert.AreEqual(0, ParkedCarField.TierFor(reach - h - 0.1f, reach, 1));
            Assert.LessOrEqual(ParkedCarField.NearShadowDistance, ParkedCarField.ShadowDistance);
        }

        [Test]
        public void TheDrawBudget_OnlyLimitsTheFullModel()
        {
            Assert.IsTrue(TrafficBudget.FullModelFits(0, 0, 15, 40));
            Assert.IsTrue(TrafficBudget.FullModelFits(1, 25, 15, 40));
            Assert.IsFalse(TrafficBudget.FullModelFits(1, 26, 15, 40), "does not fit: the car gets the 3,000-triangle mesh");
            Assert.IsFalse(TrafficBudget.FullModelFits(TrafficLodRules.MaxFullDetailCars, 0, 15, 400));
        }

        [Test]
        public void CarsAtTheEdgeOfTheView_GiveWayFirst()
        {
            var f = Vector3.forward;
            float centre = TrafficBudget.OffCentreWeight(f, new Vector3(0f, 0f, 20f));
            float side = TrafficBudget.OffCentreWeight(f, new Vector3(8f, 0f, 20f));
            float edge = TrafficBudget.OffCentreWeight(f, new Vector3(20f, 0f, 20f));
            Assert.AreEqual(1f, centre, 1e-3f); Assert.Greater(side, centre); Assert.Greater(edge, side); Assert.AreEqual(4f, edge, 0.01f);
        }
    }
}
