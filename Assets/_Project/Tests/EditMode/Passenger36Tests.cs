using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Passengers;
using RealDrive.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_36: passenger characters (deterministic pick, sidewalk spawn, state machine, boarding pause, cleanup, controller, credits, seat fit).</summary>
    public class Passenger36Tests
    {
        const int Seed = 7;
        static RoadNetworkData _net; static MapLayout _layout;
        static RoadNetworkData Net() => _net != null ? _net : (_net = RoadNetworkFactory.CreateDefault(Seed));
        static MapLayout Layout()
        {
            if (_layout != null) return _layout;
            var net = Net(); var cfg = ScriptableObject.CreateInstance<MapSettings>();
            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            return _layout = MapLayoutGenerator.Generate(net, cfg, RoadGeometryBuilder.Build(net, cfg, geo), Seed);
        }

        readonly List<Object> _made = new List<Object>();
        MoodSettings _s;

        [SetUp] public void SetUp() { _s = ScriptableObject.CreateInstance<MoodSettings>(); _made.Add(_s); }
        [TearDown] public void TearDown() { foreach (var o in _made) if (o != null) Object.DestroyImmediate(o); _made.Clear(); }

        LevelDefinition Def(int trips)
        {
            var d = ScriptableObject.CreateInstance<LevelDefinition>(); _made.Add(d);
            d.trips = new TripDefinition[trips];
            for (int i = 0; i < trips; i++)
                d.trips[i] = new TripDefinition { pickup = new Vector3(1000f + i * 300f, 0f, 1000f), drop = new Vector3(1000f + i * 300f, 0f, 1300f), pickupHeading = 0f, timeLimit = 400f, routeLength = 300f };
            return d;
        }
        static JobContext At(Vector3 p, float speed = 0f) => new JobContext { position = p, speedKmh = speed };

        // ------------------------------------------------------------------ who waits

        [Test]
        public void SameLevelSamePassenger_DifferentLevelsDifferentPeople()
        {
            for (int l = 1; l <= 12; l++) for (int t = 0; t < 3; t++) Assert.AreEqual(PassengerNames.Slot(l, t), PassengerNames.Slot(l, t), "deterministic");
            var first = new HashSet<int>(); for (int l = 1; l <= 12; l++) first.Add(PassengerNames.Slot(l, 0));
            Assert.AreEqual(12, first.Count, "the first passenger of levels 1-12 is a different person each time");
            for (int l = 1; l <= 12; l++) { var s = new HashSet<int> { PassengerNames.Slot(l, 0), PassengerNames.Slot(l, 1), PassengerNames.Slot(l, 2) }; Assert.AreEqual(3, s.Count, "three passengers of one level differ (level " + l + ")"); }
            Assert.IsTrue(Enumerable.Range(0, 20).Any(PassengerNames.IsFemale) && Enumerable.Range(0, 20).Any(s => !PassengerNames.IsFemale(s)), "both genders");
        }

        [Test]
        public void EveryPassengerSlot_HasAPrefab_AName_AndAValidHumanoidSetup()
        {
            for (int slot = 0; slot < PassengerNames.Slots; slot++)
            {
                var prefab = Resources.Load<GameObject>("Passengers/" + PassengerNames.PrefabName(slot));
                Assert.IsNotNull(prefab, "prefab for slot " + slot);
                Assert.IsNotNull(prefab.GetComponent<PassengerActor>());
                var anim = prefab.GetComponentInChildren<Animator>();
                Assert.IsNotNull(anim.avatar); Assert.IsTrue(anim.avatar.isValid && anim.avatar.isHuman, "humanoid avatar " + slot);
                Assert.IsNotNull(anim.runtimeAnimatorController); Assert.IsFalse(anim.applyRootMotion);
                Assert.AreEqual(AnimatorCullingMode.CullCompletely, anim.cullingMode);
                var smr = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true); Assert.AreEqual(1, smr.Length, "one skinned mesh");
                Assert.LessOrEqual(smr[0].sharedMesh.triangles.Length / 3, 20000, "Lite model triangles");
                var text = prefab.GetComponentInChildren<TMPro.TextMeshPro>(true); Assert.IsNotNull(text); Assert.IsNotNull(text.font, "name tag font");
                StringAssert.Contains(PassengerNames.Name(slot).ToUpperInvariant(), text.text.ToUpperInvariant());
            }
            foreach (var n in PassengerNames.Male.Concat(PassengerNames.Female)) Assert.IsTrue(n.Length >= 3 && n.Length <= 8 && char.IsUpper(n[0]), n);
        }

        [Test]
        public void SpawnPoint_IsOnTheSidewalk_OffTheRoad_OnLand_AndOutsideEveryBuilding()
        {
            var l = Layout(); var net = Net();
            Assert.AreEqual(17, l.pickups.Count);
            foreach (var d in l.pickups)
            {
                float kerb = PassengerGeometry.KerbOffset(net, d.segment);
                var p = PassengerGeometry.SidewalkPoint(d.drop, d.heading, kerb);
                var kind = net.segments[d.segment].kind; float half = net.HalfWidth(kind);
                float dist = PassengerGeometry.DistanceFromCentre(net, d.segment, p);
                Assert.Greater(dist, half + 0.5f, d.id + ": off the road surface");
                if (RoadNetworkData.HasSidewalk(kind)) Assert.Less(dist, half + net.sidewalkWidth, d.id + ": on the sidewalk, not beyond it");
                Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(p.x, p.z), 0f), d.id + " stands in water");
                foreach (var b in l.buildings)
                {
                    var rel = new Vector2(p.x, p.z) - b.center; float r = b.yaw * Mathf.Deg2Rad;
                    var fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)); var right = new Vector2(fwd.y, -fwd.x);
                    Assert.IsFalse(Mathf.Abs(Vector2.Dot(rel, right)) < b.size.x * 0.5f && Mathf.Abs(Vector2.Dot(rel, fwd)) < b.size.y * 0.5f, d.id + " spawns inside a building at " + b.center);
                }
            }
        }

        // ------------------------------------------------------------------ state machine

        [Test]
        public void Flow_RunsWaitingBoardingRidingExitingDone_InOrder()
        {
            var f = new PassengerFlow(); Assert.AreEqual(PassengerState.Waiting, f.State);
            f.Step(0.1f, JobPhase.ToPickup, false, false); Assert.AreEqual(PassengerState.Waiting, f.State);
            f.Step(0.1f, JobPhase.Boarding, false, false); Assert.AreEqual(PassengerState.Boarding, f.State);
            f.Step(0.1f, JobPhase.Boarding, false, false); Assert.AreEqual(PassengerState.Boarding, f.State);
            f.Step(0.1f, JobPhase.Riding, false, false); Assert.AreEqual(PassengerState.Riding, f.State);
            f.Step(0.1f, JobPhase.Riding, true, false); Assert.AreEqual(PassengerState.Exiting, f.State);
            f.Step(0.1f, JobPhase.ToPickup, false, true); Assert.AreEqual(PassengerState.Done, f.State);
            f.Step(0.1f, JobPhase.Boarding, false, false); Assert.AreEqual(PassengerState.Done, f.State, "done stays done");
        }

        [Test]
        public void Flow_ExitNeverBlocksTheResult_TimesOutAfterSixSeconds()
        {
            var f = new PassengerFlow(); f.Step(0, JobPhase.Riding, false, false); f.Step(0, JobPhase.Riding, true, false);
            for (int i = 0; i < 59; i++) f.Step(0.1f, JobPhase.Finished, false, false);
            Assert.AreEqual(PassengerState.Exiting, f.State, "5.9 s: still walking");
            f.Step(0.2f, JobPhase.Finished, false, false);
            Assert.AreEqual(PassengerState.Done, f.State); Assert.IsTrue(f.TimedOut);
            Assert.AreEqual(6f, PassengerFlow.ExitTimeout);
        }

        [Test]
        public void Flow_LevelFailedInEveryState_EndsDone()
        {
            for (int state = 0; state < 4; state++)
            {
                var f = new PassengerFlow();
                if (state >= 1) f.Step(0, JobPhase.Boarding, false, false);
                if (state >= 2) f.Step(0, JobPhase.Riding, false, false);
                if (state >= 3) f.Step(0, JobPhase.Riding, true, false);
                Assert.AreEqual((PassengerState)state, f.State);
                f.Step(0.1f, JobPhase.Failed, false, false);
                Assert.AreEqual(PassengerState.Done, f.State, "failed while " + (PassengerState)state);
            }
        }

        // ------------------------------------------------------------------ boarding pause

        [Test]
        public void Boarding_Takes2_5Seconds_AndPausesWhenTheCarLeaves()
        {
            Assert.AreEqual(2.5f, _s.boardingSeconds, 0.001f);
            var d = Def(1); var j = new TaxiJob(d, _s); var pickup = d.trips[0].pickup;
            float t = 0f;
            for (; j.Phase == JobPhase.ToPickup && t < 5f; t += 0.1f) j.Tick(0.1f, At(pickup, 0f), false, t);
            Assert.AreEqual(JobPhase.Boarding, j.Phase);
            for (int i = 0; i < 10; i++, t += 0.1f) j.Tick(0.1f, At(pickup, 0f), false, t);          // 1 s stopped
            float p1 = j.BoardProgress; Assert.AreEqual(0.4f, p1, 0.05f);
            for (int i = 0; i < 20; i++, t += 0.1f) j.Tick(0.1f, At(pickup, 30f), false, t);         // driving off in the ring
            Assert.IsTrue(j.BoardingPaused); Assert.AreEqual(p1, j.BoardProgress, 0.001f, "paused while the car moves");
            for (int i = 0; i < 20; i++, t += 0.1f) j.Tick(0.1f, At(pickup + new Vector3(40, 0, 0), 0f), false, t);   // stopped but outside the ring
            Assert.AreEqual(p1, j.BoardProgress, 0.001f, "paused outside the ring");
            Assert.AreEqual(JobPhase.Boarding, j.Phase);
            for (int i = 0; i < 40 && j.Phase == JobPhase.Boarding; i++, t += 0.1f) j.Tick(0.1f, At(pickup, 0f), false, t);
            Assert.AreEqual(JobPhase.Riding, j.Phase, "continues where it stopped");
            Assert.IsFalse(j.BoardingPaused);
        }

        [Test]
        public void TripJustCompleted_IsSetWhenTheDropoffStopIsReached()
        {
            var d = Def(2); var j = new TaxiJob(d, _s); float t = 0f;
            for (; j.Phase != JobPhase.Riding && t < 20f; t += 0.1f) j.Tick(0.1f, At(d.trips[0].pickup, 0f), false, t);
            Assert.IsFalse(j.TripJustCompleted);
            for (int i = 0; i < 30 && !j.TripJustCompleted; i++, t += 0.1f) j.Tick(0.1f, At(d.trips[0].drop, 0f), false, t);
            Assert.IsTrue(j.TripJustCompleted); Assert.AreEqual(1, j.TripIndex);
        }

        // ------------------------------------------------------------------ the director with real prefabs (no play mode)

        sealed class Rig
        {
            public GameObject car, host; public PassengerDirector dir; public TaxiJob job; public LevelDefinition def; public float t;
        }

        Rig MakeRig(int trips, int level = 1)
        {
            var r = new Rig { def = Def(trips) };
            r.car = new GameObject("TestCar"); _made.Add(r.car);
            r.host = new GameObject("PaxHost"); _made.Add(r.host);
            r.dir = r.host.AddComponent<PassengerDirector>();
            r.job = new TaxiJob(r.def, _s);
            Assert.IsTrue(r.dir.Begin(r.def, level, r.job, null, null), "passenger prefabs exist for level " + level);
            return r;
        }

        static int Actors(GameObject host) { int n = 0; foreach (Transform c in host.transform) if (c.name.StartsWith("Passenger_")) n++; return n; }

        static void Step(Rig r, Vector3 carPos, float speedKmh, float seconds, bool tick = true)
        {
            r.car.transform.position = carPos;
            for (float x = 0; x < seconds; x += 0.1f)
            {
                r.t += 0.1f;
                if (tick) r.job.Tick(0.1f, At(carPos, speedKmh), false, r.t);
                r.dir.Tick(0.1f, r.car.transform);
            }
        }

        [Test]
        public void Director_FullTrip_WaitBoardRideExitDone_AndOnlyOneWaitingActor()
        {
            var r = MakeRig(1); var trip = r.def.trips[0];
            Step(r, trip.pickup - new Vector3(0, 0, 60), 30f, 0.3f);
            Assert.AreEqual(1, r.dir.ActorCount, "one waiting actor"); Assert.AreEqual(PassengerState.Waiting, r.dir.Current.State);
            Step(r, trip.pickup - new Vector3(0, 0, 40), 30f, 1f); Assert.AreEqual(1, r.dir.ActorCount, "still one");
            Assert.AreEqual(1, Actors(r.host));
            Step(r, trip.pickup, 0f, 1.6f);                                   // stop in the ring: stop timer, then boarding
            Assert.AreEqual(JobPhase.Boarding, r.job.Phase); Assert.AreEqual(PassengerState.Boarding, r.dir.Current.State);
            Step(r, trip.pickup, 0f, 3.2f);                                   // boarding done
            Assert.AreEqual(JobPhase.Riding, r.job.Phase); Assert.AreEqual(PassengerState.Riding, r.dir.Current.State); Assert.IsTrue(r.dir.Current.Seated, "seated in the car");
            Assert.AreSame(r.car.transform, r.dir.Current.Model.parent.parent, "parented to the car through the seat marker");
            Step(r, trip.drop, 0f, 1.3f);                                     // drop-off stop
            Assert.IsTrue(r.job.Ended && r.job.Succeeded);
            Assert.IsNull(r.dir.Current); Assert.IsNotNull(r.dir.Leaving); Assert.IsTrue(r.dir.ExitInProgress, "the result waits for the walk-away");
            Assert.IsFalse(r.dir.Leaving.Seated); Assert.AreEqual(PassengerState.Exiting, r.dir.Leaving.State);
            Step(r, trip.drop, 0f, 4.0f, false);                              // 6 m at 2 m/s = 3 s
            Assert.IsFalse(r.dir.HasActor, "removed after walking away"); Assert.AreEqual(0, Actors(r.host));
        }

        [Test]
        public void Director_TwoTrips_AtMostTwoActors_TheLeavingOneAndTheWaitingOne()
        {
            var r = MakeRig(2); var a = r.def.trips[0];
            Step(r, a.pickup, 0f, 5f); Assert.AreEqual(JobPhase.Riding, r.job.Phase);
            Step(r, a.drop, 0f, 1.3f);
            Assert.AreEqual(1, r.job.TripIndex);
            Assert.AreEqual(2, r.dir.ActorCount, "one walking away, the next waiting"); Assert.AreEqual(PassengerState.Waiting, r.dir.Current.State);
            Assert.AreNotEqual(r.dir.Current.Slot, r.dir.Leaving.Slot);
            Step(r, a.drop, 0f, 4f, false);
            Assert.AreEqual(1, r.dir.ActorCount);
        }

        [Test]
        public void Director_LevelFailedWhileWaitingBoardingRiding_RemovesEveryone()
        {
            for (int when = 0; when < 3; when++)
            {
                var r = MakeRig(1); var trip = r.def.trips[0];
                if (when == 0) Step(r, trip.pickup - new Vector3(0, 0, 80), 30f, 0.5f);
                if (when >= 1) { Step(r, trip.pickup, 0f, 1.6f); Assert.AreEqual(JobPhase.Boarding, r.job.Phase); }
                if (when == 2) { Step(r, trip.pickup, 0f, 3.2f); Assert.AreEqual(JobPhase.Riding, r.job.Phase); }
                Assert.IsTrue(r.dir.HasActor);
                r.job.Mood.DropBy(0f);
                // time runs out: a very long wait
                for (int i = 0; i < 5000 && !r.job.Ended; i++) { r.t += 0.1f; r.job.Tick(0.1f, At(trip.pickup + new Vector3(500, 0, 0), 50f), false, r.t); }
                Assert.AreEqual(JobPhase.Failed, r.job.Phase);
                r.dir.Tick(0.1f, r.car.transform);
                Assert.IsFalse(r.dir.HasActor, "cleaned up (state " + when + ")"); Assert.AreEqual(0, Actors(r.host));
            }
        }

        [Test]
        public void Director_FailedWhileLeaving_AndRestart_LeaveNothingBehind()
        {
            var r = MakeRig(2); var a = r.def.trips[0];
            Step(r, a.pickup, 0f, 5f); Step(r, a.drop, 0f, 1.3f);
            Assert.AreEqual(2, r.dir.ActorCount);
            r.dir.Clear();
            Assert.AreEqual(0, r.dir.ActorCount); Assert.AreEqual(0, Actors(r.host), "restart / fail while the first passenger walks away");
            // restart: a fresh job and Begin again
            r.job = new TaxiJob(r.def, _s); Assert.IsTrue(r.dir.Begin(r.def, 1, r.job, null, null));
            Assert.AreEqual(0, r.dir.ActorCount);
            Step(r, a.pickup - new Vector3(0, 0, 50), 30f, 0.3f); Assert.AreEqual(1, r.dir.ActorCount);
            Assert.AreEqual(PassengerState.Waiting, r.dir.Current.State);
            r.dir.Begin(r.def, 1, new TaxiJob(r.def, _s), null, null); Assert.AreEqual(0, Actors(r.host), "Begin clears the old actors");
        }

        [Test]
        public void SamePersonEveryTime_ForTheSameLevel()
        {
            var r1 = MakeRig(1, 5); Step(r1, r1.def.trips[0].pickup - new Vector3(0, 0, 50), 30f, 0.2f); int s1 = r1.dir.Current.Slot; string n1 = r1.dir.Current.PassengerName;
            var r2 = MakeRig(1, 5); Step(r2, r2.def.trips[0].pickup - new Vector3(0, 0, 50), 30f, 0.2f);
            Assert.AreEqual(s1, r2.dir.Current.Slot); Assert.AreEqual(n1, r2.dir.Current.PassengerName);
            var r3 = MakeRig(1, 6); Step(r3, r3.def.trips[0].pickup - new Vector3(0, 0, 50), 30f, 0.2f);
            Assert.AreNotEqual(s1, r3.dir.Current.Slot, "another level, another person");
        }

        [Test]
        public void Levels1To20UseThePassengerFlow()
        {
            Assert.IsFalse(PassengerDirector.UsesPassengers(0)); Assert.IsTrue(PassengerDirector.UsesPassengers(1)); Assert.IsTrue(PassengerDirector.UsesPassengers(12));
            for (int l = 13; l <= 20; l++) Assert.IsTrue(PassengerDirector.UsesPassengers(l), "level " + l);
            Assert.IsFalse(PassengerDirector.UsesPassengers(21));
            var d = Def(1); var j = new TaxiJob(d, _s); var go = new GameObject("h"); _made.Add(go);
            Assert.IsFalse(go.AddComponent<PassengerDirector>().Begin(d, 21, j, null, null));
        }

        [Test]
        public void CostControl_TheMeshIsOnWithin60Metres_OffBeyond_AndTheTagFadesAndHides()
        {
            Assert.AreEqual(60f, PassengerActor.ShowDistance); Assert.AreEqual(30f, PassengerActor.ShadowDistance); Assert.AreEqual(40f, PassengerActor.WaveDistance);
            var main = Camera.main; GameObject camGo;
            if (main != null) camGo = main.gameObject; else { camGo = new GameObject("TestCam"); _made.Add(camGo); camGo.tag = "MainCamera"; camGo.AddComponent<Camera>(); }
            var camHome = camGo.transform.position;
            var r = MakeRig(1); var trip = r.def.trips[0];
            Vector3 stand = PassengerGeometry.SidewalkPoint(trip.pickup, trip.pickupHeading, 4f);
            camGo.transform.position = stand + new Vector3(0, 1.5f, -10f);
            Step(r, trip.pickup - new Vector3(0, 0, 200), 30f, 0.2f);
            var a = r.dir.Current; var tag = a.transform.Find("Tag");
            Assert.IsTrue(a.ModelVisible, "10 m: shown"); Assert.IsTrue(tag.gameObject.activeSelf);
            foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.On, smr.shadowCastingMode, "shadows within 30 m");
            camGo.transform.position = stand + new Vector3(0, 1.5f, -45f); Step(r, trip.pickup - new Vector3(0, 0, 200), 30f, 0.2f);
            Assert.IsTrue(a.ModelVisible, "45 m: still shown");
            foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, smr.shadowCastingMode, "no shadows beyond 30 m");
            Assert.AreEqual(1f, a.GetComponentInChildren<TMPro.TextMeshPro>(true).color.a, 0.01f, "tag fully visible at 45 m");
            camGo.transform.position = stand + new Vector3(0, 1.5f, -52f); Step(r, trip.pickup - new Vector3(0, 0, 200), 30f, 0.2f);
            Assert.Less(a.GetComponentInChildren<TMPro.TextMeshPro>(true).color.a, 0.6f, "tag fading at 52 m");
            camGo.transform.position = stand + new Vector3(0, 1.5f, -90f); Step(r, trip.pickup - new Vector3(0, 0, 200), 30f, 0.2f);
            Assert.IsFalse(a.ModelVisible, "90 m: skinned mesh off"); Assert.IsFalse(tag.gameObject.activeSelf, "tag hidden beyond 60 m");
            foreach (var smr in a.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Assert.IsFalse(smr.enabled);
            camGo.transform.position = camHome;
        }

        // ------------------------------------------------------------------ animator, seat, credits

        [Test]
        public void Controller_HasEveryRequiredStateAndParameter()
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/_Project/Art/Characters/Anim/PassengerAnimator.controller");
            Assert.IsNotNull(c);
            var states = new HashSet<string>(); foreach (var l in c.layers) foreach (var s in l.stateMachine.states) states.Add(s.state.name);
            foreach (var n in new[] { "Idle", "Walk", "Run", "SitIdle", "Wave" }) Assert.IsTrue(states.Contains(n), "state " + n);
            var ps = c.parameters.ToDictionary(p => p.name, p => p.type);
            Assert.AreEqual(AnimatorControllerParameterType.Float, ps["Speed"]); Assert.AreEqual(AnimatorControllerParameterType.Bool, ps["Seated"]); Assert.AreEqual(AnimatorControllerParameterType.Trigger, ps["Wave"]);
            foreach (var l in c.layers) foreach (var s in l.stateMachine.states) if (s.state.name != "None") Assert.IsNotNull(s.state.motion, s.state.name + " has a clip");
            var wave = c.layers.SelectMany(l => l.stateMachine.states).First(s => s.state.name == "Wave").state.motion as AnimationClip;
            Assert.IsTrue(wave.humanMotion, "Wave is a humanoid clip"); Assert.Greater(wave.length, 1.5f);
            var walk = c.layers[0].stateMachine.states.First(s => s.state.name == "Walk").state.motion as AnimationClip; Assert.IsTrue(walk.isLooping && walk.humanMotion);
            var sit = c.layers[0].stateMachine.states.First(s => s.state.name == "SitIdle").state.motion as AnimationClip; Assert.IsTrue(sit.isLooping && sit.humanMotion);
        }

        [Test]
        public void CmuCredit_IsInTheGameCreditsAndTheCreditFiles()
        {
            StringAssert.Contains("CMU Graphics Lab Motion Capture Database", GameCredits.Text); StringAssert.Contains("mocap.cs.cmu.edu", GameCredits.Text); StringAssert.Contains("commercial", GameCredits.Text);
            string doc = File.ReadAllText("Documentation/AssetCredits.md");
            StringAssert.Contains("CMU Graphics Lab Motion Capture Database", doc); StringAssert.Contains("mocap.cs.cmu.edu", doc);
            Assert.IsTrue(File.Exists("Assets/_Project/Art/Characters/Anim/CMU credit.txt")); Assert.IsTrue(File.Exists("Assets/_Project/Art/Characters/Anim/Locomotion.fbx"));
        }

        [Test]
        public void SeatFit_EveryPlayerCar_HeadStaysUnderTheRoof_AndSeatInsideTheBody()
        {
            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/PlayerCars" }).Select(AssetDatabase.GUIDToAssetPath).ToList();
            Assert.GreaterOrEqual(paths.Count, 30);
            foreach (var p in paths)
            {
                var car = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                Assert.IsTrue(CarBounds.Compute(car.transform, out Bounds b), p + " has body meshes");
                foreach (float side in new[] { 1f, -1f })
                {
                    var s = CarSeatFit.Compute(b, side);
                    Assert.GreaterOrEqual(s.fit, CarSeatFit.AbsoluteMinFit - 1e-4f); Assert.LessOrEqual(s.fit, 1f);
                    Assert.LessOrEqual(s.leanDeg, CarSeatFit.MaxLean + 1e-3f);
                    Assert.LessOrEqual(s.HeadTopY, b.max.y + 0.06f, p + ": the head stays under the roof");
                    Assert.GreaterOrEqual(s.seatLocal.y, b.min.y - CarSeatFit.MaxSink - 1e-3f, p + ": the soles are not far below the body");
                    Assert.Less(Mathf.Abs(s.seatLocal.x), b.extents.x, p + ": seat inside the width"); Assert.Less(Mathf.Abs(s.seatLocal.z - b.center.z), b.extents.z * 0.5f, p + ": seat inside the length");
                    Assert.AreEqual(Mathf.Sign(side), Mathf.Sign(s.doorLocal.x)); Assert.Greater(Mathf.Abs(s.doorLocal.x), b.extents.x, "the door point is outside the body");
                }
            }
        }

        [Test]
        public void Doors_EveryPlayerCar_ShutDrawsNothing_Under600Triangles_AndNeverSwingThroughThePassenger()
        {
            const float body = 0.25f;   // the passenger's radius
            foreach (var p in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/PlayerCars" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var car = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                var doors = car.GetComponent<CarDoors>(); Assert.IsNotNull(doors, p);
                foreach (float side in new[] { 1f, -1f })
                {
                    var s = side > 0f ? doors.right : doors.left;
                    Assert.IsFalse(s.pivot.gameObject.activeSelf, p); Assert.IsFalse(s.opening.activeSelf, p);
                    var meshes = s.pivot.GetComponentsInChildren<MeshFilter>(true).Concat(s.opening.GetComponentsInChildren<MeshFilter>(true)).ToList();
                    Assert.AreEqual(3, meshes.Count, p + ": panel, window and trim, opening");
                    Assert.LessOrEqual(meshes.Sum(f => (int)f.sharedMesh.GetIndexCount(0) / 3), 600, p);

                    Vector2 hinge = new Vector2(Mathf.Abs(s.pivot.localPosition.x), s.pivot.localPosition.z);
                    float length = doors.frontZ - doors.rearZ;
                    Vector2 At(Vector3 v) => new Vector2(Mathf.Abs(v.x), v.z);
                    float Gap(float open, Vector2 person)
                    {
                        float a = CarDoors.OpenDeg * Mathf.SmoothStep(0f, 1f, open) * Mathf.Deg2Rad;
                        var end = hinge + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * length;
                        float t = Mathf.Clamp01(Vector2.Dot(person - hinge, end - hinge) / (end - hinge).sqrMagnitude);
                        return Vector2.Distance(person, hinge + (end - hinge) * t);
                    }
                    for (int i = 0; i <= 20; i++)
                    {
                        float k = i / 20f;
                        Assert.GreaterOrEqual(Gap(k, At(doors.Stand(side))), body, p + ": waiting beside the door while it moves");
                        // stepping in / out happens with the door at least 80 % open
                        float open = Mathf.Lerp(PassengerActor.DoorPassable, 1f, k);
                        foreach (var at in new[] { Vector3.Lerp(doors.Stand(side), doors.Inside(side), k), Vector3.Lerp(doors.Stand(side), doors.Clear(side), k) })
                        { Assert.GreaterOrEqual(Gap(PassengerActor.DoorPassable, At(at)), body, p + " path"); Assert.GreaterOrEqual(Gap(1f, At(at)), body, p + " path"); Assert.GreaterOrEqual(Gap(open, At(at)), body, p + " path"); }
                        Assert.GreaterOrEqual(Gap(k, At(doors.Clear(side))), body, p + ": clear of the door while it shuts");
                    }
                }
            }
        }

        [Test]
        public void Geometry_RightIsTheKerbSide_AndForwardFollowsTheHeading()
        {
            AssertV(PassengerGeometry.Forward(0f), 0, 0, 1); AssertV(PassengerGeometry.Right(0f), 1, 0, 0);
            AssertV(PassengerGeometry.Forward(90f), 1, 0, 0); AssertV(PassengerGeometry.Right(90f), 0, 0, -1);
            AssertV(PassengerGeometry.SidewalkPoint(new Vector3(10, 0, 5), 0f, 4f), 14, 0, 5);
        }
        static void AssertV(Vector3 v, float x, float y, float z) { Assert.AreEqual(x, v.x, 1e-4f); Assert.AreEqual(y, v.y, 1e-4f); Assert.AreEqual(z, v.z, 1e-4f); }
    }
}
