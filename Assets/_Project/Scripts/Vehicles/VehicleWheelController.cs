using RealDrive.Core;
using System;
using UnityEngine;

namespace RealDrive.Vehicles
{
    public enum WheelPosition { FrontLeft = 0, FrontRight = 1, RearLeft = 2, RearRight = 3 }

    /// <summary>One wheel: physics collider + separate visual transform (origin at wheel centre).</summary>
    [Serializable]
    public class WheelSlot
    {
        public WheelPosition position;
        public WheelCollider collider;
        public Transform visual;

        [NonSerialized] public Vector3 localPosition;
        [NonSerialized] public float rpm;
        [NonSerialized] public float spinAngle;
        [NonSerialized] public float steerAngle;
        [NonSerialized] public float forwardSlip;
        [NonSerialized] public float sidewaysSlip;
        [NonSerialized] public bool grounded;
        [NonSerialized] public SurfaceType surface;
        [NonSerialized] public float surfaceGrip = 1f;
        [NonSerialized] public Vector3 contactPoint;
        [NonSerialized] public Vector3 contactNormal;

        public bool IsFront => position == WheelPosition.FrontLeft || position == WheelPosition.FrontRight;
    }

    /// <summary>
    /// Applies motor torque, brakes, steering and friction to the four WheelColliders, and moves the visual wheels.
    /// Physics runs in FixedUpdate; visuals are updated separately every rendered frame from the last physics sample.
    /// </summary>
    public sealed class VehicleWheelController
    {
        const float SlipThreshold = 0.35f;
        readonly CarDefinition _d;
        readonly WheelSlot[] _w;
        readonly Transform _body;

        public WheelSlot[] Wheels => _w;
        public float MaxForwardSlip { get; private set; }
        public float MaxSidewaysSlip { get; private set; }
        public int GroundedCount { get; private set; }

        public VehicleWheelController(CarDefinition definition, WheelSlot[] slots, Transform body)
        {
            _d = definition; _w = slots; _body = body;
        }

        public void Configure(VehicleSuspension suspension)
        {
            foreach (var s in _w)
            {
                var c = s.collider;
                c.radius = _d.wheelRadius;
                c.mass = _d.wheelMass;
                c.wheelDampingRate = _d.wheelDampingRate;
                suspension.Configure(c);
                ApplyFriction(s, 0f);
                c.motorTorque = 0f;
                c.brakeTorque = 0f;
            }
        }

        void ApplyFriction(WheelSlot s, float handbrake)
        {
            float grip = (s.IsFront ? _d.frontGrip : _d.rearGrip) * s.surfaceGrip;
            float side = grip;
            if (!s.IsFront) side *= Mathf.Lerp(1f, _d.handbrakeSidewaysGrip, handbrake);
            s.collider.forwardFriction = _d.forwardFriction.ToCurve(grip);
            s.collider.sidewaysFriction = _d.sidewaysFriction.ToCurve(side);
        }

        float DriveShare(WheelSlot s)
        {
            switch (_d.drivetrain)
            {
                case DrivetrainType.RWD: return s.IsFront ? 0f : 0.5f;
                case DrivetrainType.FWD: return s.IsFront ? 0.5f : 0f;
                default: return s.IsFront ? _d.awdFrontSplit * 0.5f : (1f - _d.awdFrontSplit) * 0.5f;
            }
        }

        /// <summary>Weighted average |rpm| of the driven wheels.</summary>
        public float DrivenWheelRpm()
        {
            float sum = 0f, weight = 0f;
            foreach (var s in _w)
            {
                float share = DriveShare(s);
                if (share <= 0f) continue;
                sum += Mathf.Abs(s.collider.rpm) * share;
                weight += share;
            }
            return weight > 0f ? sum / weight : 0f;
        }

        public void Apply(float totalWheelTorque, float throttle, float brakeFront, float brakeRear,
                          float steerLeftDeg, float steerRightDeg, float handbrake)
        {
            foreach (var s in _w)
            {
                var c = s.collider;
                float torque = totalWheelTorque * DriveShare(s);

                if (_d.tractionControl > 0f && throttle > 0.05f && handbrake < 0.1f && torque != 0f && c.GetGroundHit(out WheelHit hit))
                {
                    float excess = Mathf.Clamp01((Mathf.Abs(hit.forwardSlip) - SlipThreshold) / 0.3f);
                    torque *= 1f - _d.tractionControl * excess;
                }
                c.motorTorque = torque;
                c.brakeTorque = s.IsFront ? brakeFront : brakeRear;

                if (s.IsFront)
                    c.steerAngle = s.position == WheelPosition.FrontLeft ? steerLeftDeg : steerRightDeg;
                ApplyFriction(s, handbrake);
            }
        }

        /// <summary>Reads slip/rpm/pose after the physics step (call from FixedUpdate).</summary>
        public void Sample()
        {
            MaxForwardSlip = 0f; MaxSidewaysSlip = 0f; GroundedCount = 0;
            foreach (var s in _w)
            {
                var c = s.collider;
                c.GetWorldPose(out Vector3 p, out _);
                s.localPosition = _body.InverseTransformPoint(p);
                s.rpm = c.rpm;
                s.steerAngle = c.steerAngle;
                s.grounded = c.GetGroundHit(out WheelHit hit);
                if (s.grounded)
                {
                    s.surface = SurfaceLookup.FromCollider(hit.collider);
                    s.surfaceGrip = SurfaceProperties.Grip(s.surface);
                    s.contactPoint = hit.point;
                    s.contactNormal = hit.normal;
                    s.forwardSlip = hit.forwardSlip;
                    s.sidewaysSlip = hit.sidewaysSlip;
                    GroundedCount++;
                    MaxForwardSlip = Mathf.Max(MaxForwardSlip, Mathf.Abs(hit.forwardSlip));
                    MaxSidewaysSlip = Mathf.Max(MaxSidewaysSlip, Mathf.Abs(hit.sidewaysSlip));
                }
                else { s.forwardSlip = 0f; s.sidewaysSlip = 0f; }
            }
        }

        /// <summary>Moves/rotates visual wheels from the latest sample (call every rendered frame).</summary>
        public void UpdateVisuals(float dt)
        {
            foreach (var s in _w)
            {
                if (s.visual == null) continue;
                s.spinAngle = Mathf.Repeat(s.spinAngle + s.rpm * 6f * dt, 360f);
                s.visual.position = _body.TransformPoint(s.localPosition);
                s.visual.rotation = _body.rotation * Quaternion.Euler(0f, s.steerAngle, 0f) * Quaternion.Euler(s.spinAngle, 0f, 0f);
            }
        }
    }
}
