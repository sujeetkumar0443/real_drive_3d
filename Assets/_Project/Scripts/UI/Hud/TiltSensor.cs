using UnityEngine;
using UnityEngine.InputSystem;

namespace RealDrive.UI
{
    public interface ITiltSensor
    {
        /// <summary>Switches the sensor on or off (off saves battery).</summary>
        void SetActive(bool on);
        /// <summary>False when there is no sensor or no reading.</summary>
        bool TryRead(out Vector3 acceleration);
    }

    /// <summary>The phone's accelerometer (new Input System). Without one (Editor, tests) it reads nothing and raises no errors.</summary>
    public sealed class AccelerometerSensor : ITiltSensor
    {
        Accelerometer _enabled;

        public void SetActive(bool on)
        {
            if (on)
            {
                var acc = Accelerometer.current;
                if (acc == null) return;
                if (!acc.enabled) InputSystem.EnableDevice(acc);
                _enabled = acc;
            }
            else if (_enabled != null)
            {
                if (_enabled.added && _enabled.enabled) InputSystem.DisableDevice(_enabled);
                _enabled = null;
            }
        }

        public bool TryRead(out Vector3 acceleration)
        {
            var acc = Accelerometer.current;
            acceleration = acc != null && acc.enabled ? acc.acceleration.ReadValue() : Vector3.zero;
            return acceleration != Vector3.zero;
        }
    }
}
