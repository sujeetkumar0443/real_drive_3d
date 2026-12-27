using System;
using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Raises one event per significant collision (with a short cooldown) for sound and particle effects.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleImpactSensor : MonoBehaviour
    {
        [SerializeField] float cooldownSeconds = 0.12f;
        float _nextAllowed;

        public event Action<ImpactInfo> Impact;

        void OnCollisionEnter(Collision collision)
        {
            if (Time.time < _nextAllowed || Impact == null) return;
            float impulse = collision.impulse.magnitude;
            float strength = ImpactMapping.Strength01(impulse);
            if (strength <= 0f) return;

            _nextAllowed = Time.time + cooldownSeconds;
            ContactPoint cp = collision.GetContact(0);
            Impact.Invoke(new ImpactInfo { Impulse = impulse, Strength01 = strength, Point = cp.point, Normal = cp.normal });
        }
    }
}
