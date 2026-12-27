using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Traffic;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_48: every car has a full light layout, the lamp state rules, and lamps that do not depend on the car's LOD.</summary>
    public sealed class CarLightTests
    {
        static List<GameObject> TrafficPrefabs()
        {
            var list = new List<GameObject>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Traffic" }))
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (p != null && p.GetComponent<TrafficCarModel>() != null) list.Add(p);
            }
            return list;
        }

        [Test]
        public void EveryCarHasACompleteLightLayout()
        {
            var cars = TrafficPrefabs();
            Assert.GreaterOrEqual(cars.Count, 33);
            foreach (var p in cars)
            {
                string id = p.GetComponent<TrafficCarModel>().modelId;
                var layout = CarLightCatalog.Find(id);
                Assert.IsNotNull(layout, id + " has no layout");
                Assert.IsTrue(layout.Complete, id + " is missing a lamp");
            }
        }

        [Test]
        public void LampsSitOnTheRightSideAndEndOfEachCar()
        {
            foreach (var p in TrafficPrefabs())
            {
                var m = p.GetComponent<TrafficCarModel>();
                var layout = CarLightCatalog.Find(m.modelId);
                var at = new Dictionary<LampSlot, Vector3>();
                foreach (var l in layout.lamps) at[l.slot] = l.centre;
                foreach (var left in new[] { LampSlot.HeadL, LampSlot.TailL, LampSlot.ReverseL, LampSlot.FrontLeft, LampSlot.RearLeft, LampSlot.SideLeft })
                    Assert.Less(at[left].x, 0f, m.modelId + " " + left);
                foreach (var right in new[] { LampSlot.HeadR, LampSlot.TailR, LampSlot.ReverseR, LampSlot.FrontRight, LampSlot.RearRight, LampSlot.SideRight })
                    Assert.Greater(at[right].x, 0f, m.modelId + " " + right);
                Assert.Greater(at[LampSlot.FrontLeft].z, at[LampSlot.SideLeft].z, m.modelId + " side lens is behind the front lens");
                Assert.Greater(at[LampSlot.SideLeft].z, at[LampSlot.RearLeft].z, m.modelId + " side lens is ahead of the rear lens");
                foreach (var kv in at)
                {
                    Assert.LessOrEqual(Mathf.Abs(kv.Value.x), m.width * 0.5f + 0.15f, m.modelId + " " + kv.Key + " floats beside the car");
                    Assert.LessOrEqual(Mathf.Abs(kv.Value.z), m.length * 0.5f + 0.3f, m.modelId + " " + kv.Key + " floats past the car");
                    Assert.That(kv.Value.y, Is.InRange(0.15f, m.height), m.modelId + " " + kv.Key + " height");
                }
            }
        }

        [Test]
        public void IndicatorsWorkPerSideAndHazardsBlinkBoth()
        {
            var left = CarLampLogic.Make(false, false, false, false, true, false, false, true);
            Assert.IsTrue(left.indicatorLeft); Assert.IsFalse(left.indicatorRight);
            var right = CarLampLogic.Make(false, false, false, false, false, true, false, true);
            Assert.IsFalse(right.indicatorLeft); Assert.IsTrue(right.indicatorRight);
            var hazard = CarLampLogic.Make(false, false, false, false, false, false, true, true);
            Assert.IsTrue(hazard.indicatorLeft && hazard.indicatorRight);
            Assert.IsFalse(CarLampLogic.Make(false, false, false, false, true, true, true, false).AnyLit, "nothing in the dark half of the blink");

            foreach (var slot in new[] { LampSlot.FrontLeft, LampSlot.RearLeft, LampSlot.SideLeft })
            {
                Assert.IsTrue(CarLampLogic.Lit(slot, left, out var colour), slot.ToString());
                Assert.AreEqual(CarLampLogic.Amber, colour);
                Assert.IsFalse(CarLampLogic.Lit(slot, right, out _), slot.ToString());
            }
            foreach (var slot in new[] { LampSlot.FrontRight, LampSlot.RearRight, LampSlot.SideRight })
            {
                Assert.IsTrue(CarLampLogic.Lit(slot, right, out _), slot.ToString());
                Assert.IsFalse(CarLampLogic.Lit(slot, left, out _), slot.ToString());
            }
        }

        [Test]
        public void IndicatorsBlinkAtOneAndAHalfHertz()
        {
            int switches = 0; bool last = CarLampLogic.Blink(0.001f);
            for (int i = 1; i < 4000; i++)
            {
                bool on = CarLampLogic.Blink(0.001f + i * 0.001f);
                if (on != last) { switches++; last = on; }
            }
            Assert.That(switches, Is.InRange(11, 12), "4 s at 1.5 Hz is 6 cycles");
        }

        [Test]
        public void BrakeLampsAreBrightWhenBrakingDimWithHeadlightsOffOtherwise()
        {
            var off = new LampState();
            var lights = new LampState { head = true };
            var braking = new LampState { brake = true };
            var both = new LampState { head = true, brake = true };
            Assert.IsFalse(CarLampLogic.Lit(LampSlot.TailL, off, out _));
            Assert.IsTrue(CarLampLogic.Lit(LampSlot.TailL, lights, out var dim)); Assert.AreEqual(CarLampLogic.TailRed, dim);
            Assert.IsTrue(CarLampLogic.Lit(LampSlot.TailR, braking, out var bright)); Assert.AreEqual(CarLampLogic.BrakeRed, bright);
            Assert.IsTrue(CarLampLogic.Lit(LampSlot.TailL, both, out var over)); Assert.AreEqual(CarLampLogic.BrakeRed, over);
            Assert.Greater(bright.r, dim.r * 3f);
            Assert.IsFalse(CarLampLogic.Lit(LampSlot.ReverseL, both, out _));
            Assert.IsTrue(CarLampLogic.Lit(LampSlot.ReverseL, new LampState { reverse = true }, out _));
        }

        [Test]
        public void ParkedCarsShowOnlyParkingLampsAtNight()
        {
            Assert.IsFalse(TrafficLamps.Parked(false).AnyLit);
            var night = TrafficLamps.Parked(true);
            Assert.IsTrue(CarLampLogic.Lit(LampSlot.HeadL, night, out var front)); Assert.AreEqual(CarLampLogic.ParkWhite, front);
            Assert.IsTrue(CarLampLogic.Lit(LampSlot.TailL, night, out var rear)); Assert.AreEqual(CarLampLogic.TailRed, rear);
            Assert.IsFalse(CarLampLogic.Lit(LampSlot.FrontLeft, night, out _));
        }

        static Lane Path(bool connector, params Vector2[] points)
        {
            var lane = new Lane { isConnector = connector, points = points };
            lane.Prepare();
            return lane;
        }

        [Test]
        public void TrafficSignalsTheTurnItIsAboutToMake()
        {
            var road = Path(false, new Vector2(0f, -50f), Vector2.zero);
            var toRight = Path(true, Vector2.zero, new Vector2(0f, 4f), new Vector2(3f, 7f), new Vector2(7f, 8f), new Vector2(10f, 8f));
            var toLeft = Path(true, Vector2.zero, new Vector2(0f, 4f), new Vector2(-3f, 7f), new Vector2(-7f, 8f), new Vector2(-10f, 8f));
            var straight = Path(true, Vector2.zero, new Vector2(0f, 10f));
            Assert.AreEqual(1, TrafficLamps.TurnSignal(road, toRight, 10f));
            Assert.AreEqual(-1, TrafficLamps.TurnSignal(road, toLeft, 10f));
            Assert.AreEqual(-1, TrafficLamps.TurnSignal(toLeft, road, 100f), "keeps signalling through the junction");
            Assert.AreEqual(0, TrafficLamps.TurnSignal(road, straight, 10f));
            Assert.AreEqual(0, TrafficLamps.TurnSignal(road, toRight, TrafficLamps.SignalAhead + 1f), "too early to signal");

            var state = TrafficLamps.State(false, true, -1, false, true);
            Assert.IsTrue(state.brake && state.indicatorLeft);
            Assert.IsFalse(state.indicatorRight || state.head);
        }

        [Test]
        public void LampsDoNotDependOnTheCarsDetailLevel()
        {
            var prefab = TrafficPrefabs()[0];
            var car = Object.Instantiate(prefab);
            var host = new GameObject("lamps");
            try
            {
                var model = car.GetComponent<TrafficCarModel>();
                var layout = CarLightCatalog.Find(model.modelId);
                var batcher = host.AddComponent<CarLampBatcher>();
                var all = CarLampLogic.Make(true, false, true, true, true, true, false, true);
                batcher.Add(layout, car.transform.localToWorldMatrix, all);
                int near = batcher.QueuedLamps;
                batcher.Clear();
                foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.enabled = false;   // far LOD / batch renderer: the car's own renderers are off
                batcher.Add(layout, car.transform.localToWorldMatrix, all, new Vector3(0f, 2f, 130f), TrafficLamps.FarPull);
                Assert.AreEqual(12, near);
                Assert.AreEqual(12, batcher.QueuedLamps);
                Assert.IsEmpty(car.GetComponentsInChildren<Light>(true), "traffic cars carry no Light components");
            }
            finally { Object.DestroyImmediate(host); Object.DestroyImmediate(car); }
        }

        [Test]
        public void TheLensEmissionShaderVariantIsKeptInBuilds()
        {
            var cat = CarLightCatalog.Load();
            Assert.IsNotNull(cat.lampMaterial);
            Assert.IsNotNull(cat.lensVariantKeeper);
            Assert.IsTrue(cat.lensVariantKeeper.IsKeywordEnabled("_EMISSION"));
        }
    }
}
