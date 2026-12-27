using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealDrive.UI
{
    /// <summary>
    /// Turns the HUD pads into driving input. Every frame (unscaled time, so a paused game keeps a clean state) it reads the held state of the pads, runs the existing <see cref="TouchDriveMapper"/> (smooth steering ramp with the
    /// Settings sensitivity, pedal ramps) and gives the result to <see cref="IInputService.SetTouchOverride"/>, which merges it with keyboard / gamepad exactly like the old touch buttons. Every pad tracks its own finger ids (<see cref="HudPad"/>),
    /// so steering + accelerator + brake can be held together. Tap pads send the same one-shot commands as the keyboard (camera V, headlights L, indicators Z / X); PAUSE calls <see cref="PauseFlow.Toggle"/> like Esc.
    /// ARROWS (<c>Buttons</c>) steers with the two pads, WHEEL with <see cref="WheelPad"/>, TILT with the accelerometer (not verified on a device). Only the source differs: all three go through <see cref="TouchDriveMapper"/>.
    /// The sensor is on only while TILT is chosen and the drive is running (not paused); the neutral tilt is taken when the drive starts (also at GO) and when it resumes.
    /// </summary>
    public sealed class HudControls : MonoBehaviour
    {
        public GameplayHud hud;
        IInputService _input;
        IGameSettings _settings;
        readonly TouchDriveMapper _mapper = new TouchDriveMapper();
        readonly IndicatorLogic _indicators = new IndicatorLogic();
        VehicleController _car;
        CameraMode _lastCamera;
        ControlScheme _shownScheme = (ControlScheme)(-1);
        bool _bound, _wasPaused;
        int _lastCountdown = int.MinValue;
        readonly TiltFilter _tilt = new TiltFilter();
        ITiltSensor _sensor = new AccelerometerSensor();

        public TiltFilter Tilt => _tilt;
        /// <summary>The accelerometer; tests give their own.</summary>
        public ITiltSensor Sensor { get => _sensor; set { _sensor.SetActive(false); _sensor = value; } }

        public TouchDriveMapper Mapper => _mapper;
        public IndicatorLogic Indicators => _indicators;
        public DriveInput LastDrive { get; private set; }

        public void SetCar(VehicleController car) { _car = car; _indicators.Set(CarSide(car)); _tilt.Calibrate(); }

        public void Bind(GameplayHud hud, IInputService input, IGameSettings settings)
        {
            if (_bound) Unbind();
            this.hud = hud; _input = input; _settings = settings; _bound = true;
            if (hud == null) return;
            hud.pausePad.Tapped += OnPause;
            hud.cameraPad.Tapped += OnCamera;
            hud.lightsPad.Tapped += OnLights;
            hud.indicatorLeftPad.Tapped += OnLeft;
            hud.indicatorRightPad.Tapped += OnRight;
            if (hud.recalibratePad != null) hud.recalibratePad.Tapped += Recalibrate;
            _tilt.Calibrate();
            if (settings != null) { _lastCamera = settings.CameraMode; settings.Changed += OnSettingsChanged; hud.SetControlScheme(settings.ControlScheme); _shownScheme = settings.ControlScheme; }
        }

        void Unbind()
        {
            if (hud != null)
            {
                hud.pausePad.Tapped -= OnPause; hud.cameraPad.Tapped -= OnCamera; hud.lightsPad.Tapped -= OnLights;
                hud.indicatorLeftPad.Tapped -= OnLeft; hud.indicatorRightPad.Tapped -= OnRight;
                if (hud.recalibratePad != null) hud.recalibratePad.Tapped -= Recalibrate;
            }
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
            _bound = false;
        }

        void OnDestroy() { _sensor.SetActive(false); if (_bound) Unbind(); if (_input != null) _input.ClearTouchOverride(); }
        void OnDisable() { _sensor.SetActive(false); _tilt.Calibrate(); if (_input != null) _input.ClearTouchOverride(); _mapper.Reset(); }

        /// <summary>The phone's tilt right now becomes "straight ahead".</summary>
        public void Recalibrate() => _tilt.Calibrate();

        // ------------------------------------------------------------------ taps
        void OnPause() { if (!PauseFlow.Toggle() && _input != null) _input.InjectPause(); }
        void OnCamera() { if (_input != null) _input.InjectCommands(DriveCommands.CycleCamera); }   // ChaseCamera cycles; the toast follows the settings change
        void OnLights() { if (_input != null) _input.InjectCommands(DriveCommands.ToggleHeadlights); }
        void OnLeft() => TapIndicator(IndicatorSide.Left);
        void OnRight() => TapIndicator(IndicatorSide.Right);

        void TapIndicator(IndicatorSide side)
        {
            if (_input == null) return;
            _input.InjectCommands(side == IndicatorSide.Left ? DriveCommands.LeftIndicator : DriveCommands.RightIndicator);   // the car toggles this side and cancels the other
            _indicators.Tap(side);
        }

        void OnSettingsChanged()
        {
            if (_settings == null) return;
            if (_settings.CameraMode != _lastCamera) { _lastCamera = _settings.CameraMode; if (hud != null) hud.ShowToast(HudMath.CameraName(_lastCamera)); }
            if (hud != null && _settings.ControlScheme != _shownScheme) { _shownScheme = _settings.ControlScheme; hud.SetControlScheme(_shownScheme); _tilt.Calibrate(); _mapper.Reset(); }
        }

        static IndicatorSide CarSide(VehicleController c) => c == null ? IndicatorSide.Off : c.LeftIndicator ? IndicatorSide.Left : c.RightIndicator ? IndicatorSide.Right : IndicatorSide.Off;

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            if (!_bound || hud == null || _input == null) return;
            float dt = Time.unscaledDeltaTime;
            Step(dt, true);
        }

        /// <summary>One frame of control logic (also called by the tests with a fake clock). `readTilt` = use the tilt sensor when the scheme is Tilt.</summary>
        public DriveInput Step(float dt, bool readTilt)
        {
            var scheme = HudMath.EffectiveScheme(_settings != null ? _settings.ControlScheme : ControlScheme.Buttons);
            bool steerPads = scheme == ControlScheme.Buttons;
            float analog = 0f;
            if (scheme == ControlScheme.Wheel && hud.wheelPad != null) { hud.wheelPad.Step(dt); analog = hud.wheelPad.Value; }
            analog = StepTilt(dt, scheme == ControlScheme.Tilt && readTilt, analog);
            float sens = _settings != null ? _settings.SteeringSensitivity : 1f;
            var drive = _mapper.Step(dt, steerPads && hud.steerLeftPad.IsHeld, steerPads && hud.steerRightPad.IsHeld, hud.acceleratorPad.IsHeld, hud.brakePad.IsHeld, hud.handbrakePad.IsHeld, analog, scheme, sens, hud.hornPad.IsHeld);
            LastDrive = drive;
            _input.SetTouchOverride(drive);
            if (scheme == ControlScheme.Tilt) hud.SetTiltIndicator(drive.Steering);
            UpdateIndicators(dt);
            return drive;
        }

        float StepTilt(float dt, bool wanted, float otherwise)
        {
            bool paused = GamePauseState.Paused;
            if (_wasPaused && !paused) _tilt.Calibrate();   // resumed: the phone may be held differently now
            _wasPaused = paused;
            int countdown = hud.Countdown;
            if (countdown == 0 && _lastCountdown != 0) _tilt.Calibrate();   // GO: the drive starts
            _lastCountdown = countdown;
            _sensor.SetActive(wanted && !paused);
            if (!wanted || paused || !_sensor.TryRead(out var acceleration)) return otherwise;
            return _tilt.Step(dt, acceleration, Screen.orientation, InputSystem.settings.compensateForScreenOrientation);
        }

        void UpdateIndicators(float dt)
        {
            if (_car != null) _indicators.Set(CarSide(_car));
            else return;
            // blink: the same function as the car's lights, so the pad and the real lamps flash together (0.5 s on / 0.5 s off)
            bool blink = VehicleLightLogic.BlinkOn(Time.time, VehicleLights.IndicatorHz);
            bool hazards = _car.Hazards;
            hud.SetIndicatorGlow((_car.LeftIndicator || hazards) && blink, (_car.RightIndicator || hazards) && blink);
            hud.SetHeadlights(_car.HeadlightsOn);
            if (_indicators.Step(dt, Steering01()))
                _input.InjectCommands(_car.LeftIndicator ? DriveCommands.LeftIndicator : DriveCommands.RightIndicator);   // switch the same side off again
        }

        float Steering01()
        {
            var d = LastDrive;
            return d.Steering;
        }
    }
}
