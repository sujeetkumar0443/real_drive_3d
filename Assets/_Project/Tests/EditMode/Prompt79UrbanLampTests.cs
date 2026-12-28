using System.Linq;
using NUnit.Framework;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_79: the urban player car lights the model's own lenses; no added patches; its interior has the steering wheel.</summary>
    public sealed class Prompt79UrbanLampTests
    {
        static GameObject Urban() => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/PlayerCars/urban.prefab");

        [Test]
        public void EveryGroupLightsItsOwnLensAndNothingElseIsAdded()
        {
            var car = Urban(); var v = car.GetComponent<VehicleLights>();
            Assert.IsTrue(v.OwnLenses, "the lamp batcher must not draw patches on this car");
            var groups = new[] { (v.Headlights, "Lamp_Head"), (v.BrakeLights, "Lamp_Tail"), (v.ReverseLights, "Lamp_Reverse"), (v.LeftIndicators, "Lamp_Left"), (v.RightIndicators, "Lamp_Right") };
            foreach (var (group, name) in groups)
            {
                Assert.AreEqual(1, group.renderers.Length, name);
                Assert.AreEqual(name, group.renderers[0].name);
                Assert.IsTrue(group.emissive && !group.tintBase, name + " keeps the lens look when off");
                Assert.AreEqual(Color.black, group.emissionOff, name);
            }
            Assert.AreEqual(2, v.Headlights.lights.Length, "the headlight beam stays");
            Assert.Greater(v.BrakeLights.emissionOn.r, v.BrakeLights.emissionDim.r * 3f);
            Assert.IsFalse(car.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("PLACEHOLDER")));
        }

        [Test]
        public void IndicatorsSitFrontAndRearOnTheirOwnSide()
        {
            var v = Urban().GetComponent<VehicleLights>();
            foreach (var (group, side) in new[] { (v.LeftIndicators, -1f), (v.RightIndicators, 1f) })
            {
                var b = group.renderers[0].GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.Greater(side * b.center.x, 0.2f);
                Assert.Greater(b.max.z, 1.5f, "front lens");
                Assert.Less(b.min.z, -1.5f, "rear lens");
            }
        }

        [Test]
        public void TheSteeringWheelIsInTheInteriorOnce()
        {
            // PROMPT_80: the wheel is its own object so that it can turn; it must not also be left in the interior meshes.
            var model = Urban().transform.Find("Model");
            var wheel = model.Find("SteeringWheel").GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(172, wheel.triangles.Length / 3, "the model's wheel has 172 triangles");
            var traffic = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Generated/TrafficMeshes/urban_Inside.asset");
            var inside = model.Find("Inside");
            if (inside != null) Assert.LessOrEqual(inside.GetComponent<MeshFilter>().sharedMesh.triangles.Length, traffic.triangles.Length);
        }
    }
}
