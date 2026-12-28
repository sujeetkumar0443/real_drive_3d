using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.Gameplay;
using RealDrive.Navigation;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_64: heads under the roof, sign that fades, map box, digital speedometer.</summary>
    public class Prompt64Tests
    {
        readonly List<Object> _made = new List<Object>();
        [TearDown] public void TearDown() { foreach (var o in _made) if (o != null) Object.DestroyImmediate(o); _made.Clear(); }

        static readonly (float w, float h)[] Shapes = { (1920f, 1080f), (2400f, 1080f), (1440f, 1080f) };
        static readonly ControlScheme[] Schemes = { ControlScheme.Buttons, ControlScheme.Tilt, ControlScheme.Wheel };

        GameplayHud Hud(float w = 1920f, float h = 1080f, float left = 0f, float right = 0f)
        {
            float scale = Mathf.Sqrt(w / 1920f * (h / 1080f)); var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w / scale, h / scale);
            var hud = GameplayHudFactory.Build(AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset"), rt, false); hud.safe.anchorMin = new Vector2(left, 0f); hud.safe.anchorMax = new Vector2(1f - right, 1f); hud.safe.offsetMin = hud.safe.offsetMax = Vector2.zero; hud.fit.Apply(); return hud;
        }
        static Rect World(Component c) { var v = new Vector3[4]; ((RectTransform)c.transform).GetWorldCorners(v); return Rect.MinMaxRect(v[0].x, v[0].y, v[2].x, v[2].y); }
        static bool Overlap(Rect a, Rect b) => Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > 0.1f && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > 0.1f;
        static MapBoxModel City() { var m = AssetDatabase.LoadAssetAtPath<MapBoxModel>("Assets/_Project/Resources/MapBoxModel_MegaCity.asset"); Assert.IsNotNull(m, "run Real Drive > Map > Build map box model"); return m; }
        static RoadNetworkData Net() => AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath);

        // ================================================================ part 0: heads and sign
        [Test] public void Heads_StayUnderTheRoof_InAll33Cars_WithTheTallestManAndWoman()
        {
            var cars = PassengerSeatFitter.Cars(); Assert.AreEqual(33, cars.Length); int man = PassengerSeatFitter.Tallest(false), woman = PassengerSeatFitter.Tallest(true); Assert.AreNotEqual(PassengerNamesFemale(man), PassengerNamesFemale(woman)); var bad = new List<string>();
            foreach (var path in cars)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path)); _made.Add(car); car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); var roof = new PassengerSeatFitter.Roof(car.transform);
                foreach (int slot in new[] { man, woman }) foreach (float side in new[] { -1f, 1f }) { float cm = PassengerSeatFitter.HeadOut(roof, car.transform, slot, side) * 100f; if (cm > 0f) bad.Add($"{car.name} slot {slot} side {side}: {cm:0.0} cm"); }
                Object.DestroyImmediate(car);
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
        static bool PassengerNamesFemale(int slot) => RealDrive.Passengers.PassengerNames.IsFemale(slot);

        [Test] public void PlaceSign_FadesOut_WhenTheCarStandsInTheBox_AndComesBack()
        {
            var m = MissionWorldMarker.Create(null, null); _made.Add(m.gameObject); m.Show(new TaxiTarget { position = Vector3.zero, heading = 0f, width = 4f, pickup = false, sign = "CITY ZOO", footpath = new Vector3(6f, 0f, 0f) });
            m.SetState(new Vector3(0f, 0f, -60f), false, 0f); for (int i = 0; i < 80; i++) m.Refresh(0.02f); Assert.AreEqual(1f, m.SignFade, 0.01f); Assert.IsTrue(m.SignVisible);
            m.SetState(Vector3.zero, true, 0f); m.Refresh(0.05f); Assert.Less(m.SignFade, 1f); Assert.Greater(m.SignFade, 0f, "softly, not at once"); for (int i = 0; i < 40; i++) m.Refresh(0.02f); Assert.AreEqual(0f, m.SignFade, 1e-3f); Assert.IsFalse(m.SignVisible);
            m.SetState(new Vector3(0f, 0f, -60f), false, 0f); for (int i = 0; i < 80; i++) m.Refresh(0.02f); Assert.IsTrue(m.SignVisible); Assert.AreEqual(1f, m.SignFade, 0.01f);
        }

        // ================================================================ part 1: layout
        [Test] public void MapBox_AndSpeedometer_InsideTheSafeArea_WithoutOverlap_OnEveryShape_AndScheme()
        {
            foreach (var (w, h) in Shapes) foreach (var (left, right) in new[] { (0f, 0f), (0.055f, 0f), (0f, 0.055f) })
                {
                    var hud = Hud(w, h, left, right); var safe = World(hud.safe);
                    foreach (var scheme in Schemes)
                    {
                        hud.SetControlScheme(scheme); hud.SetMissionMode(true); hud.SetTarget(true, Vector3.zero, 450f, true, Vector3.zero); var mv = hud.minimap; string at = $"{w}x{h} {scheme} notch {left}/{right}";
                        var mine = new Component[] { mv, mv.plate, mv.compass, hud.speedArc, hud.gearBox, hud.unitText }; foreach (var c in mine) { var r = World(c); Assert.IsTrue(r.xMin >= safe.xMin - 0.1f && r.xMax <= safe.xMax + 0.1f && r.yMin >= safe.yMin - 0.1f && r.yMax <= safe.yMax + 0.1f, c.name + " " + at); }
                        var others = new Component[] { hud.pausePad, hud.bannerObject.transform, hud.passengerObject.transform, hud.timerObject.transform, hud.routeArrow, hud.distanceText, hud.steerLeftPad, hud.steerRightPad, hud.wheelPad, hud.recalibratePad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.brakePad, hud.acceleratorPad, hud.tiltBar, hud.tiltMarker }.Where(c => c.gameObject.activeInHierarchy).ToArray();
                        foreach (var a in mine) foreach (var b in others) Assert.IsFalse(Overlap(World(a), World(b)), $"{a.name} and {b.name} {at}"); foreach (var a in new Component[] { hud.speedArc, hud.gearBox, hud.unitText }) Assert.IsFalse(Overlap(World(a), World(mv)));
                    }
                    Assert.IsFalse(Overlap(World(hud.gearBox), World(hud.unitText))); Assert.IsFalse(Overlap(World(hud.gearBox), World(hud.speedDigits)));
                }
        }

        [Test] public void MapBox_HasTheApprovedRectangles_FrameOverPicture_PlateCentred_CompassOnTheCorner()
        {
            Assert.AreEqual(new Rect(1508, 2, 376, 304), HudLayout.Minimap); Assert.AreEqual(HudLayout.MapPicture.center.x, HudLayout.MapPlate.center.x, 0.5f); Assert.AreEqual(new Rect(604, 938, 92, 92), HudLayout.Recalibrate);
            var hud = Hud(); var mv = hud.minimap; int I(Component c) => c.transform.GetSiblingIndex(); Assert.Less(I(mv.map), I(mv.playerArrow)); Assert.Less(I(mv.playerArrow), I(mv.frame)); Assert.Less(I(mv.frame), I(mv.plate)); Assert.Less(I(mv.plate), I(mv.compass)); Assert.IsInstanceOf<CutRawImage>(mv.map);
            // tilt bar with marker: at least 6 px over the arc
            hud.SetControlScheme(ControlScheme.Tilt); float low = Mathf.Min(World(hud.tiltBar).yMin, Mathf.Min(World(hud.tiltMarker).yMin, World(hud.tiltBar.Find("Middle")).yMin)); Assert.GreaterOrEqual(low - World(hud.speedArc).yMax, 6f - 0.6f); Assert.GreaterOrEqual((HudLayout.SpeedCentre.y - SpeedoMath.Radius - SpeedoMath.Thick * 0.5f) - (HudLayout.TiltBar.center.y + 15f), 6f);
        }

        // ================================================================ view
        [Test] public void DrivingDirection_IsUp_ForEveryHeading_And170MetresAreAhead()
        {
            var car = new Vector3(120f, 0f, -300f);
            for (float yaw = 0f; yaw < 360f; yaw += 15f)
            {
                var f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; var r = Quaternion.Euler(0f, yaw, 0f) * Vector3.right; Assert.IsTrue(MapBoxMath.Project(car, yaw, car, out var p0)); Assert.IsTrue(MapBoxMath.Project(car, yaw, car + f * 50f, out var p1)); Assert.IsTrue(MapBoxMath.Project(car, yaw, car + r * 50f, out var p2));
                Assert.AreEqual(p0.x, p1.x, 0.05f); Assert.Greater(p1.y, p0.y + 15f); Assert.Greater(p2.x, p0.x + 30f); Assert.IsTrue(MapBoxMath.Project(car, yaw, car + f * MapBoxMath.Ahead, out var top)); Assert.AreEqual(MapBoxMath.Height * 0.5f, top.y, 0.5f, "170 m ahead is the upper edge");
            }
        }

        [Test] public void Projection_IsTheOneOfTheCamera()
        {
            var go = new GameObject("c"); _made.Add(go); var cam = go.AddComponent<Camera>(); cam.fieldOfView = MapBoxMath.Fov; cam.aspect = MapBoxMath.Width / MapBoxMath.Height; cam.nearClipPlane = 50f; cam.farClipPlane = 420f; var car = new Vector3(40f, 0f, 77f); float yaw = 33f; var turn = Quaternion.Euler(0f, yaw, 0f);
            go.transform.SetPositionAndRotation(car + turn * new Vector3(0f, MapBoxMath.CameraHeight, -MapBoxMath.CameraBack), turn * Quaternion.Euler(MapBoxMath.Pitch, 0f, 0f));
            foreach (var off in new[] { Vector3.zero, new Vector3(30, 0, 60), new Vector3(-50, 0, 100), new Vector3(20, 8, -30) }) { var v = cam.WorldToViewportPoint(car + off); Assert.IsTrue(MapBoxMath.Project(car, yaw, car + off, out var p)); Assert.AreEqual((v.x - 0.5f) * MapBoxMath.Width, p.x, 0.1f); Assert.AreEqual((v.y - 0.5f) * MapBoxMath.Height, p.y, 0.1f); }
        }

        [Test] public void Pin_LiesOnTheTarget_AndStaysAtTheEdge_InItsDirection_WhenOutside()
        {
            var car = new Vector3(10f, 0f, 20f); var near = MapBoxMath.Pin(car, 0f, car + new Vector3(20f, 0f, 60f), out bool inside); Assert.IsTrue(inside); MapBoxMath.Project(car, 0f, car + new Vector3(20f, 0f, 60f), out var exact); Assert.AreEqual(exact, near);
            MapBoxMath.Project(car, 0f, car, out var self); var plate = new Rect(HudLayout.MapPlate.x - HudLayout.MapPicture.center.x, HudLayout.MapPicture.center.y - HudLayout.MapPlate.yMax, HudLayout.MapPlate.width, HudLayout.MapPlate.height);
            for (float a = 0f; a < 360f; a += 5f) foreach (float d in new[] { 300f, 1500f })
                {
                    var dir = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), 0f, Mathf.Cos(a * Mathf.Deg2Rad)); var p = MapBoxMath.Pin(car, 0f, car + dir * d, out inside); Assert.IsFalse(inside, "angle " + a); Assert.LessOrEqual(Mathf.Abs(p.x), 150.1f); Assert.LessOrEqual(p.y, 72.1f); Assert.GreaterOrEqual(p.y, -86.1f);
                    Assert.IsFalse(p.x > MapBoxMath.CompassX + 0.1f && p.y > MapBoxMath.CompassY + 0.1f, "not under the compass"); Assert.IsFalse(plate.Contains(p)); if (Mathf.Abs(dir.x) > 0.2f) Assert.AreEqual(Mathf.Sign(dir.x), Mathf.Sign(p.x - self.x)); bool edge = Mathf.Abs(p.x) > 149.9f || p.y > 71.9f || p.y < -85.9f || Mathf.Abs(p.x - MapBoxMath.CompassX) < 0.1f || Mathf.Abs(p.y - MapBoxMath.CompassY) < 0.1f; Assert.IsTrue(edge, "angle " + a);
                }
            var view = Hud().minimap; view.SetPin(1, true, car + new Vector3(900f, 0f, 0f)); view.UpdateView(car, 0f); Assert.IsTrue(view.pins[1].gameObject.activeSelf); Assert.AreEqual(150f, view.pins[1].rectTransform.anchoredPosition.x, 0.1f); view.SetPin(1, false, Vector3.zero); Assert.IsFalse(view.pins[1].gameObject.activeSelf);
        }

        [Test] public void Compass_ShowsTheRealNorth()
        {
            var view = Hud().minimap;
            for (float yaw = 0f; yaw < 360f; yaw += 30f)
            {
                view.UpdateView(Vector3.zero, yaw); Vector2 needle = view.compassNeedle.rectTransform.localRotation * Vector3.up; MapBoxMath.Project(Vector3.zero, yaw, Vector3.zero, out var a); MapBoxMath.Project(Vector3.zero, yaw, Vector3.forward * 5f, out var b); var north = (b - a).normalized; Assert.Greater(Vector2.Dot(needle, north), 0.9f, "yaw " + yaw);
                Assert.Less(Vector3.Distance(Quaternion.Euler(0f, 0f, yaw) * Vector3.up, view.compassNeedle.rectTransform.localRotation * Vector3.up), 1e-4f, "yaw " + yaw);
            }
        }

        // ================================================================ plate
        static NavRoute Route(params (float at, TurnType type, float angle)[] turns) { var r = new NavRoute(); for (int i = 0; i <= 100; i++) r.AddPoint(new Vector2(0f, i * 5f)); foreach (var t in turns) r.turns.Add(new TurnInfo { distance = t.at, type = t.type, angle = t.angle }); r.Valid = true; return r; }

        [Test] public void Plate_ShowsRightLeftStraight_AndIsNeverEmpty()
        {
            Assert.AreEqual(MapTurn.Right, MapBoxMath.SymbolOf(TurnType.Right, -90f)); Assert.AreEqual(MapTurn.Right, MapBoxMath.SymbolOf(TurnType.SlightRight, -30f)); Assert.AreEqual(MapTurn.Left, MapBoxMath.SymbolOf(TurnType.Left, 90f)); Assert.AreEqual(MapTurn.Left, MapBoxMath.SymbolOf(TurnType.SlightLeft, 30f)); Assert.AreEqual(MapTurn.Straight, MapBoxMath.SymbolOf(TurnType.Straight, 0f)); Assert.AreEqual(MapTurn.None, MapBoxMath.Guide(null, out _));
            var v = Hud().minimap; v.ShowTurn(MapTurn.Right, 172f); Assert.AreEqual("550 FT", v.turnText.text); Assert.IsTrue(v.turnIcon.gameObject.activeSelf); StringAssert.Contains("turn_right", v.turnIcon.sprite.name); Assert.AreEqual(1f, v.turnIcon.rectTransform.localScale.x); Assert.IsFalse(v.placeText.gameObject.activeSelf);
            v.ShowTurn(MapTurn.Left, 40f); Assert.AreEqual("150 FT", v.turnText.text); StringAssert.Contains("turn_right", v.turnIcon.sprite.name); Assert.AreEqual(-1f, v.turnIcon.rectTransform.localScale.x, "mirrored"); v.ShowTurn(MapTurn.Straight, 1200f); Assert.AreEqual("0.7 MI", v.turnText.text); StringAssert.Contains("straight", v.turnIcon.sprite.name); Assert.AreEqual(1f, v.turnIcon.rectTransform.localScale.x);
            v.ShowPlace("CLOCK TOWER"); Assert.IsFalse(v.turnIcon.gameObject.activeSelf || v.turnText.gameObject.activeSelf); Assert.IsTrue(v.placeText.gameObject.activeSelf); Assert.AreEqual("CLOCK TOWER", v.placeText.text); v.ShowPlace(""); Assert.IsNotEmpty(v.placeText.text); v.ShowTurn(MapTurn.Right, 172f); Assert.IsTrue(v.turnText.gameObject.activeSelf); Assert.AreEqual("550 FT", v.turnText.text);
        }

        [Test] public void Guide_FollowsTheRealRoute_NextTurn_ThenStraightToTheTarget()
        {
            var graph = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); var nav = new NavigationService(graph); var levels = AssetDatabase.LoadAssetAtPath<RealDrive.Levels.LevelCatalog>(AssetDatabase.FindAssets("t:LevelCatalog").Select(AssetDatabase.GUIDToAssetPath).First(p => p.Contains("MegaCity"))); var seen = new HashSet<MapTurn>(); int checkedTurns = 0;
            foreach (var level in levels.levels.Take(12))
            {
                var trip = level.trips[0]; if (!nav.SetTarget(trip.drop, trip.pickup, Vector3.forward)) continue; var r = nav.Route; int hint = 0;
                for (float d = 0f; d < r.Length - 1f; d += 8f)
                {
                    r.Sample(d, ref hint, out var p, out var dir); nav.Update(new Vector3(p.x, r.HeightAt(d, hint), p.y), new Vector3(dir.x, 0f, dir.y), 0.02f, d); var shown = MapBoxMath.Guide(nav, out float metres); seen.Add(shown); int next = nav.NextTurnIndex;
                    if (next < 0) { Assert.AreEqual(MapTurn.Straight, shown); Assert.AreEqual(nav.DistanceToTarget, metres); continue; }
                    var t = r.turns[next]; checkedTurns++; Assert.AreEqual(nav.DistanceToNextTurn, metres); if (Mathf.Abs(t.angle) >= 45f && t.type != TurnType.RoundaboutExit) Assert.AreEqual(t.angle > 0f ? MapTurn.Left : MapTurn.Right, shown, $"{level.name} at {d}: {t.type} {t.angle}");
                }
            }
            Assert.Greater(checkedTurns, 50); CollectionAssert.IsSupersetOf(seen, new[] { MapTurn.Left, MapTurn.Right, MapTurn.Straight }); nav.Clear(); Assert.AreEqual(MapTurn.None, MapBoxMath.Guide(nav, out _));
        }

        [Test] public void PlaceIcons_AtMostFour_NeverOverCarPinPlateOrCompass()
        {
            var places = AssetDatabase.LoadAssetAtPath<DestinationCatalog>("Assets/_Project/Resources/DestinationCatalog_MegaCity.asset"); var useful = places.entries.Where(e => MapPlaces.KindOf(e.id) != MapPlaceKind.None).ToArray(); foreach (var k in new[] { MapPlaceKind.Fuel, MapPlaceKind.Hospital, MapPlaceKind.Hotel, MapPlaceKind.Police, MapPlaceKind.Clock }) Assert.IsTrue(useful.Any(e => MapPlaces.KindOf(e.id) == k), k.ToString());
            var v = Hud().minimap; v.SetPlaces(useful.Select(e => e.buildingCenter).ToArray(), useful.Select(e => (int)MapPlaces.KindOf(e.id)).ToArray()); int most = 0, some = 0; var net = Net();
            for (int s = 0; s < net.segments.Count; s++) { var line = MapBoxGeometry.RoadLine(net, s, 1f); for (int i = 0; i + 1 < line.Count; i++)
                {
                    var d = line[i + 1] - line[i]; float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; v.SetPin(1, true, useful[(s + i) % useful.Length].drop); v.UpdateView(line[i], yaw); most = Mathf.Max(most, v.PlacesShown); some += v.PlacesShown; Assert.AreEqual(v.PlacesShown, v.placeIcons.Count(x => x.gameObject.activeSelf));
                    var on = v.placeIcons.Where(x => x.gameObject.activeSelf).Select(World).ToArray(); foreach (var r in on) { Assert.IsFalse(Overlap(r, World(v.plate)), "plate"); Assert.IsFalse(Overlap(r, World(v.compass)), "compass"); Assert.IsFalse(Overlap(r, World(v.playerArrow)), "car"); Assert.IsFalse(Overlap(r, World(v.pins[1])), "pin"); }
                } }
            Assert.LessOrEqual(most, HudMinimapView.MaxPlaces); Assert.Greater(some, 50);
        }

        // ================================================================ map model
        sealed class Flat
        {
            readonly Dictionary<Vector2Int, List<(Vector3 a, Vector3 b, Vector3 c)>> _cells = new Dictionary<Vector2Int, List<(Vector3, Vector3, Vector3)>>(); const float Size = 20f; public int count;
            public Flat(MapBoxModel m, Func<Color32, bool> which)
            {
                foreach (var mesh in m.pieces) using (var arr = MeshUtility.AcquireReadOnlyMeshData(mesh))
                    {
                        var d = arr[0]; using (var v = new Unity.Collections.NativeArray<Vector3>(d.vertexCount, Unity.Collections.Allocator.Temp)) using (var c = new Unity.Collections.NativeArray<Color32>(d.vertexCount, Unity.Collections.Allocator.Temp)) using (var t = new Unity.Collections.NativeArray<int>(d.GetSubMesh(0).indexCount, Unity.Collections.Allocator.Temp))
                        {
                            d.GetVertices(v); d.GetColors(c); d.GetIndices(t, 0);
                            for (int i = 0; i + 2 < t.Length; i += 3)
                            {
                                if (!which(c[t[i]])) continue; count++; Vector3 a = v[t[i]], b = v[t[i + 1]], e = v[t[i + 2]]; int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, e.x)) / Size), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, e.x)) / Size), z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, e.z)) / Size), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, e.z)) / Size);
                                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { var k = new Vector2Int(x, z); if (!_cells.TryGetValue(k, out var l)) _cells[k] = l = new List<(Vector3, Vector3, Vector3)>(); l.Add((a, b, e)); }
                            }
                        }
                    }
            }
            static float Side(float px, float pz, Vector3 a, Vector3 b) => (b.x - a.x) * (pz - a.z) - (b.z - a.z) * (px - a.x);
            public bool Has(float x, float z, float height = 0f, float within = 1.5f)
            {
                if (!_cells.TryGetValue(new Vector2Int(Mathf.FloorToInt(x / Size), Mathf.FloorToInt(z / Size)), out var l)) return false;
                foreach (var (a, b, c) in l) { float p = Side(x, z, a, b), q = Side(x, z, b, c), r = Side(x, z, c, a); const float e = 0.02f; if (!((p >= -e && q >= -e && r >= -e) || (p <= e && q <= e && r <= e))) continue; if (Mathf.Abs((a.y + b.y + c.y) / 3f - height) < within + 4f * (height > 0.5f ? 1f : 0f)) return true; } return false;
            }
        }

        [Test] public void EveryRoadOfTheNetwork_IsOnTheMap_WithoutGaps_AtFullWidth()
        {
            var net = Net(); var m = City(); Assert.AreEqual(MapBoxModelBuilder.Hash(net), m.networkHash, "the road network changed: rebuild the map model"); var road = new Flat(m, c => c.Equals(MapBoxGeometry.Road)); var edge = new Flat(m, c => c.Equals(MapBoxGeometry.Edge)); var missing = new List<string>(); int points = 0;
            for (int s = 0; s < net.segments.Count; s++)
            {
                var line = MapBoxGeometry.RoadLine(net, s, 0.01f); float half = net.WidthOf(s) * 0.5f;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    var d = line[i + 1] - line[i]; float l = new Vector2(d.x, d.z).magnitude; if (l < 0.01f) continue; var side = new Vector3(-d.z, 0f, d.x) / l;
                    for (float q = 0f; q <= l; q += 1.5f) foreach (float off in new[] { 0f, half * 0.85f, -half * 0.85f }) { var p = line[i] + d * (q / l) + side * off; points++; if (!road.Has(p.x, p.z, p.y) || !edge.Has(p.x, p.z, p.y)) missing.Add($"road {s} at {p} off {off:0.0}"); }
                }
            }
            Assert.Greater(points, 20000); Assert.IsEmpty(missing.Take(12), $"{missing.Count} of {points}\n" + string.Join("\n", missing.Take(12)));
        }

        [Test] public void RoadJoints_AreClosed_AroundEveryNode()
        {
            var net = Net(); var road = new Flat(City(), c => c.Equals(MapBoxGeometry.Road)); var bad = new List<string>();
            for (int n = 0; n < net.nodes.Count; n++)
            {
                var widths = Enumerable.Range(0, net.segments.Count).Where(s => net.segments[s].a == n || net.segments[s].b == n).Select(s => net.WidthOf(s) * 0.5f).OrderByDescending(w => w).ToArray(); if (widths.Length == 0) continue; float half = widths[Mathf.Min(1, widths.Length - 1)];   // a wide road that ends at a narrow one makes no bulge on the other side; the full width of every road is checked above
                var p = net.nodes[n].pos;
                for (int k = 0; k < 24; k++) foreach (float r in new[] { 0f, half * 0.5f, half * 0.93f }) { float a = k * Mathf.PI / 12f; if (!road.Has(p.x + Mathf.Sin(a) * r, p.y + Mathf.Cos(a) * r)) bad.Add($"node {n} radius {r:0.0}"); }
            }
            Assert.IsEmpty(bad.Take(10), string.Join("\n", bad.Take(10)));
        }

        [Test] public void Bridges_LieAboveTheRoadTheyCross()
        {
            var net = Net(); var road = new Flat(City(), c => c.Equals(MapBoxGeometry.Road)); int crossings = 0; for (int s = 0; s < net.segments.Count; s++)
            {
                if (!net.segments[s].elevated) continue; var line = MapBoxGeometry.RoadLine(net, s, 0.01f); Assert.Greater(line.Max(p => p.y), 4f); foreach (var p in line) { if (p.y < 4f) continue; Assert.IsTrue(road.Has(p.x, p.z, p.y, 1.5f)); if (road.Has(p.x, p.z, 0f, 1f)) crossings++; }
            }
            Assert.Greater(crossings, 0, "the flyover crosses a road, and both are on the map");
        }

        [Test] public void Buildings_DoNotStandOnRoads_AndTheKnownOnesAreThere()
        {
            var net = Net(); var m = City(); Assert.Greater(m.boxes.Length, 100); var roads = Enumerable.Range(0, net.segments.Count).Select(i => (line: MapBoxGeometry.RoadLine(net, i), half: net.WidthOf(i) * 0.5f)).ToArray(); var bad = new List<string>();
            float ToRoad(Vector2 p) { float best = 99f; foreach (var (line, half) in roads) for (int i = 0; i + 1 < line.Count; i++) { Vector2 a = new Vector2(line[i].x, line[i].z), b = new Vector2(line[i + 1].x, line[i + 1].z), ab = b - a; float d = (p - (a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)))).magnitude - half; if (d < best) best = d; } return best; }
            foreach (var b in m.boxes) { Assert.Greater(b.height, 2f); Assert.Less(b.height, 40f); var c = MapBoxModelBuilder.Corners(b, 0f); for (int i = 0; i < 4; i++) for (int k = 0; k < 6; k++) { var p = Vector2.Lerp(c[i], c[(i + 1) % 4], k / 6f); float d = ToRoad(p); if (d < 0f) { bad.Add($"box {b.centre} half {b.half} reaches {-d:0.0} m into a road"); k = 6; } } }
            Assert.IsEmpty(bad.Take(10), string.Join("\n", bad.Take(10)));
            foreach (var at in new[] { new Vector2(-45, 107), new Vector2(219, 170), new Vector2(-1258, -337), new Vector2(-477, 505), new Vector2(-484, -280) }) Assert.IsTrue(m.boxes.Any(b => (b.centre - at).magnitude < 16f), "a building at " + at);
        }

        [Test] public void MapModel_IsLight_OneMaterial_VertexColours_AndOnItsOwnLayer()
        {
            var m = City(); Assert.AreEqual("RealDrive/MapBox", m.material.shader.name); Assert.LessOrEqual(m.triangles, 40000, "even the whole city is under the limit of one view"); foreach (var p in m.pieces) { Assert.AreEqual(1, p.subMeshCount); Assert.IsFalse(p.isReadable); }
            int only = LayerMask.NameToLayer(HudMinimap.OnlyLayer); Assert.GreaterOrEqual(only, 0); Assert.AreEqual(MapBoxMath.Width * 2f, HudMinimap.TextureWidth, 0.1f, "two samples per canvas pixel"); Assert.That(HudMinimap.FrameInterval, Is.InRange(2, 3)); Assert.AreEqual(MapBoxMath.Width / MapBoxMath.Height, HudMinimap.TextureWidth / (float)HudMinimap.TextureHeight, 0.01f); Assert.IsTrue(HudMinimap.FrameInterval == 2 || HudMinimap.FrameInterval == 3);
        }

        [Test] public void RouteLine_LiesAboveTheRoads_WithEdgeAndCore()
        {
            var d = new MapMeshData(); Assert.IsFalse(HudMinimap.BuildRoute(null, d, new List<Vector3>())); Assert.IsTrue(HudMinimap.BuildRoute(Route(), d, new List<Vector3>())); Assert.Greater(d.v.Min(p => p.y), MapBoxGeometry.YDash); float Y(Color32 c) => d.v.Where((p, i) => d.c[i].Equals(c)).Average(p => p.y); float W(Color32 c) => d.v.Where((p, i) => d.c[i].Equals(c)).Max(p => p.x);
            Assert.Less(Y(MapBoxGeometry.RouteEdge), Y(MapBoxGeometry.RouteBlue)); Assert.Less(Y(MapBoxGeometry.RouteBlue), Y(MapBoxGeometry.RouteCore)); Assert.Greater(W(MapBoxGeometry.RouteEdge), W(MapBoxGeometry.RouteBlue)); Assert.Greater(W(MapBoxGeometry.RouteBlue), W(MapBoxGeometry.RouteCore)); for (int i = 0; i < d.t.Count; i += 3) Assert.Greater(Vector3.Cross(d.v[d.t[i + 1]] - d.v[d.t[i]], d.v[d.t[i + 2]] - d.v[d.t[i]]).y, 0f, "seen from above");
        }

        // ================================================================ part 2: speedometer
        [Test] public void EveryGraphicOfTheHud_HasARenderer()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab"); foreach (var root in new[] { Hud().gameObject, prefab }) foreach (var g in root.GetComponentsInChildren<Graphic>(true)) Assert.IsNotNull(g.GetComponent<CanvasRenderer>(), root.name + "/" + g.name);
        }

        [Test] public void Digits_0_7_72_188_AreCentred_WithoutLeadingZeros()
        {
            int a, b, c; Assert.AreEqual(1, SpeedoMath.Digits(0, out a, out b, out c)); Assert.AreEqual(0, c); Assert.AreEqual(1, SpeedoMath.Digits(7, out a, out b, out c)); Assert.AreEqual(7, c); Assert.AreEqual(2, SpeedoMath.Digits(72, out a, out b, out c)); Assert.AreEqual((7, 2), (b, c)); Assert.AreEqual(3, SpeedoMath.Digits(188, out a, out b, out c)); Assert.AreEqual((1, 8, 8), (a, b, c));
            var hud = Hud(); foreach (int mph in new[] { 0, 7, 72, 188 })
            {
                hud.SetSpeed(mph / HudMath.MphPerMetrePerSecond, 3); hud.SnapSpeed(); Assert.AreEqual(mph, hud.speedDigits.Value); Assert.AreEqual(mph > 99 ? 3 : mph > 9 ? 2 : 1, hud.speedDigits.Count); var v = Mesh(hud.speedDigits); Assert.AreEqual(hud.speedDigits.Count * 8, v.Count, "one quad for the digit, one for the unlit segments"); float middle = (v.Min(p => p.position.x) + v.Max(p => p.position.x)) * 0.5f; Assert.AreEqual(hud.speedDigits.rectTransform.rect.center.x, middle, 0.1f); Assert.AreEqual(HudLayout.DigitHeight, v.Max(p => p.position.y) - v.Min(p => p.position.y), 0.1f);
            }
            Assert.AreEqual(94f, 141f / 206f * HudLayout.DigitHeight, 0.1f, "the digit in its cell is 94 high");
        }
        static List<UIVertex> Mesh(Graphic g) { using (var vh = new VertexHelper()) { g.GetType().GetMethod("OnPopulateMesh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(VertexHelper) }, null).Invoke(g, new object[] { vh }); var l = new List<UIVertex>(); for (int i = 0; i < vh.currentVertCount; i++) { var v = new UIVertex(); vh.PopulateUIVertex(ref v, i); l.Add(v); } return l; } }

        [Test] public void Speed_ChangesAtMostTenTimesASecond()
        {
            var hud = Hud(); hud.SetSpeed(0f, 1); hud.TickSpeed(100f); int changes = 0, last = hud.ShownSpeed; for (int i = 0; i < 120; i++) { hud.SetSpeed(i * 0.6f, 1); hud.TickSpeed(100f + i / 60f); if (hud.ShownSpeed != last) { changes++; last = hud.ShownSpeed; } } Assert.LessOrEqual(changes, 21, "two seconds"); Assert.Greater(changes, 15); hud.TickSpeed(103f); Assert.AreEqual(Mathf.RoundToInt(119 * 0.6f * HudMath.MphPerMetrePerSecond), hud.ShownSpeed);
        }

        [Test] public void Arc_AtIdle_Middle_AndLimit_ColoursAndBlinking()
        {
            Assert.AreEqual(0f, SpeedoMath.Arc01(900f, 900f, 7200f)); Assert.AreEqual(0.5f, SpeedoMath.Arc01(4050f, 900f, 7200f), 1e-4f); Assert.AreEqual(1f, SpeedoMath.Arc01(7300f, 900f, 7200f)); Assert.AreEqual(26, SpeedoMath.Blocks); Assert.AreEqual(200f, SpeedoMath.Angle(0) - 70f / 26f, 0.01f); Assert.AreEqual(340f, SpeedoMath.Angle(25) + 70f / 26f, 0.01f);
            int Lit(float arc) => Enumerable.Range(0, 26).Count(i => SpeedoMath.Lit(i, arc) > 0.5f); Assert.AreEqual(0, Lit(0f)); Assert.AreEqual(13, Lit(0.5f)); Assert.AreEqual(26, Lit(1f));
            var blue = SpeedoMath.ColourAt(0); var yellow = SpeedoMath.ColourAt(17); var red = SpeedoMath.ColourAt(25); Assert.IsTrue(blue.r > 0.9f && blue.g > 0.7f && blue.b < 0.4f); Assert.IsTrue(yellow.r > 0.9f && yellow.g > 0.7f && yellow.b < 0.4f); Assert.IsTrue(red.r > 0.9f && red.g < 0.35f); Assert.Less(SpeedoMath.Colour(25, 0f, 0f).a, 0.6f, "free blocks are half-transparent");
            Assert.AreNotEqual(SpeedoMath.Colour(25, 1f, 0f), SpeedoMath.Colour(25, 1f, 1f), "the last blocks blink"); Assert.AreEqual(SpeedoMath.Colour(5, 1f, 0f), SpeedoMath.Colour(5, 1f, 1f), "the others do not"); Assert.AreEqual(SpeedoMath.Colour(12, 0.5f, 0f), SpeedoMath.Colour(12, 0.5f, 1f), "nothing blinks below the red area");
            var hud = Hud(); hud.SetEngine(0.5f); hud.SnapSpeed(); var v = Mesh(hud.speedArc); Assert.AreEqual(26 * 4, v.Count); var centre = (Vector2)hud.speedArc.rectTransform.rect.center - new Vector2(0f, HudLayout.SpeedCentre.y - HudLayout.SpeedArc.center.y); for (int i = 0; i < 26; i++) { Vector2 m = Vector2.zero; for (int k = 0; k < 4; k++) m += (Vector2)v[i * 4 + k].position * 0.25f; Assert.AreEqual(158f, (m - centre).magnitude, 0.1f); } Assert.Less(v[0].position.x, v[100].position.x, "from left to right");
        }

        [Test] public void OldDial_AndRoundMap_AreGone_FromHudPrefabAndFiles()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab"); foreach (var n in new[] { "Speedometer", "Needle", "Hub", "SpeedPill", "MinimapFrame" }) Assert.IsFalse(prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name == n && !(n == "Needle" && t.parent.name == "Compass")), n);
            foreach (var f in new[] { "icon_speedometer", "icon_speedometer_face", "icon_speedometer_needle", "icon_speedometer_hub", "icon_minimap_frame" }) Assert.IsFalse(File.Exists("Assets/_Project/Art/Icons/Gameplay/" + f + ".png"), f); var hud = prefab.GetComponent<GameplayHud>(); Assert.IsNotNull(hud.speedArc.sprite); Assert.IsNotNull(hud.speedDigits.sprite); Assert.IsNotNull(hud.minimap.plateTexts);
        }

        [Test] public void Telemetry_GivesTheArc_FromIdleToLimiter()
        {
            var code = File.ReadAllText(Directory.GetFiles("Assets/_Project/Scripts", "VehicleController.cs", SearchOption.AllDirectories)[0]); StringAssert.Contains("RpmArc = Mathf.InverseLerp(definition.idleRpm, definition.limiterRpm, _engine.Rpm)", code); foreach (var g in AssetDatabase.FindAssets("t:CarDefinition")) { var d = AssetDatabase.LoadAssetAtPath<CarDefinition>(AssetDatabase.GUIDToAssetPath(g)); Assert.Greater(d.limiterRpm, d.idleRpm + 500f, d.name); }
        }
    }
}