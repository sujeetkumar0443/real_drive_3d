using RealDrive.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// On-screen driving controls (landscape): steer left/right buttons or tilt, gas, brake, handbrake and
    /// lights / camera / reset / pause buttons. Everything feeds <see cref="IInputService"/> only.
    /// Visible on mobile devices, or in the Editor / development builds when the debug toggle is on (F1).
    /// Placeholder styling: flat coloured buttons with text labels.
    /// </summary>
    public sealed class TouchControlsView : MonoBehaviour
    {
        static readonly Color Idle = new Color(0.1f, 0.1f, 0.12f, 0.55f);
        static readonly Color Held = new Color(0.18f, 0.45f, 0.85f, 0.85f);
        static readonly Color Danger = new Color(0.55f, 0.1f, 0.1f, 0.6f);

        IInputService _input;
        IGameSettings _settings;
        readonly TouchDriveMapper _mapper = new TouchDriveMapper();
        Canvas _canvas;
        GameObject _steerButtons;
        HoldButton _left, _right, _gas, _brake, _handbrake;
        readonly TiltFilter _tilt = new TiltFilter();
        bool _wasShown;

        public bool IsShown => _canvas != null && _canvas.enabled;

        public void Initialize(IInputService input, IGameSettings settings)
        {
            _input = input; _settings = settings;
            Build();
        }

        void Build()
        {
            _canvas = UiFactory.CreateCanvas("TouchControls", 10, transform);
            var safe = UiFactory.CreateSafeArea(_canvas);

            // Steering (bottom-left)
            _steerButtons = UiFactory.CreateRect("SteerButtons", safe).gameObject;
            UiFactory.Stretch((RectTransform)_steerButtons.transform);
            _left = CreateHold("SteerLeft", _steerButtons.transform, "<", new Vector2(0, 0), new Vector2(0, 0), new Vector2(40, 40), new Vector2(230, 230), Idle);
            _right = CreateHold("SteerRight", _steerButtons.transform, ">", new Vector2(0, 0), new Vector2(0, 0), new Vector2(300, 40), new Vector2(230, 230), Idle);

            // Pedals (bottom-right): gas far right, brake next to it, handbrake above the brake
            _gas = CreateHold("Gas", safe, "GAS", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 40), new Vector2(210, 340), new Color(0.1f, 0.35f, 0.15f, 0.55f));
            _brake = CreateHold("Brake", safe, "BRAKE", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-270, 40), new Vector2(210, 240), new Color(0.4f, 0.1f, 0.1f, 0.55f));
            _handbrake = CreateHold("Handbrake", safe, "HAND\nBRAKE", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-270, 300), new Vector2(210, 100), Danger);

            // Top-right action buttons
            CreateTap("Lights", safe, "LIGHTS", -40 - 3 * 150, DriveCommands.ToggleHeadlights);
            CreateTap("Camera", safe, "CAM", -40 - 2 * 150, DriveCommands.CycleCamera);
            CreateTap("Reset", safe, "RESET", -40 - 150, DriveCommands.ResetVehicle);
            var pause = CreateTapRaw("Pause", safe, "II", -40);
            pause.onClick.AddListener(() => _input.InjectPause());

            _canvas.enabled = false;
        }

        HoldButton CreateHold(string name, Transform parent, string label, Vector2 anchor, Vector2 pivot, Vector2 offset, Vector2 size, Color idle)
        {
            var img = UiFactory.CreateImage(name, parent, idle);
            UiFactory.Place(img.rectTransform, anchor, pivot, offset, size);
            var hb = img.gameObject.AddComponent<HoldButton>();
            hb.Setup(img, idle, Held);
            var text = UiFactory.CreateText("Label", img.transform, label, 36, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            UiFactory.Stretch(text.rectTransform);
            return hb;
        }

        Button CreateTapRaw(string name, Transform parent, string label, float xFromRight)
        {
            var b = UiFactory.CreateButton(name, parent, label, Vector2.zero, new Vector2(130, 100), null);
            UiFactory.Place(b.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(xFromRight, -30), new Vector2(130, 100));
            b.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.12f, 0.6f);
            b.GetComponentInChildren<Text>().fontSize = 28;
            return b;
        }

        void CreateTap(string name, Transform parent, string label, float xFromRight, DriveCommands command)
        {
            var b = CreateTapRaw(name, parent, label, xFromRight);
            b.onClick.AddListener(() => _input.InjectCommands(command));
        }

        void Update()
        {
            if (_canvas == null) return;
            bool allowed = Application.isEditor || Debug.isDebugBuild;
            bool show = Application.isMobilePlatform || (allowed && _settings.DebugTouchUi);
            _canvas.enabled = show;

            if (!show)
            {
                if (_wasShown) { _input.ClearTouchOverride(); _mapper.Reset(); _wasShown = false; }
                return;
            }
            _wasShown = true;

            bool tilt = _settings.ControlScheme == ControlScheme.Tilt;
            if (_steerButtons.activeSelf == tilt) _steerButtons.SetActive(!tilt);

            float dt = Time.unscaledDeltaTime;
            float tiltSteer = tilt ? ReadTilt(dt) : 0f;
            var drive = _mapper.Step(dt, _left.IsHeld, _right.IsHeld, _gas.IsHeld, _brake.IsHeld, _handbrake.IsHeld,
                                     tiltSteer, _settings.ControlScheme, _settings.SteeringSensitivity);
            _input.SetTouchOverride(drive);
        }

        float ReadTilt(float dt)
        {
            var acc = Accelerometer.current;
            if (acc == null) return 0f;
            if (!acc.enabled) InputSystem.EnableDevice(acc);
            return _tilt.Step(dt, acc.acceleration.ReadValue(), Screen.orientation, InputSystem.settings.compensateForScreenOrientation);
        }

        void OnDisable()
        {
            if (_input != null) _input.ClearTouchOverride();
        }
    }
}
