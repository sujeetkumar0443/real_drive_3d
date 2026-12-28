using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_53: the steering wheel, the tilt scheme in the HUD, what each scheme shows, and which sound each kind of button makes.</summary>
    public class Prompt53Tests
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

        sealed class FakeSensor : ITiltSensor
        {
            public bool Active; public Vector3 Reading = new Vector3(0f, -1f, 0f);
            public void SetActive(bool on) => Active = on;
            public bool TryRead(out Vector3 a) { a = Active ? Reading : Vector3.zero; return Active; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_53_" + Guid.NewGuid().ToString("N")); GamePauseState.Paused = false; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            GamePauseState.Paused = false;
        }

        GameSettingsService NewSettings() => new GameSettingsService(new SaveService(_dir), false);
        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        GameplayHud MakeHud()
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(1920f, 1080f);
            var hud = GameplayHudFactory.Build(Theme(), rt, false); hud.fit.Apply(); return hud;
        }

        static Vector2 At(float clockwiseFromTop, float radius = 100f) => new Vector2(Mathf.Sin(clockwiseFromTop * Mathf.Deg2Rad), Mathf.Cos(clockwiseFromTop * Mathf.Deg2Rad)) * radius;

        // ------------------------------------------------------------------ wheel
        [Test] public void Wheel_DeadZone_Linear_FullLockAt120()
        {
            Assert.AreEqual(0f, WheelSteering.ValueFor(3f)); Assert.AreEqual(0f, WheelSteering.ValueFor(-2f));
            Assert.AreEqual(0.5f, WheelSteering.ValueFor(61.5f), 1e-4f); Assert.AreEqual(1f, WheelSteering.ValueFor(120f), 1e-4f); Assert.AreEqual(-1f, WheelSteering.ValueFor(-200f), 1e-4f);
        }

        [Test] public void Wheel_FollowsTheFingerFromWhereItWentDown_AndClamps()
        {
            var w = new WheelSteering();
            w.Press(At(-90f)); Assert.AreEqual(0f, w.AngleDegrees, "touching does not move the wheel");
            w.Drag(At(-30f)); Assert.AreEqual(60f, w.AngleDegrees, 0.01f); Assert.Greater(w.Value, 0f, "clockwise steers right");
            for (float a = 0f; a <= 270f; a += 30f) w.Drag(At(a));
            Assert.AreEqual(120f, w.AngleDegrees, 0.01f); Assert.AreEqual(1f, w.Value, 1e-4f);
            w.Drag(At(240f)); Assert.AreEqual(90f, w.AngleDegrees, 0.01f, "turning back answers at once");
        }

        [Test] public void Wheel_SpringsBackToZero_InAFifthOfASecond_WithEaseOut()
        {
            var w = new WheelSteering(); w.Press(At(0f)); w.Drag(At(100f)); w.Step(1f); Assert.AreEqual(100f, w.AngleDegrees, 0.01f, "held: it stays");
            w.Release(); w.Step(0.1f); Assert.AreEqual(12.5f, w.AngleDegrees, 0.01f, "most of the way in the first half");
            w.Step(0.1f); Assert.AreEqual(0f, w.AngleDegrees, 1e-4f); Assert.AreEqual(0f, w.Value);
        }

        [Test] public void WheelPad_KeepsItsFinger_IgnoresOthers_AndLightsTheRim()
        {
            var hud = MakeHud(); hud.SetControlScheme(ControlScheme.Wheel); var pad = hud.wheelPad;
            pad.PointerDown(4, At(0f));
            pad.PointerDown(5, At(90f)); pad.PointerMove(5, At(180f)); Assert.AreEqual(0f, pad.Value, "a second finger does nothing");
            pad.PointerMove(4, At(90f, 900f)); Assert.Greater(pad.Value, 0.7f, "far outside the circle still steers");
            Assert.AreEqual(-90f, Mathf.DeltaAngle(0f, pad.wheel.localEulerAngles.z), 0.1f, "the picture turns with it");
            pad.Step(0.06f); Assert.AreEqual(0.5f, pad.rim.color.a, 0.01f); pad.Step(0.06f); Assert.AreEqual(1f, pad.rim.color.a, 0.01f);
            pad.PointerUp(5); Assert.IsTrue(pad.IsHeld); pad.PointerUp(4); Assert.IsFalse(pad.IsHeld);
            pad.Step(0.3f); Assert.AreEqual(0f, pad.Value); Assert.IsFalse(pad.rim.enabled);
        }

        // ------------------------------------------------------------------ settings values
        [Test] public void NewProfile_IsArrows_AndAnOldSavedButtonsReadsAsArrows()
        {
            Assert.AreEqual(ControlScheme.Buttons, NewSettings().ControlScheme);
            Assert.AreEqual(0, (int)ControlScheme.Buttons, "the saved number of the old BUTTONS");
            Assert.AreEqual("ARROWS", SettingsScreen.ControlLabels[(int)ControlScheme.Buttons]);
            CollectionAssert.AreEqual(new[] { "ARROWS", "TILT", "WHEEL" }, SettingsScreen.ControlLabels);
        }

        // ------------------------------------------------------------------ HUD
        [Test] public void Hud_ShowsExactlyTheControlsOfTheScheme()
        {
            var hud = MakeHud();
            void Check(ControlScheme scheme, bool arrows, bool wheel, bool tilt)
            {
                hud.SetControlScheme(scheme);
                Assert.AreEqual(arrows, hud.steerLeftPad.gameObject.activeInHierarchy && hud.steerRightPad.gameObject.activeInHierarchy, scheme + " arrows");
                Assert.AreEqual(wheel, hud.wheelPad.gameObject.activeInHierarchy, scheme + " wheel");
                Assert.AreEqual(tilt, hud.recalibratePad.gameObject.activeInHierarchy && hud.tiltBar.gameObject.activeInHierarchy, scheme + " tilt");
                foreach (var p in new[] { hud.acceleratorPad, hud.brakePad, hud.handbrakePad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.hornPad, hud.cameraPad, hud.lightsPad }) Assert.IsTrue(p.gameObject.activeInHierarchy, scheme + " " + p.name);
            }
            Check(ControlScheme.Buttons, true, false, false); Check(ControlScheme.Tilt, false, false, true); Check(ControlScheme.Wheel, false, true, false);
        }

        static Rect World(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        static float Gap(Rect a, Rect b) => new Vector2(Mathf.Max(0f, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax)), Mathf.Max(0f, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax))).magnitude;

        /// <summary>PROMPT_57 (approved picture): the wheel is 440 wide and the hand brake 22 above it (PROMPT_78); RECALIBRATE sits close to the left indicator (PROMPT_64: 14 px, left of it, clear of the arc). Everything else keeps the 90 pixels.</summary>
        [Test] public void WheelAndRecalibrate_StayNinetyPixelsFromEverythingElse()
        {
            var hud = MakeHud();
            var others = new[] { hud.acceleratorPad, hud.brakePad, hud.handbrakePad, hud.indicatorLeftPad, hud.indicatorRightPad, hud.hornPad, hud.pausePad };
            foreach (var (scheme, control) in new[] { (ControlScheme.Wheel, (RectTransform)hud.wheelPad.transform), (ControlScheme.Tilt, (RectTransform)hud.recalibratePad.transform) })
            {
                hud.SetControlScheme(scheme);
                foreach (var p in others)
                {
                    float least = scheme == ControlScheme.Wheel && p == hud.handbrakePad ? 22f : scheme == ControlScheme.Tilt && p == hud.indicatorLeftPad ? 14f : 90f;
                    Assert.GreaterOrEqual(Gap(World(control), World((RectTransform)p.transform)), least - 0.1f, control.name + " - " + p.name);
                }
                Assert.GreaterOrEqual(Gap(World(control), World(hud.speedArc.rectTransform)), 17f - 0.1f, control.name + " - speedometer");
            }
            Assert.GreaterOrEqual(Gap(World((RectTransform)hud.wheelPad.transform), World(hud.speedArc.rectTransform)), 90f);
            Assert.AreEqual(440f, World((RectTransform)hud.wheelPad.transform).width, 0.5f); Assert.AreEqual(400f, hud.wheelPad.wheel.sizeDelta.x); Assert.AreEqual(92f, World((RectTransform)hud.recalibratePad.transform).width, 0.5f);
        }

        HudControls Bind(GameplayHud hud, FakeInput input, GameSettingsService settings, FakeSensor sensor)
        {
            var c = hud.GetComponent<HudControls>(); c.Bind(hud, input, settings); c.Sensor = sensor; return c;
        }

        [Test] public void Controls_EachSchemeDrivesTheCar_AndTheSensorIsOnOnlyForTiltWhileDriving()
        {
            var hud = MakeHud(); var input = new FakeInput(); var settings = NewSettings(); var sensor = new FakeSensor();
            var c = Bind(hud, input, settings, sensor);

            hud.steerRightPad.PointerDown(1); c.Step(1f, true); Assert.AreEqual(1f, input.Touch.Steering, 1e-4f); Assert.IsFalse(sensor.Active); hud.steerRightPad.PointerUp(1);

            settings.SetControlScheme(ControlScheme.Wheel);
            hud.wheelPad.PointerDown(1, At(0f)); hud.wheelPad.PointerMove(1, At(-61.5f)); hud.acceleratorPad.PointerDown(2);
            c.Step(0.5f, true); Assert.AreEqual(-0.5f, input.Touch.Steering, 1e-3f, "wheel as it is"); Assert.AreEqual(1f, input.Touch.Throttle, 1e-4f, "gas with the other thumb"); Assert.IsFalse(sensor.Active);
            hud.wheelPad.PointerUp(1); c.Step(0.25f, true); Assert.AreEqual(0f, input.Touch.Steering, 1e-4f); hud.acceleratorPad.PointerUp(2);

            settings.SetControlScheme(ControlScheme.Tilt);
            c.Step(0.02f, true); Assert.IsTrue(sensor.Active); Assert.AreEqual(0f, input.Touch.Steering, "the first reading is neutral");
            sensor.Reading = new Vector3(0.5f, -0.866f, 0f);   // 30 degrees to the right
            for (int i = 0; i < 50; i++) c.Step(0.02f, true);
            Assert.AreEqual(1f, input.Touch.Steering, 1e-3f); Assert.AreEqual(HudLayout.TiltTravel, hud.tiltMarker.anchoredPosition.x, 0.6f);

            GamePauseState.Paused = true; c.Step(0.02f, true); Assert.IsFalse(sensor.Active, "off while paused");
            GamePauseState.Paused = false; c.Step(0.02f, true); Assert.IsTrue(sensor.Active); Assert.AreEqual(30f, c.Tilt.NeutralDegrees, 0.1f, "resume takes a new neutral");
            for (int i = 0; i < 50; i++) c.Step(0.02f, true); Assert.AreEqual(0f, input.Touch.Steering, 1e-3f);

            sensor.Reading = new Vector3(0f, -1f, 0f); hud.recalibratePad.PointerDown(3); hud.recalibratePad.PointerUp(3);
            c.Step(0.02f, true); Assert.AreEqual(0f, c.Tilt.NeutralDegrees, 0.1f);

            settings.SetControlScheme(ControlScheme.Buttons); c.Step(0.02f, true); Assert.IsFalse(sensor.Active);
        }

        [Test] public void Tilt_WithoutASensor_IsZero_WithoutErrors()
        {
            var hud = MakeHud(); var input = new FakeInput(); var settings = NewSettings(); settings.SetControlScheme(ControlScheme.Tilt);
            var c = hud.GetComponent<HudControls>(); c.Bind(hud, input, settings);   // the real AccelerometerSensor: the Editor has none
            for (int i = 0; i < 5; i++) c.Step(0.02f, true);
            Assert.AreEqual(0f, input.Touch.Steering);
        }

        // ------------------------------------------------------------------ art
        [Test] public void WheelPicture_IsASpriteWithoutMipmaps_Astc6x6_Max768()
        {
            var path = AssetDatabase.GetAssetPath(GameplayHudArt.Load().wheel);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.AreEqual(TextureImporterType.Sprite, imp.textureType); Assert.IsFalse(imp.mipmapEnabled);
            var android = imp.GetPlatformTextureSettings("Android");
            Assert.IsTrue(android.overridden); Assert.AreEqual(TextureImporterFormat.ASTC_6x6, android.format); Assert.AreEqual(768, android.maxTextureSize);
        }

        // ------------------------------------------------------------------ sounds
        [Test] public void InterfaceSounds_AreTheKenneyClips_MonoDecompressOnLoad()
        {
            var lib = Resources.Load<SfxLibrary>(SfxLibrary.ResourceName);
            foreach (var (id, name) in new[] { (SfxId.UiClick, "kenney_click_001"), (SfxId.UiBack, "kenney_back_001"), (SfxId.UiConfirm, "kenney_confirmation_001"), (SfxId.UiToggle, "kenney_toggle_001"), (SfxId.UiError, "kenney_error_004"), (SfxId.UiOpen, "kenney_open_001"), (SfxId.UiClose, "kenney_close_001") })
            {
                var clip = lib.Get(id); Assert.IsNotNull(clip, id.ToString()); Assert.AreEqual(name, clip.name);
                var imp = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip));
                Assert.IsTrue(imp.forceToMono, name); Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, imp.defaultSampleSettings.loadType, name); Assert.AreEqual(AudioCompressionFormat.Vorbis, imp.defaultSampleSettings.compressionFormat, name);
            }
        }

        GameObject Button(string name, bool interactable = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); _made.Add(go);
            go.AddComponent<UIButton>().Interactable = interactable; return go;
        }

        static SfxId Role(GameObject go) { Assert.IsTrue(UiClickSound.TryRole(go, out var id), go.name); return id; }

        [Test] public void Roles_ByName_Disabled_AndComponent()
        {
            foreach (var n in new[] { "Back", "Close", "CreditsClose", "Cancel", "No" }) Assert.AreEqual(SfxId.UiBack, Role(Button(n)), n);
            foreach (var n in new[] { "Play", "Save", "Ok", "CreditsOk", "Claim", "Yes", "Confirm", "Accept", "Continue", "DoubleReward", "Select" }) Assert.AreEqual(SfxId.UiConfirm, Role(Button(n)), n);
            foreach (var n in new[] { "Retry", "Settings", "Next", "Prev", "Garage" }) Assert.AreEqual(SfxId.UiClick, Role(Button(n)), n);
            Assert.AreEqual(SfxId.UiToggle, Role(Button("SoundToggle")));
            Assert.AreEqual(SfxId.UiError, Role(Button("Play", false)), "a disabled button");
            var own = Button("Anything"); own.AddComponent<UiSound>().role = UiSoundRole.Confirm; Assert.AreEqual(SfxId.UiConfirm, Role(own));
            var silent = Button("Buy"); silent.AddComponent<UiSound>().role = UiSoundRole.Silent; Assert.IsFalse(UiClickSound.TryRole(silent, out _));
        }

        [Test] public void Roles_OnTheRealScreens_LockedModeSelectorAndHudPads()
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var settings = NewSettings(); var screen = SettingsScreen.Build(Theme(), host.transform); screen.Bind(settings, null, SettingsMode.Menu);
            Assert.AreEqual(SfxId.UiToggle, Role(screen.controls.hitAreas[1].gameObject), "another option");
            Assert.AreEqual(SfxId.UiClick, Role(screen.controls.hitAreas[0].gameObject), "the one already chosen");
            Assert.AreEqual(SfxId.UiToggle, Role(screen.vibrationToggle.gameObject));
            Assert.AreEqual(SfxId.UiConfirm, Role(screen.saveButton.gameObject)); Assert.AreEqual(SfxId.UiBack, Role(screen.backButton.gameObject));

            var card = Button("Card"); var view = card.AddComponent<ModeCardView>();
            typeof(ModeCardView).GetProperty("Locked").SetValue(view, true);
            Assert.AreEqual(SfxId.UiError, Role(card), "locked mode");
            var badge = Button("Badge"); var level = badge.AddComponent<LevelBadgeView>();   // a new badge is Locked
            Assert.AreEqual(LevelState.Locked, level.State); Assert.AreEqual(SfxId.UiError, Role(badge), "locked level");

            var hud = MakeHud();
            Assert.AreEqual(SfxId.UiClick, Role(hud.cameraPad.gameObject));
            Assert.IsFalse(UiClickSound.TryRole(hud.acceleratorPad.gameObject, out _)); Assert.IsFalse(UiClickSound.TryRole(hud.wheelPad.gameObject, out _), "the wheel is silent");
        }
    }
}
