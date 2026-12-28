using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Levels;
using RealDrive.Passengers;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_63: the taxi box on the road, its pin, the sign, the HUD texts and the progress ring (approved pictures: Documentation/Art63).</summary>
    public class Prompt63Tests
    {
        readonly List<Object> _made = new List<Object>(); MoodSettings _s;
        static readonly Vector3 Far = new Vector3(5000f, 0f, 5000f);   // away from anything another test may have left in the scene

        [SetUp] public void SetUp() { _s = MoodSettings.Load(); }
        [TearDown] public void TearDown() { foreach (var o in _made) if (o != null) Object.DestroyImmediate(o); _made.Clear(); }

        GameObject Block(string name, Vector3 centre, Vector3 size, float pitch = 0f, bool body = false)
        {
            var g = new GameObject(name); _made.Add(g); g.transform.SetPositionAndRotation(centre, Quaternion.Euler(pitch, 0f, 0f)); g.AddComponent<BoxCollider>().size = size; if (body) g.AddComponent<Rigidbody>().isKinematic = true; Physics.SyncTransforms(); return g;
        }

        LevelDefinition Def(int trips)
        {
            var d = ScriptableObject.CreateInstance<LevelDefinition>(); _made.Add(d); d.trips = new TripDefinition[trips];
            for (int i = 0; i < trips; i++) d.trips[i] = new TripDefinition { pickup = Far + new Vector3(i * 300f, 0f, 0f), drop = Far + new Vector3(i * 300f, 0f, 300f), timeLimit = 400f, routeLength = 300f, destinationName = "Recycling Point" };
            return d;
        }
        static JobContext At(Vector3 p, float speed = 0f) => new JobContext { position = p, speedKmh = speed };

        MissionWorldMarker Marker(GameplayHud hud = null) { var m = MissionWorldMarker.Create(null, hud); _made.Add(m.gameObject); return m; }
        static TaxiTarget Target(Vector3 at, bool pickup, float heading = 0f, float width = 3.5f) => new TaxiTarget { position = at, heading = heading, width = width, pickup = pickup, sign = pickup ? "" : "RECYCLING POINT", footpath = at + new Vector3(4f, 0f, 0f) };

        Camera Cam(float aspect)
        {
            foreach (var other in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (other.CompareTag("MainCamera")) { other.aspect = aspect; other.fieldOfView = 60f; return other; }
            var g = new GameObject("TestCam") { tag = "MainCamera" }; _made.Add(g); var c = g.AddComponent<Camera>(); c.aspect = aspect; c.fieldOfView = 60f; return c;
        }

        GameplayHud Hud(float w, float h)
        {
            float scale = Mathf.Sqrt(w / 1920f * (h / 1080f)); var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); host.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace; var rt = (RectTransform)host.transform; rt.sizeDelta = new Vector2(w / scale, h / scale);
            var hud = GameplayHudFactory.Build(Resources.Load<UITheme>("UITheme"), rt, false); hud.safe.anchorMin = Vector2.zero; hud.safe.anchorMax = Vector2.one; hud.safe.offsetMin = hud.safe.offsetMax = Vector2.zero; hud.fit.Apply(); hud.SetMissionMode(true); return hud;
        }

        // ------------------------------------------------------------------ the box

        [Test] public void Box_IsAsWideAsACarLane_NeverWider_AndNineMetresLong()
        {
            Assert.AreEqual(9f, TaxiBox.Length); Assert.AreEqual(3.8f, TaxiBox.FullWidth); var net = MegaNet();
            for (int i = 0; i < net.segments.Count; i++)
            {
                float w = net.WidthOf(i), box = TaxiBox.WidthFor(net, i), lane = w >= RoadNetworkData.TwoLaneWidth ? w * 0.25f : w * 0.5f;
                Assert.LessOrEqual(box, 3.8f + 1e-4f); Assert.LessOrEqual(box, Mathf.Max(lane, TaxiBox.MinWidth) + 1e-3f, "segment " + i); Assert.LessOrEqual(box * 0.5f + net.LaneOffsetOf(i), w * 0.5f + 0.05f, "over the kerb, segment " + i);
            }
            Assert.AreEqual(3.8f, TaxiBox.WidthFor(null, -1));
        }

        static RoadNetworkData MegaNet() => AssetDatabase.FindAssets("t:RoadNetworkData").Select(g => AssetDatabase.LoadAssetAtPath<RoadNetworkData>(AssetDatabase.GUIDToAssetPath(g))).First(n => n.IsTraced);
        static IEnumerable<LevelDefinition> MegaLevels() => AssetDatabase.FindAssets("t:LevelDefinition", new[] { "Assets/_Project/Data/LevelsMegaCity" }).Select(g => AssetDatabase.LoadAssetAtPath<LevelDefinition>(AssetDatabase.GUIDToAssetPath(g)));

        [Test] public void EveryTargetOfThe20Levels_HasALane_AndTheBoxPointsAlongIt()
        {
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(RealDrive.EditorTools.MegaCityRoads.GraphPath); g.Prepare(); int levels = 0;
            foreach (var d in MegaLevels()) { levels++; foreach (var t in d.trips) { Assert.IsTrue(TaxiBox.Lane(g, t.pickup, out float a, out int seg), d.levelId); Assert.GreaterOrEqual(seg, 0); Assert.Less(Mathf.Abs(Mathf.DeltaAngle(a, t.pickupHeading)), 6f, d.levelId + " pick-up"); Assert.IsTrue(TaxiBox.Lane(g, t.drop, out _, out seg), d.levelId); Assert.GreaterOrEqual(seg, 0); } }
            Assert.AreEqual(20, levels);
        }

        [Test] public void Box_LiesOnFlatRoad_OnASlope_OnABridge_AndUnderIt()
        {
            Block("Road", Far + new Vector3(0, -0.5f, 0), new Vector3(200, 1, 200)); Block("Deck", Far + new Vector3(0, 6f, 0), new Vector3(20, 0.4f, 60)); var m = Marker();
            m.Show(Target(Far, true)); Assert.AreEqual(0f, m.Centre.y, 0.02f, "under the bridge the box stays on the lower road"); for (int i = 0; i < 3; i++) { Assert.AreEqual(0f, m.GroundLeft[i], 0.02f); Assert.AreEqual(0f, m.GroundRight[i], 0.02f); }
            m.Hide(); m.Show(Target(Far + new Vector3(0, 6.2f, 0), true)); Assert.AreEqual(6.2f, m.Centre.y, 0.02f, "on the bridge");
            var slope = Far + new Vector3(500, 0, 0); Block("Slope", slope, new Vector3(20, 0.02f, 60), -10f); m.Show(Target(slope, false)); float rise = Mathf.Tan(10f * Mathf.Deg2Rad) * 4.5f;
            Assert.AreEqual(-rise, m.GroundLeft.x, 0.06f, "back"); Assert.AreEqual(rise, m.GroundLeft.z, 0.06f, "front"); Assert.AreEqual(rise, m.GroundRight.z, 0.06f); Assert.AreEqual(0f, m.GroundRight.y, 0.06f);
        }

        [Test] public void Box_IgnoresACarStandingInIt()
        {
            Block("Road", Far + new Vector3(0, -0.5f, 0), new Vector3(200, 1, 200)); Block("Car", Far + new Vector3(0, 0.6f, 0), new Vector3(2, 1.2f, 4.4f), 0f, true); var m = Marker(); m.Show(Target(Far, true)); Assert.AreEqual(0f, m.Centre.y, 0.02f); Assert.AreEqual(0f, m.GroundLeft.y, 0.02f);
        }

        [Test] public void Marker_IsOneMeshAndOneMaterial_WithoutColliders_AndIsReused()
        {
            var m = Marker(); m.Show(Target(Far, true, 30f)); var r = m.transform.Find("TaxiBox").GetComponent<MeshRenderer>(); Assert.AreSame(TaxiMarkerArt.Material, r.sharedMaterial); Assert.AreSame(TaxiMarkerArt.Mesh, r.GetComponent<MeshFilter>().sharedMesh); Assert.AreEqual(30f, m.Heading); Assert.AreEqual(30f, r.transform.eulerAngles.y, 0.01f); Assert.AreEqual(new Vector2(3.5f, 9f), m.Size);
            int parts = m.GetComponentsInChildren<Transform>(true).Length; m.Show(Target(Far + Vector3.forward * 50f, false)); Assert.AreEqual(parts, m.GetComponentsInChildren<Transform>(true).Length, "nothing new for the next target"); Assert.IsTrue(m.SignVisible); Assert.AreSame(TaxiMarkerArt.Material, m.Sign.GetComponentInChildren<MeshRenderer>().sharedMaterial);
            Assert.IsEmpty(m.GetComponentsInChildren<Collider>(true)); Assert.IsEmpty(m.GetComponentsInChildren<Light>(true)); Assert.Less(TaxiMarkerArt.Mesh.triangles.Length / 3, 100);
        }

        [Test] public void Marker_AndRing_AllocateNothingPerFrame()
        {
            Cam(16f / 9f); var hud = Hud(1920, 1080); var m = Marker(hud); m.Show(Target(Far, false)); hud.SetTarget(true, Far, 20f, false, Far); void Frame() { m.SetState(Far + Vector3.back * 20f, false, 0.5f); m.Refresh(0.02f); hud.SetZone(true, Time.realtimeSinceStartup % 1f, true, false); }
            for (int i = 0; i < 5; i++) Frame(); Assert.That(() => Frame(), Is.Not.AllocatingGCMemory());
        }

        // ------------------------------------------------------------------ when it is shown

        [Test] public void Zone_IsThereOnTheWay_WhileBoarding_AndOnTheRide_NotAfterTheEnd_AndTheArrowRulesAreTheOldOnes()
        {
            var d = Def(1); var j = new TaxiJob(d, _s); Assert.IsTrue(j.TryGetZone(out var at, out bool pick) && pick); Assert.AreEqual(d.trips[0].pickup, at); Assert.IsTrue(j.TryGetTarget(out _, out _));
            for (int i = 0; i < 12; i++) j.Tick(0.1f, At(d.trips[0].pickup), false, i * 0.1f); Assert.AreEqual(JobPhase.Boarding, j.Phase);
            Assert.IsTrue(j.TryGetZone(out at, out pick) && pick, "the box stays while the passenger gets in"); Assert.AreEqual(d.trips[0].pickup, at); Assert.IsFalse(j.TryGetTarget(out _, out _), "arrow and route: as before");
            for (int i = 0; i < 30; i++) j.Tick(0.1f, At(d.trips[0].pickup), false, 2f + i * 0.1f); Assert.AreEqual(JobPhase.Riding, j.Phase); Assert.IsTrue(j.TryGetZone(out at, out pick) && !pick); Assert.AreEqual(d.trips[0].drop, at);
            for (int i = 0; i < 12; i++) j.Tick(0.1f, At(d.trips[0].drop), false, 6f + i * 0.1f); Assert.IsTrue(j.Ended); Assert.IsFalse(j.TryGetZone(out _, out _));
            var m = Marker(); m.Show(Target(at, false)); Assert.IsTrue(m.Active); m.Hide(); Assert.IsFalse(m.Active || m.PinVisible || m.SignVisible || m.SpotVisible); Assert.IsFalse(m.transform.Find("TaxiBox").GetComponent<MeshRenderer>().enabled);
        }

        [Test] public void PassengerCircle_GoesOutWhenThePassengerWalks_AndTheDropOffHasItsSign()
        {
            var m = Marker(); m.Show(Target(Far, true)); Assert.IsFalse(m.SpotVisible); m.SetPassenger(true, Far + Vector3.right * 4f); Assert.IsTrue(m.SpotVisible); Assert.IsFalse(m.SignVisible); m.SetPassenger(false, Vector3.zero); Assert.IsFalse(m.SpotVisible);
            m.Show(Target(Far, false)); m.Refresh(0f); Assert.IsTrue(m.SignVisible && m.SpotVisible); Assert.AreEqual("RECYCLING POINT", m.Sign.Title.text); Assert.AreEqual("DROP OFF HERE", m.Sign.Line.text);
        }

        [Test] public void ZoneEntered_FlashesOnce()
        {
            var m = Marker(); m.Show(Target(Far, true)); Assert.AreEqual(0f, m.FlashNow); m.Flash(); Assert.AreEqual(1f, m.FlashNow); for (int i = 0; i < 30; i++) m.Refresh(0.02f); Assert.AreEqual(0f, m.FlashNow);
        }

        // ------------------------------------------------------------------ the pin

        [Test] public void Pin_NeverReachesBannerArrowOrDistancePlate_At16x9_20x9_4x3_AndFadesInTheBox()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f), (1440f, 1080f) })
            {
                var cam = Cam(w / h); var hud = Hud(w, h); hud.SetTarget(true, Far, 100f, true, Far); float limit = hud.PinLimit01(); Assert.That(limit, Is.InRange(0.70f, 0.82f), $"{w}x{h}"); var m = Marker(hud); m.Show(Target(Far, true)); int seen = 0;
                foreach (float pitch in new[] { 4f, 8f, 14f, -4f }) for (float d = 9f; d <= 170f; d += 1.5f)
                    {
                        cam.transform.SetPositionAndRotation(Far + new Vector3(0.5f, 2.7f, -d - 7.5f), Quaternion.Euler(pitch, 0f, 0f)); m.SetState(Far + Vector3.back * d, false, 0f); for (int i = 0; i < 40; i++) m.Refresh(0.05f); if (!m.PinVisible) continue; seen++;
                        Assert.Less(m.PinOnScreen.y, limit, $"{w}x{h}, {d} m, pitch {pitch}"); Assert.GreaterOrEqual(m.PinOnScreen.y - m.PinOnScreen.x, TaxiBox.PinSmallest - 1e-4f);
                    }
                Assert.Greater(seen, 200); cam.transform.SetPositionAndRotation(Far + new Vector3(0, 2.7f, -157.5f), Quaternion.Euler(6f, 0f, 0f)); m.SetState(Far + Vector3.back * 150f, false, 0f); for (int i = 0; i < 40; i++) m.Refresh(0.05f); Assert.Greater(TaxiMarkerArt.Visible.x, 0.99f, "box at 150 m"); Assert.Greater(TaxiMarkerArt.Visible.y, 0.99f, "pin at 150 m");
                cam.transform.SetPositionAndRotation(Far + new Vector3(0, 2.7f, -7.5f), Quaternion.Euler(12f, 0f, 0f)); m.SetState(Far, false, 0f); for (int i = 0; i < 40; i++) m.Refresh(0.05f); Assert.IsFalse(m.PinVisible, "gone when the car stands in the box"); Assert.Greater(TaxiMarkerArt.Visible.x, 0.99f, "the box stays");
                foreach (var part in new RectTransform[] { hud.routeArrow.rectTransform, (RectTransform)hud.bannerObject.transform }) { var v = new Vector3[4]; part.GetWorldCorners(v); var p = new Vector3[4]; hud.distanceBorder.rectTransform.GetWorldCorners(p); Assert.GreaterOrEqual(v[0].y, p[1].y - 1f, "the distance plate is the lowest of the three"); }
            }
        }

        [Test] public void Pin_IsNeverMissing_OnARisingRoad_AndTheFarSignIsOffBehindThePlate()
        {
            Assert.IsTrue(TaxiBox.PinFit(0.745f, 0.78f, 0.08f, 0.76f, out float bottom, out float height)); Assert.AreEqual(TaxiBox.PinSmallest, height, 1e-5f); Assert.Less(bottom + height, 0.76f);
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f), (1440f, 1080f) })
            {
                var cam = Cam(w / h); var hud = Hud(w, h); hud.SetTarget(true, Far, 100f, false, Far); float limit = hud.PinLimit01(); var m = Marker(hud); m.Show(Target(Far + Vector3.up * 6f, false));
                for (float d = 30f; d <= 150f; d += 5f)
                {
                    cam.transform.SetPositionAndRotation(Far + new Vector3(0f, 2.7f, -d - 7.5f), Quaternion.Euler(10f, 0f, 0f)); m.SetState(Far + Vector3.back * d, false, 0f); for (int i = 0; i < 40; i++) m.Refresh(0.05f); Assert.IsTrue(m.PinVisible, $"{w}x{h} at {d} m"); Assert.Less(m.PinOnScreen.y, limit, $"{w}x{h} at {d} m");
                    if (d >= 85f) Assert.AreEqual(0f, m.Sign.Title.alpha, 0.01f, "sign at " + d);
                }
            }
        }

        [Test] public void Glow_IsWeakerAtNight()
        {
            Cam(16f / 9f); var m = Marker(); m.Show(Target(Far, true)); m.SetState(Far, false, 0f); m.Refresh(0.1f); float day = TaxiMarkerArt.Visible.w; m.SetState(Far, false, 1f); m.Refresh(0.1f); Assert.AreEqual(1f, day); Assert.Less(TaxiMarkerArt.Visible.w, 0.6f);
        }

        // ------------------------------------------------------------------ card and sign

        [Test] public void Plates_FitEveryNameAndPlace_AndAreNeverLargerThanInTheApprovedPictures()
        {
            var g = new GameObject("Plate"); _made.Add(g); var plate = WorldPlate.Build(g, Resources.Load<UITheme>("UITheme").font); var names = PassengerNames.Male.Concat(PassengerNames.Female).Select(n => n.ToUpperInvariant()).ToArray(); var places = MegaLevels().SelectMany(d => d.trips).Select(t => t.destinationName).Append("INTERNATIONAL CONVENTION CENTRE").Distinct().ToArray();
            foreach (var (text, flag) in names.Select(n => (n, false)).Concat(places.Select(n => (n, true))))
            {
                plate.Set(text, flag ? "DROP OFF HERE" : "WAITING FOR TAXI", flag); Assert.LessOrEqual(plate.Width, WorldPlate.MaxWidth); float room = plate.Width - WorldPlate.TextLeft - 0.1f; Assert.LessOrEqual(plate.Title.GetPreferredValues(plate.Title.text).x, room, text); Assert.LessOrEqual(plate.Line.GetPreferredValues(plate.Line.text).x, room, text); Assert.AreEqual("RussoOne SDF", plate.Title.font.name);
            }
            foreach (float aspect in new[] { 16f / 9f, 20f / 9f, 4f / 3f }) for (float d = 3f; d < 80f; d += 1f) Assert.LessOrEqual(WorldPlate.HeightAt(d, 60f, aspect) / (2f * d * Mathf.Tan(30f * Mathf.Deg2Rad)), 70f / 1080f + 1e-4f);
        }

        // ------------------------------------------------------------------ HUD

        [Test] public void Banner_TextsForEveryPhase_FitInTheBanner()
        {
            Assert.AreEqual("PICK UP: GRACE", TaxiJob.Banner(JobPhase.ToPickup, "Grace", "x")); Assert.AreEqual("GRACE IS GETTING IN", TaxiJob.Banner(JobPhase.Boarding, "Grace", "x")); Assert.AreEqual("DROP TO: RECYCLING POINT", TaxiJob.Banner(JobPhase.Riding, "Grace", "Recycling Point"));
            Assert.AreEqual("PICK UP THE PASSENGER", TaxiJob.Banner(JobPhase.ToPickup, "", "")); Assert.AreEqual("DRIVE TO THE DROP-OFF", TaxiJob.Banner(JobPhase.Riding, "", "")); var hud = Hud(1920, 1080);
            foreach (var t in new[] { TaxiJob.Banner(JobPhase.ToPickup, "Tom", ""), TaxiJob.Banner(JobPhase.Boarding, "Carlos", ""), TaxiJob.Banner(JobPhase.Riding, "", "ELECTRONICS MARKET"), TaxiJob.Banner(JobPhase.Riding, "", "INTERNATIONAL CONVENTION CENTRE") })
            {
                hud.SetTimer(80f); hud.SetObjective(t); Assert.AreEqual(t, System.Text.RegularExpressions.Regex.Replace(hud.missionText.text, "</?color[^>]*>", "")); hud.missionText.ForceMeshUpdate(); Assert.LessOrEqual(hud.missionText.renderedWidth, hud.missionText.rectTransform.rect.width + 1f, t); Assert.AreEqual(1, hud.missionText.textInfo.lineCount);
            }
            hud.SetTimer(5f); Assert.AreEqual("HURRY, TIME IS RUNNING OUT", hud.missionText.text, "the old warning stays");
        }

        [Test] public void Ring_FollowsTheBoarding_StopsWhenPaused_AndTakesThePlaceOfTheArrow()
        {
            var hud = Hud(1920, 1080); var d = Def(1); var j = new TaxiJob(d, _s); var at = d.trips[0].pickup; float t = 0f; void Step(Vector3 p, float speed) { t += 0.1f; j.Tick(0.1f, At(p, speed), false, t); bool boarding = j.Phase == JobPhase.Boarding; bool has = j.TryGetTarget(out var target, out bool pick); hud.SetTarget(has, target, 10f, pick, target); hud.SetZone(boarding || j.DropProgress > 0.04f, boarding ? j.BoardProgress : j.DropProgress, boarding, boarding && j.BoardingPaused); }
            Step(at + Vector3.back * 40f, 30f); Assert.IsFalse(hud.zoneObject.activeSelf); Assert.IsTrue(hud.routeObject.activeSelf); Assert.AreEqual(GameplayHud.ZoneYellow, hud.distanceBorder.color); while (j.Phase == JobPhase.ToPickup) Step(at, 0f);
            for (int i = 0; i < 12; i++) { Step(at, 0f); Assert.AreEqual(j.BoardProgress, hud.zoneRing.fillAmount, 0.003f); } Assert.IsTrue(hud.zoneObject.activeSelf && hud.zoneText.gameObject.activeSelf); Assert.IsFalse(hud.routeObject.activeSelf || hud.distanceText.gameObject.activeSelf); Assert.AreEqual("STAY IN THE ZONE", hud.zoneText.text); Assert.AreEqual(GameplayHud.ZoneYellow, hud.zoneRing.color); StringAssert.Contains("person", hud.zoneIcon.sprite.name);
            float before = hud.zoneRing.fillAmount; for (int i = 0; i < 8; i++) Step(at, 20f); Assert.AreEqual(before, hud.zoneRing.fillAmount, 1e-4f, "stands still"); Assert.AreEqual("COME BACK TO THE ZONE", hud.zoneText.text); Assert.AreEqual(GameplayHud.ZoneRed, hud.zoneText.color); Step(at, 0f); Assert.AreEqual("STAY IN THE ZONE", hud.zoneText.text); Assert.AreEqual(Color.white, hud.zoneText.color);
            while (j.Phase == JobPhase.Boarding) Step(at, 0f); Assert.IsFalse(hud.zoneObject.activeSelf); Assert.IsTrue(hud.routeObject.activeSelf); Assert.AreEqual(GameplayHud.ZoneGreen, hud.distanceBorder.color);
            for (int i = 0; i < 6; i++) Step(d.trips[0].drop, 0f); Assert.IsTrue(hud.zoneObject.activeSelf); Assert.AreEqual(j.StopHeld / _s.stopSeconds, hud.zoneRing.fillAmount, 0.003f); Assert.AreEqual(GameplayHud.ZoneGreen, hud.zoneRing.color); StringAssert.Contains("flag", hud.zoneIcon.sprite.name);
            hud.SetMissionMode(false); Assert.IsFalse(hud.zoneObject.activeSelf || hud.zoneText.gameObject.activeSelf);
        }

        [Test] public void Ring_AndItsPlate_AreClearOfTheOtherHudParts_OnEveryShape()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2400f, 1080f), (1440f, 1080f) })
            {
                var hud = Hud(w, h); hud.SetZone(true, 0.5f, true, false); Rect World(Component c) { var v = new Vector3[4]; ((RectTransform)c.transform).GetWorldCorners(v); return Rect.MinMaxRect(v[0].x, v[0].y, v[2].x, v[2].y); }
                foreach (var a in new Component[] { hud.zoneRing, hud.zoneBorder }) foreach (var b in new Component[] { hud.bannerObject.transform, hud.passengerObject.transform, hud.minimap, hud.timerObject.transform, hud.speedArc }) Assert.IsFalse(World(a).Overlaps(World(b)), $"{a.name} and {b.name} at {w}x{h}"); Assert.IsFalse(World(hud.zoneRing).Overlaps(World(hud.zoneBorder)));
            }
        }

        // ------------------------------------------------------------------ rules

        [Test] public void StopRules_AreUnchanged_StoppingCloseStillCounts()
        {
            Assert.AreEqual(8f, _s.stopZoneRadius); Assert.AreEqual(3f, _s.stopSpeedKmh); Assert.AreEqual(1f, _s.stopSeconds); Assert.AreEqual(2.5f, _s.boardingSeconds); var d = Def(1); var at = d.trips[0].pickup;
            JobPhase After(Vector3 p, float speed) { var j = new TaxiJob(d, _s); for (int i = 0; i < 12; i++) j.Tick(0.1f, At(p, speed), false, i * 0.1f); return j.Phase; }
            Assert.AreEqual(JobPhase.Boarding, After(at + new Vector3(7.9f, 0f, 0f), 2.9f), "outside the box, inside the 8 m"); Assert.AreEqual(JobPhase.ToPickup, After(at + new Vector3(8.1f, 0f, 0f), 0f)); Assert.AreEqual(JobPhase.ToPickup, After(at, 3.1f));
        }
    }
}