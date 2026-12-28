using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_57: the approved HUD layout (Documentation/Art57) on every screen shape, and the hand brake together with the other controls.</summary>
    public class Prompt57Tests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir;

        sealed class FakeInput : IInputService
        {
            public DriveInput Touch;
            public DriveInput Drive => Touch;
            public bool PausePressed => false;
            public DriveCommands Commands => DriveCommands.None;
            public void SetTouchOverride(DriveInput input) => Touch = input;
            public void ClearTouchOverride() => Touch = default;
            public void InjectCommands(DriveCommands commands) { }
            public void InjectPause() { }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_57_" + Guid.NewGuid().ToString("N")); GamePauseState.Paused = false; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        /// <summary>The HUD on a screen of w x h pixels as the CanvasScaler (1920x1080, match 0.5) makes it, with a notch that takes a share of the width.</summary>
        GameplayHud MakeHud(float w = 1920f, float h = 1080f, float left = 0f, float right = 0f)
        {
            float scale = Mathf.Sqrt(w / 1920f * (h / 1080f));
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w / scale, h / scale);
            var hud = GameplayHudFactory.Build(AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset"), rt, false);
            hud.safe.anchorMin = new Vector2(left, 0f); hud.safe.anchorMax = new Vector2(1f - right, 1f); hud.safe.offsetMin = hud.safe.offsetMax = Vector2.zero; hud.fit.Apply(); return hud;
        }

        static Rect World(Component c) { var v = new Vector3[4]; ((RectTransform)c.transform).GetWorldCorners(v); return Rect.MinMaxRect(v[0].x, v[0].y, v[2].x, v[2].y); }
        static HudPad[] Pads(GameplayHud hud) => new[] { hud.pausePad, hud.cameraPad, hud.lightsPad, hud.hornPad, hud.handbrakePad, hud.steerLeftPad, hud.steerRightPad, hud.recalibratePad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.brakePad, hud.acceleratorPad };

        [Test] public void ApprovedRectangles()
        {
            void Is(Rect r, float x, float y, float w, float h) => Assert.AreEqual(new Rect(x, y, w, h), r);
            Is(HudLayout.Camera, 38, 142, 116, 116); Is(HudLayout.Lights, 38, 258, 116, 116); Is(HudLayout.Horn, 38, 374, 116, 116); Is(HudLayout.Handbrake, 38, 490, 116, 116); Is(HudLayout.Passenger, 170, 128, 380, 164);   // PROMPT_78
            Is(HudLayout.WheelTouch, 38, 628, 440, 440); Assert.AreEqual(new Vector2(258, 848), HudLayout.WheelTouch.center); Assert.AreEqual(400f, HudLayout.WheelSize);
            Assert.AreEqual(new Vector2(960, 962), HudLayout.SpeedCentre); Assert.AreEqual(960f, HudLayout.SpeedArc.center.x); Assert.AreEqual(960f, HudLayout.SpeedDigits.center.x); Assert.AreEqual(94f, HudLayout.SpeedDigits.height);   // PROMPT_64
            Is(HudLayout.IndicatorLeft, 722, 920, 128, 128); Is(HudLayout.IndicatorRight, 1070, 920, 128, 128); Is(HudLayout.Recalibrate, 604, 938, 92, 92); Is(HudLayout.TiltBar, 860, 763, 200, 22);
            Is(HudLayout.Pause, 38, 18, 116, 116); Is(HudLayout.Coins, 172, 38, 230, 64); Is(HudLayout.Timer, 410, 38, 222, 64); Is(HudLayout.Mission, 660, 18, 600, 84); Is(HudLayout.Minimap, 1508, 2, 376, 304);
            Is(HudLayout.SteerLeft, 48, 874, 176, 176); Is(HudLayout.SteerRight, 244, 874, 176, 176); Is(HudLayout.Brake, 1420, 838, 190, 216); Is(HudLayout.Accelerator, 1716, 772, 79, 284);
        }

        [Test] public void NothingOverlaps_NothingLeavesTheSafeArea_OnEveryScreenShape()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2160f, 1080f), (2400f, 1080f), (2520f, 1080f), (1440f, 1080f) })
                foreach (var (left, right) in new[] { (0f, 0f), (0.055f, 0f), (0f, 0.055f) })
                {
                    var hud = MakeHud(w, h, left, right); var safe = World(hud.safe);
                    foreach (bool mission in new[] { false, true })
                        foreach (ControlScheme scheme in new[] { ControlScheme.Buttons, ControlScheme.Tilt, ControlScheme.Wheel })
                        {
                            hud.SetMissionMode(mission); hud.SetControlScheme(scheme); if (mission) hud.SetTarget(true, Vector3.zero, 450f, true, Vector3.zero);
                            var shown = Pads(hud).Cast<Component>().Concat(new Component[] { hud.wheelPad, hud.coinsText.transform.parent, hud.timerObject.transform, hud.passengerObject.transform, hud.bannerObject.transform, hud.routeArrow, hud.distanceText, hud.minimap, hud.speedArc, hud.gearBox, hud.unitText, hud.tiltBar }).Where(c => c.gameObject.activeInHierarchy).ToArray();
                            Assert.GreaterOrEqual(shown.Length, mission ? 18 : 13);
                            for (int i = 0; i < shown.Length; i++)
                            {
                                var a = World(shown[i]); string at = $"{shown[i].name} at {w}x{h}, notch {left}/{right}, {scheme}, mission {mission}";
                                Assert.IsTrue(a.xMin >= safe.xMin - 0.1f && a.xMax <= safe.xMax + 0.1f && a.yMin >= safe.yMin - 0.1f && a.yMax <= safe.yMax + 0.1f, at + " leaves the safe area");
                                for (int j = i + 1; j < shown.Length; j++) { var b = World(shown[j]); Assert.IsFalse(Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > 0.1f && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > 0.1f, at + " overlaps " + shown[j].name); }
                            }
                        }
                }
        }

        [Test] public void EveryTouchAreaIsAtLeast92()
        {
            // PROMPT_78: the gas pedal picture is narrow; its touch area is the picture plus the raycast padding
            var hud = MakeHud();
            foreach (var p in Pads(hud).Cast<Component>().Append(hud.wheelPad))
            {
                var r = World(p); var g = p is HudPad pad && pad.face != null ? pad.face.raycastPadding : Vector4.zero;
                Assert.GreaterOrEqual(r.width - g.x - g.z, 91.9f, p.name); Assert.GreaterOrEqual(r.height - g.y - g.w, 91.9f, p.name);
            }
        }

        [Test] public void LeftColumn_IsTheSameInEveryModeAndScheme_AndTheRightSideIsEmpty()
        {
            var hud = MakeHud(); var column = new[] { hud.cameraPad, hud.lightsPad, hud.hornPad, hud.handbrakePad }; var first = column.Select(p => World(p)).ToArray(); var gap = Rect.MinMaxRect(World(hud.minimap).xMin, World(hud.acceleratorPad).yMax + 1f, World(hud.safe).xMax, World(hud.minimap).yMin - 1f);
            foreach (bool mission in new[] { false, true })
                foreach (ControlScheme scheme in new[] { ControlScheme.Buttons, ControlScheme.Tilt, ControlScheme.Wheel })
                {
                    hud.SetMissionMode(mission); hud.SetControlScheme(scheme);
                    for (int i = 0; i < column.Length; i++) { Assert.IsTrue(column[i].gameObject.activeInHierarchy, column[i].name); Assert.AreEqual(first[i], World(column[i]), column[i].name); }
                    foreach (var p in Pads(hud)) Assert.IsFalse(World(p).Overlaps(gap), p.name + " is between the minimap and the pedals");
                }
        }

        [Test] public void HandBrake_WorksWhileHeld_TogetherWithWheelArrowsAndPedals()
        {
            var hud = MakeHud(); var input = new FakeInput(); var settings = new GameSettingsService(new SaveService(_dir), false); var c = hud.GetComponent<HudControls>(); c.Bind(hud, input, settings);
            settings.SetControlScheme(ControlScheme.Wheel);
            hud.wheelPad.PointerDown(1, new Vector2(0f, 180f)); hud.wheelPad.PointerMove(1, new Vector2(180f, 0f)); hud.acceleratorPad.PointerDown(2); hud.handbrakePad.PointerDown(3); c.Step(0.5f, true);
            Assert.IsTrue(input.Touch.Handbrake); Assert.Greater(input.Touch.Steering, 0.5f); Assert.AreEqual(1f, input.Touch.Throttle, 1e-3f);
            hud.handbrakePad.PointerUp(3); c.Step(0.02f, true); Assert.IsFalse(input.Touch.Handbrake, "only while held"); Assert.Greater(input.Touch.Steering, 0.5f, "the wheel keeps its finger"); hud.wheelPad.PointerUp(1); hud.acceleratorPad.PointerUp(2);
            settings.SetControlScheme(ControlScheme.Buttons);
            hud.steerLeftPad.PointerDown(1); hud.brakePad.PointerDown(2); hud.handbrakePad.PointerDown(3); c.Step(1f, true);
            Assert.IsTrue(input.Touch.Handbrake); Assert.AreEqual(-1f, input.Touch.Steering, 1e-3f); Assert.AreEqual(1f, input.Touch.Brake, 1e-3f);
        }

        [Test] public void Wheel_TurnsByTheAngleOfTheFinger_NotByItsDistance()
        {
            foreach (float radius in new[] { 60f, 130f, 200f, 600f })
            {
                var w = new WheelSteering(); w.Press(new Vector2(0f, radius)); w.Drag(new Vector2(Mathf.Sin(0.8f), Mathf.Cos(0.8f)) * radius); Assert.AreEqual(0.8f * Mathf.Rad2Deg, w.AngleDegrees, 0.02f, "radius " + radius);
            }
        }
    }
}