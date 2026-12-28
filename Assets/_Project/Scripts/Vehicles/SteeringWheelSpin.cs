using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>PROMPT_80: turns the model's own steering wheel about its column with the front wheels.</summary>
    public sealed class SteeringWheelSpin : MonoBehaviour
    {
        public const float Ratio = 4f, MaxAngle = 135f;
        [SerializeField] Transform wheel;
        [SerializeField] Vector3 axis = Vector3.forward;
        VehicleController _car;

        public Transform Wheel => wheel;
        public Vector3 Axis => axis;
        public void Configure(Transform t, Vector3 column) { wheel = t; axis = column; }

        /// <summary>Right steering (positive) turns the wheel clockwise as the driver sees it, looking along +axis.</summary>
        public static float Angle(float steerAngle) => -Mathf.Clamp(steerAngle * Ratio, -MaxAngle, MaxAngle);

        void Awake() => _car = GetComponent<VehicleController>();

        void LateUpdate()
        {
            if (wheel != null && _car != null) wheel.localRotation = Quaternion.AngleAxis(Angle(_car.Telemetry.SteerAngle), axis);
        }
    }
}
