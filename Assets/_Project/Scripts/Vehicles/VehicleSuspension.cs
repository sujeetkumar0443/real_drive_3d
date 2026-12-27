using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Spring/damper set-up on the WheelColliders plus anti-roll bars per axle.</summary>
    public sealed class VehicleSuspension
    {
        readonly CarDefinition _d;
        public VehicleSuspension(CarDefinition definition) { _d = definition; }

        public void Configure(WheelCollider w)
        {
            w.suspensionDistance = _d.suspensionTravel;
            w.suspensionSpring = new JointSpring
            {
                spring = _d.springRate,
                damper = _d.damperRate,
                targetPosition = _d.suspensionTargetPosition,
            };
        }

        /// <summary>Force applied upwards to the left wheel (negated for the right). Positive when the left is more extended.</summary>
        public static float AntiRollForce(float travelLeft, float travelRight, float stiffness)
            => (travelLeft - travelRight) * stiffness;

        /// <summary>Suspension travel 0 (compressed) .. 1 (fully extended); 1 if airborne.</summary>
        static float Travel(WheelCollider w, out bool grounded)
        {
            grounded = w.GetGroundHit(out WheelHit hit);
            if (!grounded) return 1f;
            return Mathf.Clamp01((-w.transform.InverseTransformPoint(hit.point).y - w.radius) / w.suspensionDistance);
        }

        public void ApplyAntiRoll(Rigidbody body, WheelCollider left, WheelCollider right, float stiffness)
        {
            float tl = Travel(left, out bool gl);
            float tr = Travel(right, out bool gr);
            float force = AntiRollForce(tl, tr, stiffness);
            if (gl) body.AddForceAtPosition(left.transform.up * -force, left.transform.position);
            if (gr) body.AddForceAtPosition(right.transform.up * force, right.transform.position);
        }
    }
}
