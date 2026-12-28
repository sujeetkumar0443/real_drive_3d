using System.Linq;
using NUnit.Framework;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_80: every player car lights its own lenses, each lamp at its own end of the car.</summary>
    public sealed class Prompt80LampTests
    {
        static GameObject[] Cars() => AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/PlayerCars" })
            .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p => p.GetComponent<VehicleLights>() != null).ToArray();

        [Test]
        public void EveryCarLightsItsOwnLensesAtTheRightEnd()
        {
            var cars = Cars();
            Assert.AreEqual(33, cars.Length);
            foreach (var car in cars)
            {
                var v = car.GetComponent<VehicleLights>();
                Assert.IsTrue(v.OwnLenses, car.name);
                Assert.IsFalse(car.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("PLACEHOLDER")), car.name);
                foreach (var (group, end) in new[] { (v.Headlights, 1f), (v.BrakeLights, -1f), (v.ReverseLights, -1f) })
                {
                    var mesh = group.renderers.Single().GetComponent<MeshFilter>().sharedMesh;
                    Assert.IsTrue(mesh.vertices.All(p => p.z * end > 0f), $"{car.name} {group.renderers[0].name} has geometry at the wrong end");
                }
                foreach (var group in new[] { v.LeftIndicators, v.RightIndicators })
                {
                    var b = group.renderers.Single().GetComponent<MeshFilter>().sharedMesh.bounds;
                    Assert.IsTrue(b.max.z > 0f && b.min.z < 0f, car.name + " indicators front and rear");
                }
            }
        }

        [Test]
        public void TheSharedLookIsAmberWhiteAndABrakeBrighterThanTail()
        {
            Assert.Greater(LampLook.Indicator.g, LampLook.Indicator.r * 0.25f, "amber, not red");
            Assert.Less(LampLook.Indicator.b, 0.05f);
            Assert.Greater(LampLook.Reverse.g, 1f);
            Assert.Greater(LampLook.Brake.r, LampLook.Tail.r * 3f);
        }

        [Test]
        public void ASteeringWheelTurnsWithTheFrontWheels()
        {
            var spins = Cars().Select(c => c.GetComponent<SteeringWheelSpin>()).Where(s => s != null && s.Wheel != null).ToArray();
            Assert.IsNotEmpty(spins);
            foreach (var s in spins) Assert.Greater(s.Axis.z, 0.5f, s.name + " column points forwards");
            Assert.Less(SteeringWheelSpin.Angle(10f), 0f);
            Assert.AreEqual(-SteeringWheelSpin.MaxAngle, SteeringWheelSpin.Angle(90f));
        }
    }
}
