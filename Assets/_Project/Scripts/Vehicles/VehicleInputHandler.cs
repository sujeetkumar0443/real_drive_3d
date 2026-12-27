using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// The only place the vehicle reads input. Uses IInputService (never the Input System directly) and latches
    /// one-shot commands in Update so FixedUpdate cannot miss them.
    /// </summary>
    public sealed class VehicleInputHandler : MonoBehaviour
    {
        IInputService _service;
        DriveCommands _latched;

        public DriveInput Current { get; private set; }
        public bool HasSource => _service != null;

        void Awake()
        {
            if (GameServices.Instance != null && GameServices.Instance.TryGet(out IInputService s)) _service = s;
            if (_service == null) Debug.LogWarning("[VehicleInputHandler] No IInputService available; the car will not respond.", this);
        }

        /// <summary>Overrides the input source (tests, AI, replay).</summary>
        public void SetSource(IInputService service) => _service = service;

        void Update()
        {
            if (_service == null) return;
            if (GamePauseState.Paused) { Current = default; return; }   // pause screen open: no driving input, no latched commands
            Current = _service.Drive;
            _latched |= _service.Commands;
        }

        public DriveCommands ConsumeCommands()
        {
            var c = _latched;
            _latched = DriveCommands.None;
            return c;
        }
    }
}
