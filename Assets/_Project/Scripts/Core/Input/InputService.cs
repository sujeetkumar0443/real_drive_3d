using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealDrive.Core
{
    /// <summary>
    /// Input System based driving input. Keyboard (WASD/arrows, Space) and gamepad (left stick, triggers,
    /// south button) work now; touch controls will push values through <see cref="SetTouchOverride"/>.
    /// Actions are created in code so no input asset is required.
    /// </summary>
    public sealed class InputService : IInputService, ITickable, IDisposable
    {
        readonly InputActionMap _map;
        readonly InputAction _steer, _throttle, _brake, _handbrake, _horn, _pause;
        readonly InputAction _shiftUp, _shiftDown, _toggleTransmission, _headlights, _leftIndicator, _rightIndicator, _hazards, _reset, _cycleCamera, _toggleTouch, _toggleReadout, _toggleEngine, _timeFaster, _timeSlower, _timePause, _timeDawn, _timeNoon, _timeSunset, _timeNight, _nextSpawn, _toggleProfiler, _cycleCar, _levelSkip, _levelComplete, _resetProgress, _moodDrop, _navDebug, _showLevelComplete, _showLevelFailed, _devMenu;
        DriveInput _touch;
        bool _touchActive;
        DriveCommands _pending;
        bool _pendingPause;

        public DriveInput Drive { get; private set; }
        public bool PausePressed { get; private set; }
        public DriveCommands Commands { get; private set; }

        public InputService()
        {
            _map = new InputActionMap("Drive");

            _steer = _map.AddAction("Steer", InputActionType.Value);
            _steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            _steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            _steer.AddBinding("<Gamepad>/leftStick/x");

            _throttle = _map.AddAction("Throttle", InputActionType.Value);
            _throttle.AddBinding("<Keyboard>/w");
            _throttle.AddBinding("<Keyboard>/upArrow");
            _throttle.AddBinding("<Gamepad>/rightTrigger");

            _brake = _map.AddAction("Brake", InputActionType.Value);
            _brake.AddBinding("<Keyboard>/s");
            _brake.AddBinding("<Keyboard>/downArrow");
            _brake.AddBinding("<Gamepad>/leftTrigger");

            _handbrake = _map.AddAction("Handbrake", InputActionType.Button);
            _handbrake.AddBinding("<Keyboard>/space");
            _handbrake.AddBinding("<Gamepad>/buttonSouth");

            _horn = _map.AddAction("Horn", InputActionType.Button);   // hold: key G (H stays the hazard lights)
            _horn.AddBinding("<Keyboard>/g");
            _horn.AddBinding("<Gamepad>/leftStickPress");

            _pause = _map.AddAction("Pause", InputActionType.Button);
            _pause.AddBinding("<Keyboard>/escape");
            _pause.AddBinding("<Gamepad>/start");

            _shiftUp = Button("ShiftUp", "<Keyboard>/e", "<Gamepad>/rightShoulder");
            _shiftDown = Button("ShiftDown", "<Keyboard>/q", "<Gamepad>/leftShoulder");
            _toggleTransmission = Button("ToggleTransmission", "<Keyboard>/t", "<Gamepad>/buttonNorth");
            _headlights = Button("Headlights", "<Keyboard>/l", "<Gamepad>/dpad/up");
            _leftIndicator = Button("LeftIndicator", "<Keyboard>/z", "<Gamepad>/dpad/left");
            _rightIndicator = Button("RightIndicator", "<Keyboard>/x", "<Gamepad>/dpad/right");
            _hazards = Button("Hazards", "<Keyboard>/h", "<Gamepad>/dpad/down");
            _reset = Button("ResetVehicle", "<Keyboard>/r", "<Gamepad>/buttonWest");
            _cycleCamera = Button("CycleCamera", "<Keyboard>/v", "<Gamepad>/rightStickPress");
            _toggleTouch = Button("ToggleTouchUi", "<Keyboard>/f1", null);
            _toggleReadout = Button("ToggleDevReadout", "<Keyboard>/f2", null);
            _toggleEngine = Button("ToggleEngine", "<Keyboard>/i", null);
            _timeFaster = Button("TimeFaster", "<Keyboard>/rightBracket", null);
            _timeSlower = Button("TimeSlower", "<Keyboard>/leftBracket", null);
            _timePause = Button("TimePause", "<Keyboard>/backslash", null);
            _timeDawn = Button("TimeDawn", "<Keyboard>/1", null);
            _timeNoon = Button("TimeNoon", "<Keyboard>/2", null);
            _timeSunset = Button("TimeSunset", "<Keyboard>/3", null);
            _timeNight = Button("TimeNight", "<Keyboard>/4", null);
            _nextSpawn = Button("NextSpawn", "<Keyboard>/n", null);
            _cycleCar = Button("CycleCar", "<Keyboard>/c", null);
            _levelSkip = Button("LevelSkip", "<Keyboard>/f5", null);
            _levelComplete = Button("LevelComplete", "<Keyboard>/f6", null);
            _resetProgress = Button("ResetProgress", "<Keyboard>/f7", null);
            _moodDrop = Button("MoodDrop", "<Keyboard>/f10", null);   // F8 = Level Complete debug screen
            _navDebug = Button("NavDebug", "<Keyboard>/f4", null);   // moved from F9 (F9 = Level Failed debug screen)
            _showLevelFailed = Button("ShowLevelFailed", "<Keyboard>/f9", null);
            _showLevelComplete = Button("ShowLevelComplete", "<Keyboard>/f8", null);
            _toggleProfiler = Button("ToggleProfiler", "<Keyboard>/f3", null);
            _devMenu = Button("ToggleDevMenu", "<Keyboard>/f11", null);   // the old developer pause menu (was on Esc)

            _map.Enable();
        }

        InputAction Button(string name, string key, string pad)
        {
            var a = _map.AddAction(name, InputActionType.Button);
            a.AddBinding(key);
            if (pad != null) a.AddBinding(pad);
            return a;
        }

        public void Tick(float unscaledDeltaTime) => Poll();

        /// <summary>Reads all actions now. Called every frame by GameServices; tests call it directly.</summary>
        public void Poll()
        {
            PausePressed = _pause.WasPressedThisFrame() || _pendingPause;
            _pendingPause = false;
            var c = DriveCommands.None;
            if (_shiftUp.WasPressedThisFrame()) c |= DriveCommands.ShiftUp;
            if (_shiftDown.WasPressedThisFrame()) c |= DriveCommands.ShiftDown;
            if (_toggleTransmission.WasPressedThisFrame()) c |= DriveCommands.ToggleTransmission;
            if (_headlights.WasPressedThisFrame()) c |= DriveCommands.ToggleHeadlights;
            if (_leftIndicator.WasPressedThisFrame()) c |= DriveCommands.LeftIndicator;
            if (_rightIndicator.WasPressedThisFrame()) c |= DriveCommands.RightIndicator;
            if (_hazards.WasPressedThisFrame()) c |= DriveCommands.Hazards;
            if (_reset.WasPressedThisFrame()) c |= DriveCommands.ResetVehicle;
            if (_cycleCamera.WasPressedThisFrame()) c |= DriveCommands.CycleCamera;
            if (_toggleTouch.WasPressedThisFrame()) c |= DriveCommands.ToggleTouchUi;
            if (_toggleReadout.WasPressedThisFrame()) c |= DriveCommands.ToggleDevReadout;
            if (_toggleEngine.WasPressedThisFrame()) c |= DriveCommands.ToggleEngine;
            if (_timeFaster.WasPressedThisFrame()) c |= DriveCommands.TimeFaster;
            if (_timeSlower.WasPressedThisFrame()) c |= DriveCommands.TimeSlower;
            if (_timePause.WasPressedThisFrame()) c |= DriveCommands.TimePause;
            if (_timeDawn.WasPressedThisFrame()) c |= DriveCommands.TimeDawn;
            if (_timeNoon.WasPressedThisFrame()) c |= DriveCommands.TimeNoon;
            if (_timeSunset.WasPressedThisFrame()) c |= DriveCommands.TimeSunset;
            if (_timeNight.WasPressedThisFrame()) c |= DriveCommands.TimeNight;
            if (_nextSpawn.WasPressedThisFrame()) c |= DriveCommands.NextSpawn;
            if (_cycleCar.WasPressedThisFrame()) c |= DriveCommands.CycleCar;
            if (_levelSkip.WasPressedThisFrame()) c |= DriveCommands.LevelSkip;
            if (_levelComplete.WasPressedThisFrame()) c |= DriveCommands.LevelComplete;
            if (_resetProgress.WasPressedThisFrame()) c |= DriveCommands.ResetProgress;
            if (_moodDrop.WasPressedThisFrame()) c |= DriveCommands.MoodDrop;
            if (_navDebug.WasPressedThisFrame()) c |= DriveCommands.NavDebug;
            if (_showLevelComplete.WasPressedThisFrame()) c |= DriveCommands.ShowLevelComplete;
            if (_showLevelFailed.WasPressedThisFrame()) c |= DriveCommands.ShowLevelFailed;
            if (_toggleProfiler.WasPressedThisFrame()) c |= DriveCommands.ToggleProfiler;
            if (_devMenu.WasPressedThisFrame()) c |= DriveCommands.ToggleDevMenu;
            c |= _pending;
            _pending = DriveCommands.None;
            Commands = c;
            var device = new DriveInput(_steer.ReadValue<float>(), _throttle.ReadValue<float>(),
                                        _brake.ReadValue<float>(), _handbrake.IsPressed(), _horn.IsPressed());
            Drive = _touchActive ? DriveInput.Merge(device, _touch) : device;
        }

        public void SetTouchOverride(DriveInput input) { _touch = input; _touchActive = true; }
        public void ClearTouchOverride() { _touchActive = false; }
        public void InjectCommands(DriveCommands commands) { _pending |= commands; }
        public void InjectPause() { _pendingPause = true; }

        public void Dispose()
        {
            _map.Disable();
            _map.Dispose();
        }
    }
}
