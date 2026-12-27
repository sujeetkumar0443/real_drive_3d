using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using FailReason = RealDrive.Results.FailReason;
using JobFail = RealDrive.Levels.FailReason;
using LevelResult = RealDrive.Results.LevelResult;

namespace RealDrive.Tests
{
    /// <summary>Phase 32: HUD maths, pads and multi-touch, control schemes, Free Roam, layout, indicators and the mission start / end flow.</summary>
    public class GameplayHudTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        readonly List<UnityEngine.Object> _assets = new List<UnityEngine.Object>();
        string _dir; int _slot;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_hud_" + Guid.NewGuid().ToString("N")); Reset(); }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            foreach (var a in _assets) if (a != null) UnityEngine.Object.DestroyImmediate(a); _assets.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            Reset();
        }
        static void Reset() { GameModeService.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null; LevelSession.BonusSeconds = 0; LevelSession.Resume = null; LevelResultSession.Clear(); Time.timeScale = 1f; }

        ProgressStore NewStore() => new ProgressStore(new SaveService(_dir), "progress_" + (++_slot));
        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        RectTransform Host(float w, float h)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return rt;
        }
        GameplayHud MakeHud(RectTransform host = null) { host = host ?? Host(1920f, 1080f); var hud = GameplayHudFactory.Build(Theme(), host, false); hud.fit.Apply(); return hud; }

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        /// <summary>Rect in reference pixels (y down from the top-left corner of the host).</summary>
        static Rect Ref(RectTransform host, RectTransform rt) { var h = WorldRect(host); var r = WorldRect(rt); return new Rect(r.xMin - h.xMin, h.yMax - r.yMax, r.width, r.height); }
        static void AssertRect(Rect want, Rect got, string what) { Assert.AreEqual(want.x, got.x, 1f, what + " x"); Assert.AreEqual(want.y, got.y, 1f, what + " y"); Assert.AreEqual(want.width, got.width, 1f, what + " w"); Assert.AreEqual(want.height, got.height, 1f, what + " h"); }

        // ============================================================ maths
        [Test] public void Mood_FaceColourAndStars_FollowTheThresholds()
        {
            Assert.AreEqual(MoodFace.Happy, HudMath.FaceFor(100f)); Assert.AreEqual(MoodFace.Happy, HudMath.FaceFor(60f)); Assert.AreEqual(MoodFace.Neutral, HudMath.FaceFor(59f)); Assert.AreEqual(MoodFace.Neutral, HudMath.FaceFor(30f)); Assert.AreEqual(MoodFace.Angry, HudMath.FaceFor(29f)); Assert.AreEqual(MoodFace.Angry, HudMath.FaceFor(0f));
            Assert.AreEqual(MoodColour.Green, HudMath.ColourFor(80f)); Assert.AreEqual(MoodColour.Yellow, HudMath.ColourFor(45f)); Assert.AreEqual(MoodColour.Red, HudMath.ColourFor(10f));
            Assert.AreEqual(3, HudMath.StarsFor(82f, 80f, 50f)); Assert.AreEqual(3, HudMath.StarsFor(80f, 80f, 50f)); Assert.AreEqual(2, HudMath.StarsFor(79f, 80f, 50f)); Assert.AreEqual(2, HudMath.StarsFor(50f, 80f, 50f)); Assert.AreEqual(1, HudMath.StarsFor(49f, 80f, 50f)); Assert.AreEqual(1, HudMath.StarsFor(1f, 80f, 50f));
        }

        [Test] public void DistanceText_MetresBelowAKilometre_KilometresAbove()
        {
            Assert.AreEqual("450 M", HudMath.DistanceText(450f)); Assert.AreEqual("0 M", HudMath.DistanceText(-5f)); Assert.AreEqual("1.2 KM", HudMath.DistanceText(1234f)); Assert.AreEqual("12.5 KM", HudMath.DistanceText(12500f));
            Assert.AreEqual(HudMath.DistanceKey(450f), HudMath.DistanceKey(452f), "the text is rewritten in steps, not every frame"); Assert.AreNotEqual(HudMath.DistanceKey(450f), HudMath.DistanceKey(470f));
        }

        [Test] public void TimerText_AndTheRedFlagAtTenSeconds()
        {
            Assert.AreEqual("01:20", HudMath.TimerText(80f)); Assert.AreEqual("00:00", HudMath.TimerText(0f)); Assert.AreEqual("00:00", HudMath.TimerText(-3f)); Assert.AreEqual("10:00", HudMath.TimerText(600f));
            Assert.IsFalse(HudMath.TimerCritical(11f)); Assert.IsFalse(HudMath.TimerCritical(10.5f)); Assert.IsTrue(HudMath.TimerCritical(10f)); Assert.IsTrue(HudMath.TimerCritical(3f)); Assert.IsTrue(HudMath.TimerCritical(0f));
        }

        [Test] public void Speedometer_ShowsMph_From0To300()
        {
            Assert.AreEqual(223.694f, HudMath.SpeedMph(100f), 1e-3f); Assert.AreEqual(0f, HudMath.SpeedMph(0.2f)); Assert.AreEqual(300f, HudMath.SpeedMph(400f)); Assert.AreEqual(58.16f, HudMath.SpeedMph(-26f), 0.01f);
        }
        [Test] public void RouteArrowAndMinimap_Projection()
        {
            var car = new Vector3(10, 0, 10);
            Assert.AreEqual(0f, HudMath.RelativeBearing(car, 0f, car + new Vector3(0, 0, 50)), 0.01f);
            Assert.AreEqual(90f, HudMath.RelativeBearing(car, 0f, car + new Vector3(50, 0, 0)), 0.01f);
            Assert.AreEqual(-90f, HudMath.RelativeBearing(car, 0f, car + new Vector3(-50, 0, 0)), 0.01f);
            Assert.AreEqual(0f, HudMath.RelativeBearing(car, 90f, car + new Vector3(50, 0, 0)), 0.01f);
            Assert.AreEqual(-90f, HudMath.ArrowZRotation(90f));
            MapBoxMath.Project(car, 0f, car, out var self); Assert.AreEqual(0f, self.x, 0.01f); Assert.AreEqual(HudLayout.MapCarY, self.y, 0.05f, "a little below the middle");
            Assert.IsTrue(MapBoxMath.Project(car, 0f, car + new Vector3(0, 0, 45), out var ahead)); Assert.AreEqual(0f, ahead.x, 0.01f); Assert.Greater(ahead.y, self.y + 20f);
            Assert.IsTrue(MapBoxMath.Project(car, 90f, car + new Vector3(45, 0, 0), out var turned)); Assert.AreEqual(ahead.x, turned.x, 0.01f); Assert.AreEqual(ahead.y, turned.y, 0.01f, "the map turns with the car");        }

        [Test] public void ControlSchemes_StepPadsShowOnlyWithArrows()
        {
            Assert.IsTrue(HudMath.SteerPadsVisible(ControlScheme.Buttons)); Assert.IsFalse(HudMath.SteerPadsVisible(ControlScheme.Tilt)); Assert.IsFalse(HudMath.SteerPadsVisible(ControlScheme.Wheel));
            var hud = MakeHud();
            hud.SetControlScheme(ControlScheme.Tilt); Assert.IsFalse(hud.steerGroup.activeSelf, "Tilt hides the steering pads"); Assert.IsTrue(hud.acceleratorPad.gameObject.activeInHierarchy && hud.brakePad.gameObject.activeInHierarchy && hud.hornPad.gameObject.activeInHierarchy);
            hud.SetControlScheme(ControlScheme.Buttons); Assert.IsTrue(hud.steerGroup.activeSelf);
        }

        [Test] public void Gear_Banner_AndCameraNames()
        {
            Assert.AreEqual("D", HudMath.GearLetter(3)); Assert.AreEqual("R", HudMath.GearLetter(-1)); Assert.IsTrue(HudMath.IsReverse(-1));
            StringAssert.IsMatch("CAMERA|CAM|VIEW", HudMath.CameraName(CameraMode.Hood).ToUpperInvariant());
            Assert.AreNotEqual(HudMath.CameraName(CameraMode.Hood), HudMath.CameraName(CameraMode.ChaseFar));
            Assert.AreNotEqual(HudMath.BannerText("Drop at the destination", false), HudMath.BannerText("Drop at the destination", true), "the banner changes when time is nearly out");
        }

        // ============================================================ pads
        [Test] public void Pad_PressedState_ScaleAndBrightness_AndIndependentFingers()
        {
            var hud = MakeHud(); var pad = hud.acceleratorPad;
            Assert.IsFalse(pad.IsHeld); Assert.AreEqual(1f, pad.visual.localScale.x, 1e-5f);
            pad.PointerDown(1); Assert.IsTrue(pad.IsHeld && pad.Pressed); Assert.AreEqual(0.94f, pad.visual.localScale.x, 1e-4f); Assert.AreEqual(HudPad.PressedTint, pad.face.color);
            pad.PointerDown(2); pad.PointerUp(1); Assert.IsTrue(pad.IsHeld, "the second finger keeps the pad held");
            pad.PointerUp(2); Assert.IsFalse(pad.IsHeld); Assert.AreEqual(1f, pad.visual.localScale.x, 1e-5f); Assert.AreEqual(HudPad.NormalTint, pad.face.color);
            pad.PointerUp(9); Assert.IsFalse(pad.IsHeld);
        }

        [Test] public void PadPointers_EachPadTracksItsOwnFinger()
        {
            var hud = MakeHud();
            hud.steerRightPad.PointerDown(0); hud.acceleratorPad.PointerDown(1); hud.brakePad.PointerDown(2);
            Assert.IsTrue(hud.steerRightPad.IsHeld && hud.acceleratorPad.IsHeld && hud.brakePad.IsHeld); Assert.IsFalse(hud.steerLeftPad.IsHeld);
            hud.steerRightPad.PointerUp(0); Assert.IsFalse(hud.steerRightPad.IsHeld); Assert.IsTrue(hud.acceleratorPad.IsHeld && hud.brakePad.IsHeld, "lifting one finger leaves the others");
            hud.acceleratorPad.PointerUp(2); Assert.IsTrue(hud.acceleratorPad.IsHeld, "a finger that went down on another pad cannot lift this one");
            var p = new PadPointers(); for (int i = 0; i < 20; i++) p.Down(i); Assert.LessOrEqual(p.Count, 10, "fixed size, no allocation, no overflow");
        }

        [Test] public void TapPads_FireOnTheFirstFingerOnly()
        {
            var hud = MakeHud(); int taps = 0; hud.cameraPad.Tapped += () => taps++;
            Assert.IsTrue(hud.cameraPad.tap); hud.cameraPad.PointerDown(1); Assert.AreEqual(1, taps); hud.cameraPad.PointerDown(2); Assert.AreEqual(1, taps, "a second finger is not another tap"); hud.cameraPad.PointerUp(1); hud.cameraPad.PointerUp(2); hud.cameraPad.PointerDown(3); Assert.AreEqual(2, taps);
            Assert.IsFalse(hud.acceleratorPad.tap, "pedals are held, not tapped");
        }

        // ============================================================ indicators
        [Test] public void Indicators_TapToggles_TheOtherSideCancels()
        {
            Assert.AreEqual(IndicatorSide.Left, IndicatorLogic.Toggle(IndicatorSide.Off, IndicatorSide.Left)); Assert.AreEqual(IndicatorSide.Off, IndicatorLogic.Toggle(IndicatorSide.Left, IndicatorSide.Left)); Assert.AreEqual(IndicatorSide.Right, IndicatorLogic.Toggle(IndicatorSide.Left, IndicatorSide.Right));
            var l = new IndicatorLogic(); l.Tap(IndicatorSide.Left); l.Tap(IndicatorSide.Right); Assert.AreEqual(IndicatorSide.Right, l.Side); l.Tap(IndicatorSide.Right); Assert.AreEqual(IndicatorSide.Off, l.Side);
        }

        [Test] public void Indicators_CancelAfterTheCarTurnsAndSteersBackStraight()
        {
            var l = new IndicatorLogic(); l.Tap(IndicatorSide.Left);
            for (int i = 0; i < 100; i++) Assert.IsFalse(l.Step(0.05f, 0f), "driving straight keeps it on");
            for (int i = 0; i < 12; i++) l.Step(0.05f, -0.8f); Assert.IsTrue(l.Turned, "steered into the turn");
            bool cancelled = false; for (int i = 0; i < 40 && !cancelled; i++) cancelled = l.Step(0.05f, 0f);
            Assert.IsTrue(cancelled); Assert.AreEqual(IndicatorSide.Off, l.Side); Assert.IsFalse(l.Step(0.05f, 0f));
            var r = new IndicatorLogic(); r.Tap(IndicatorSide.Right); for (int i = 0; i < 12; i++) r.Step(0.05f, 0.9f); for (int i = 0; i < 40; i++) r.Step(0.05f, 0f); Assert.AreEqual(IndicatorSide.Off, r.Side);
            var w = new IndicatorLogic(); w.Tap(IndicatorSide.Left); for (int i = 0; i < 12; i++) w.Step(0.05f, +0.8f); Assert.IsFalse(w.Turned, "steering the other way does not count");
        }

        [Test] public void Indicators_BlinkAtHalfASecond_AndGlowOnThePads()
        {
            Assert.AreEqual(1.5f, RealDrive.Vehicles.VehicleLights.IndicatorHz);
            Assert.IsTrue(RealDrive.Vehicles.VehicleLightLogic.BlinkOn(0.1f, 1f)); Assert.IsFalse(RealDrive.Vehicles.VehicleLightLogic.BlinkOn(0.6f, 1f));
            var hud = MakeHud(); hud.SetIndicatorGlow(true, false); Assert.IsTrue(hud.indicatorLeftPad.glow.gameObject.activeSelf); Assert.IsFalse(hud.indicatorRightPad.glow.gameObject.activeSelf);
            hud.SetHeadlights(true); Assert.IsTrue(hud.lightsPad.glow.gameObject.activeSelf); hud.SetHeadlights(false); Assert.IsFalse(hud.lightsPad.glow.gameObject.activeSelf);
        }

        [Test] public void Horn_IsPartOfTheDriveInput_AndMergesFromAnySource()
        {
            Assert.IsTrue(DriveInput.Merge(new DriveInput(0, 0, 0, false, true), new DriveInput(0, 0, 0, false)).Horn); Assert.IsFalse(new DriveInput(0, 1, 0, true).Horn);
            var hud = MakeHud(); Assert.IsFalse(hud.hornPad.tap, "the horn is press-and-hold");
        }

        // ============================================================ what the HUD shows
        static void AssertMoodFill(GameplayHud hud, int percent)
        {
            HudMath.MoodGradient(percent, out var top, out var bottom);
            Assert.AreEqual(top, hud.moodGradient.Top, "top at " + percent); Assert.AreEqual(bottom, hud.moodGradient.Bottom, "bottom at " + percent);
            float full = HudLayout.MoodBar.width - GameplayHud.MoodInset * 2f;
            Assert.AreEqual(Mathf.Max(HudLayout.MoodBar.height - GameplayHud.MoodInset * 2f, full * percent / 100f), hud.moodFill.rectTransform.sizeDelta.x, 0.01f, "length at " + percent);
        }

        [Test] public void PassengerCard_ShowsMoodPercentColourAndStars()
        {
            var hud = MakeHud();
            hud.SetMood(82f, true); Assert.AreEqual("82%", hud.moodPercent.text); Assert.AreEqual(3, hud.ShownStars); AssertMoodFill(hud, 82);
            hud.SetMood(55f, true); Assert.AreEqual("55%", hud.moodPercent.text); Assert.AreEqual(2, hud.ShownStars); AssertMoodFill(hud, 55); Assert.AreEqual(GameplayHud.StarOff, hud.stars[2].color);
            hud.SetMood(10f, true); Assert.AreEqual(1, hud.ShownStars); AssertMoodFill(hud, 10);
        }

        [Test] public void Timer_TurnsRedAtTenSeconds()
        {
            var hud = MakeHud(); hud.SetMissionMode(true);
            hud.SetTimer(80f); Assert.AreEqual("01:20", hud.timerText.text); Assert.IsFalse(hud.TimerCritical); Assert.AreEqual(Color.white, hud.timerText.color);
            hud.SetTimer(10f); Assert.IsTrue(hud.TimerCritical); Assert.Greater(hud.timerText.color.r, 0.9f); Assert.Less(hud.timerText.color.g, 0.4f);
            hud.SetTimer(30f); Assert.IsFalse(hud.TimerCritical); Assert.AreEqual(Color.white, hud.timerText.color);
        }

        [Test] public void RouteArrow_ShowsDistance_AndHidesWithoutATarget()
        {
            var hud = MakeHud(); hud.SetMissionMode(true);
            var car = new GameObject("Car"); _made.Add(car); hud.SetCar(car.transform);
            hud.SetTarget(true, new Vector3(0, 0, 450), 450f, true, new Vector3(50, 0, 0)); Assert.IsTrue(hud.routeObject.activeSelf); Assert.AreEqual("450 M", hud.distanceText.text);
            hud.SetTarget(true, new Vector3(0, 0, 1200), 1200f, false, new Vector3(0, 0, 40)); Assert.AreEqual("1.2 KM", hud.distanceText.text);
            hud.SetTarget(false, Vector3.zero, 0f, true, Vector3.zero); Assert.IsFalse(hud.routeObject.activeSelf);
        }

        [Test] public void Speedometer_ShowsWholeMph_Gear_AndReverse()
        {
            var hud = MakeHud();
            hud.SetSpeed(26f, 3); hud.SnapSpeed(); Assert.AreEqual(58, hud.speedDigits.Value); Assert.AreEqual(58, hud.ShownSpeed); Assert.AreEqual("MPH", hud.unitText.text); Assert.AreEqual("D", hud.gearText.text); Assert.AreEqual(GameplayHud.GearGreen, hud.gearBox.color);
            hud.SetSpeed(5f, -1); Assert.AreEqual("R", hud.gearText.text); Assert.AreEqual(GameplayHud.GearRed, hud.gearBox.color);
        }

        [Test] public void Speedometer_ArcFollowsTheEngineWithoutOvershoot()
        {
            var hud = MakeHud(); hud.SetEngine(0f); hud.SnapSpeed(); hud.SetEngine(0.5f); float last = hud.speedArc.Arc; Assert.AreEqual(0f, last);
            for (int i = 0; i < 120; i++) { hud.TickArc(1f / 60f, i / 60f); Assert.GreaterOrEqual(hud.speedArc.Arc, last - 1e-4f, "only upwards while the engine speeds up"); Assert.LessOrEqual(hud.speedArc.Arc - last, 0.12f, "no jump"); last = hud.speedArc.Arc; }
            Assert.AreEqual(0.5f, last, 0.002f);
        }
        [Test] public void FreeRoam_HidesTheMissionItems_KeepsCoinsPauseMinimapAndControls()
        {
            var hud = MakeHud(); hud.SetMissionMode(true);
            foreach (var g in new[] { hud.bannerObject, hud.passengerObject, hud.timerObject }) Assert.IsTrue(g.activeSelf, g.name);
            hud.SetTarget(true, new Vector3(0, 0, 100), 100f, true, new Vector3(0, 0, 50));
            hud.SetMissionMode(false);
            foreach (var g in new[] { hud.bannerObject, hud.passengerObject, hud.timerObject, hud.routeObject }) Assert.IsFalse(g.activeSelf, g.name + " hidden in Free Roam");
            hud.SetTarget(true, new Vector3(0, 0, 100), 100f, true, new Vector3(0, 0, 50)); Assert.IsFalse(hud.routeObject.activeSelf);
            foreach (var pad in new[] { hud.pausePad, hud.cameraPad, hud.lightsPad, hud.hornPad, hud.steerLeftPad, hud.steerRightPad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.handbrakePad, hud.brakePad, hud.acceleratorPad }) Assert.IsTrue(pad.gameObject.activeInHierarchy, pad.name);
            Assert.IsTrue(hud.coinsText.gameObject.activeInHierarchy); Assert.IsTrue(hud.minimap.gameObject.activeInHierarchy);
            hud.SetCoins(1250); Assert.AreEqual("1,250", hud.coinsText.text);
        }

        // ============================================================ layout
        [Test] public void Layout_EveryPadAtTheSpecifiedRect_At1920x1080()
        {
            var host = Host(1920f, 1080f); var hud = MakeHud(host);
            Assert.AreEqual(1f, hud.fit.Scale, 1e-4f);
            var pads = new (string, HudPad, Rect)[] { ("pause", hud.pausePad, HudLayout.Pause), ("camera", hud.cameraPad, HudLayout.Camera), ("lights", hud.lightsPad, HudLayout.Lights), ("horn", hud.hornPad, HudLayout.Horn), ("steer left", hud.steerLeftPad, HudLayout.SteerLeft), ("steer right", hud.steerRightPad, HudLayout.SteerRight), ("ind left", hud.indicatorLeftPad, HudLayout.IndicatorLeft), ("ind right", hud.indicatorRightPad, HudLayout.IndicatorRight), ("handbrake", hud.handbrakePad, HudLayout.Handbrake), ("brake", hud.brakePad, HudLayout.Brake), ("accelerator", hud.acceleratorPad, HudLayout.Accelerator) };
            foreach (var (n, p, r) in pads) AssertRect(r, Ref(host, (RectTransform)p.transform), n);
            AssertRect(HudLayout.Minimap, Ref(host, (RectTransform)hud.minimap.transform), "minimap");
            AssertRect(HudLayout.SpeedArc, Ref(host, hud.speedArc.rectTransform), "speedometer arc"); AssertRect(HudLayout.SpeedDigits, Ref(host, hud.speedDigits.rectTransform), "digits"); AssertRect(HudLayout.GearBox, Ref(host, hud.gearBox.rectTransform), "gear box");
            Assert.AreEqual(48f, HudLayout.EdgeMargin); Assert.AreEqual(48f, HudLayout.SteerLeft.x); Assert.AreEqual(1920f - 48f, HudLayout.Accelerator.xMax); foreach (var c in new[] { HudLayout.Camera, HudLayout.Lights, HudLayout.Horn, HudLayout.Handbrake }) Assert.AreEqual(HudLayout.Pause.center.x, c.center.x, "PROMPT_57: one column under PAUSE");
        }

        [Test] public void Layout_At2400x1080_PadsStayOnScreenAndDoNotOverlap()
        {
            var host = Host(2400f, 1080f); var hud = MakeHud(host);
            var screen = WorldRect(host);
            var pads = new[] { hud.pausePad, hud.cameraPad, hud.lightsPad, hud.hornPad, hud.steerLeftPad, hud.steerRightPad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.handbrakePad, hud.brakePad, hud.acceleratorPad };
            var rects = new Rect[pads.Length];
            for (int i = 0; i < pads.Length; i++) rects[i] = WorldRect((RectTransform)pads[i].transform);
            for (int i = 0; i < pads.Length; i++)
            {
                Assert.IsTrue(screen.Contains(rects[i].min) && screen.Contains(rects[i].max), pads[i].name + " on screen");
                for (int j = i + 1; j < pads.Length; j++) Assert.IsFalse(rects[i].Overlaps(rects[j]), pads[i].name + " overlaps " + pads[j].name);
            }
        }

        [Test] public void Prefab_OnlyPadsReceiveTouches_AndCanvasesAreSplit()
        {
            var hud = MakeHud();
            foreach (var g in hud.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) if (g.raycastTarget && g.GetComponentInParent<WheelPad>(true) == null) Assert.IsNotNull(g.GetComponentInParent<HudPad>(true), g.name + " has raycast target but is not part of a pad");
            Assert.GreaterOrEqual(hud.GetComponentsInChildren<Canvas>(true).Length, 2, "static and changing parts live on different canvases");
        }

        [Test] public void Prefab_IsSaved_WithAllPads_AndSortsBelowThePause()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab"); Assert.IsNotNull(prefab, "run Real Drive > UI > Build Gameplay HUD");
            var hud = prefab.GetComponent<GameplayHud>(); Assert.IsNotNull(hud); Assert.IsNotNull(prefab.GetComponent<HudControls>());
            Assert.Less(GameplayHud.SortingOrder, 60, "Pause (60) and Settings (70) draw above the HUD");
            foreach (var pad in new[] { hud.pausePad, hud.cameraPad, hud.lightsPad, hud.hornPad, hud.steerLeftPad, hud.steerRightPad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.handbrakePad, hud.brakePad, hud.acceleratorPad }) Assert.IsNotNull(pad);
            Assert.IsTrue(File.ReadAllText("Assets/_Project/Scenes/World_Test.unity").Contains("GameplayHudDriver"), "World_Test has the HUD driver");
        }

        [Test] public void Art_IconsImported_HornFallsBackToAPlaceholder_MapBoxAndSpeedometerArePresent()
        {
            var art = GameplayHudArt.Load(); Assert.IsNotNull(art); Assert.IsTrue(art.Complete); Assert.IsNotNull(art.HornSprite);
            Assert.AreEqual(File.Exists("Assets/_Project/Art/Icons/Gameplay/icon_horn.png"), art.HasRealHorn); Assert.IsTrue(art.HasSpeedometer); Assert.IsTrue(art.HasMapBox);
            foreach (var path in Directory.GetFiles("Assets/_Project/Art/Icons/Gameplay", "*.png"))
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
                Assert.AreEqual(TextureImporterType.Sprite, imp.textureType, path); Assert.IsFalse(imp.mipmapEnabled, path); Assert.LessOrEqual(imp.maxTextureSize, 512, path);
                Assert.AreEqual(TextureImporterFormat.ASTC_6x6, imp.GetPlatformTextureSettings("Android").format, path);
            }
            var lib = IconLibrary.Load(); int registered = 0;
            foreach (IconId id in Enum.GetValues(typeof(IconId))) if (IconIds.IsGameplay(id) && lib.Sprite(id) != null) registered++;
            Assert.AreEqual(Directory.GetFiles("Assets/_Project/Art/Icons/Gameplay", "*.png").Length, registered, "every file is registered in IconLibrary");
        }

        // ============================================================ modes and levels
        [Test] public void Level1_StartsMission1_ThroughLoading()
        {
            var l = new FakeLoader();
            Assert.IsTrue(LevelSelectionFlow.HasMission(1)); Assert.IsTrue(LevelSelectionFlow.OnPlay(1, l));
            Assert.AreEqual(1, LevelSession.CurrentLevel); Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target);
            var def = LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(1)); Assert.IsNotNull(def); Assert.AreEqual(1, MissionOutcome.NumberOf(def)); Assert.Greater(def.TripCount, 0);
            for (int n = 1; n <= 12; n++) Assert.IsTrue(LevelSelectionFlow.HasMission(n), "level " + n);
        }

        [Test] public void Levels13To20_HaveMissions_AndLoadThatLevel()
        {
            for (int n = 13; n <= 20; n++)
            {
                var l = new FakeLoader();
                Assert.IsTrue(LevelSelectionFlow.HasMission(n), "level " + n); Assert.IsTrue(LevelSelectionFlow.OnPlay(n, l), "level " + n);
                Assert.AreEqual(n, LevelSession.CurrentLevel); Assert.AreEqual(SceneNames.Loading, l.Loaded);
                Assert.AreEqual(n, MissionOutcome.NumberOf(LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(n))));

            }
        }

        LevelDefinition MakeLevel(int number, float limit)
        {
            var def = ScriptableObject.CreateInstance<LevelDefinition>(); _assets.Add(def);
            def.levelId = LevelInfoCatalog.IdFor(number); def.coinsPerStar = 50; def.moodBonus = 10;
            def.trips = new[] { new TripDefinition { pickup = Vector3.zero, drop = new Vector3(0, 0, 500), timeLimit = limit } };
            return def;
        }
        MoodSettings MakeMood() { var s = ScriptableObject.CreateInstance<MoodSettings>(); _assets.Add(s); return s; }

        [Test] public void MissionComplete_CallsShowCompleteOnce_SavesRealStarsCoinsAndUnlocksNext()
        {
            var def = MakeLevel(1, 1000f); var s = MakeMood(); var store = NewStore(); var l = new FakeLoader();
            var job = new TaxiJob(def, s); job.ForceCompleteTrip(); Assert.IsTrue(job.Succeeded);
            Assert.IsTrue(MissionOutcome.Finish(def, 1, job, s, store, l));
            Assert.AreEqual(1, l.Calls, "ShowComplete exactly once"); Assert.AreEqual(SceneNames.LevelComplete, l.Loaded);
            Assert.IsTrue(LevelResultSession.Has); Assert.IsFalse(LevelResultSession.Failed); Assert.IsTrue(LevelResultSession.Saved);
            var r = LevelResultSession.Result; Assert.AreEqual(1, r.levelNumber); Assert.AreEqual(StarRating.For(r), r.stars); Assert.GreaterOrEqual(r.stars, 1);
            var lp = new LevelProgressService(store); Assert.AreEqual(r.stars, lp.StarsFor(1)); Assert.AreEqual(2, lp.HighestUnlocked); Assert.AreEqual(r.coinsEarned, store.Coins);
            int coins = store.Coins; Assert.IsFalse(LevelResultFlow.Commit(store)); Assert.AreEqual(coins, store.Coins, "a second commit adds nothing");
            Assert.IsFalse(MissionOutcome.Finish(def, 1, new TaxiJob(def, s), s, store, l), "a job that has not ended opens nothing");
        }

        [Test] public void MissionFail_CallsShowFailedWithTheMappedReason()
        {
            Assert.AreEqual(FailReason.TimeUp, MissionOutcome.Map(JobFail.TimeOut)); Assert.AreEqual(FailReason.MoodZero, MissionOutcome.Map(JobFail.MoodZero));
            var def = MakeLevel(2, 30f); var s = MakeMood(); var store = NewStore();
            var job = new TaxiJob(def, s); job.Tick(31f, new JobContext { position = new Vector3(0, 0, 200), speedKmh = 40f }, false, 31f);
            Assert.AreEqual(JobPhase.Failed, job.Phase); Assert.AreEqual(JobFail.TimeOut, job.Failure);
            var l = new FakeLoader(); Assert.IsTrue(MissionOutcome.Finish(def, 2, job, s, store, l));
            Assert.AreEqual(1, l.Calls); Assert.AreEqual(SceneNames.LevelFailed, l.Loaded); Assert.IsTrue(LevelResultSession.Failed); Assert.AreEqual(FailReason.TimeUp, LevelResultSession.Reason); Assert.AreEqual(0, LevelResultSession.Result.stars);
            Assert.AreEqual(0, new LevelProgressService(store).StarsFor(2)); Assert.AreEqual(1, new LevelProgressService(store).HighestUnlocked);
        }

        [Test] public void ContinueAfterAd_RestoresTheLostTripWithBonusSeconds()
        {
            var def = MakeLevel(3, 30f); var s = MakeMood();
            var job = new TaxiJob(def, s); job.Tick(31f, new JobContext { position = new Vector3(0, 0, 200), speedKmh = 40f }, false, 31f);
            var snap = job.Snapshot(3, new Vector3(5, 0, 6), 90f); Assert.AreEqual(3, snap.levelNumber); Assert.IsFalse(snap.riding);
            var again = new TaxiJob(def, s); again.Restore(snap, 60f);
            Assert.AreEqual(JobPhase.ToPickup, again.Phase); Assert.IsFalse(again.Ended); Assert.Greater(again.TripTimeLeft, 55f, "the bonus seconds are on the clock");
        }

        [Test] public void NextRetryMenu_GoThroughLoading()
        {
            var l = new FakeLoader();
            Assert.IsTrue(LevelResultFlow.OnNext(1, l)); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(2, LevelSession.CurrentLevel);
            Assert.IsTrue(LevelResultFlow.OnRetry(2, l)); Assert.AreEqual(2, LevelSession.CurrentLevel);
            Assert.IsTrue(LevelResultFlow.OnHome(l)); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }
    }
}
