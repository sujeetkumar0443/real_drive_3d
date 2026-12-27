using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Put on a GameObject with a collider to tag its surface type. Registers itself so lookups never need GetComponent.</summary>
    [DisallowMultipleComponent, ExecuteAlways]
    public sealed class SurfaceMarker : MonoBehaviour
    {
        [SerializeField] SurfaceType surface = SurfaceType.Asphalt;
        static readonly Dictionary<EntityId, SurfaceMarker> Registry = new Dictionary<EntityId, SurfaceMarker>();
        Collider[] _colliders;

        public SurfaceType Surface { get => surface; set => surface = value; }

        void OnEnable()
        {
            _colliders = GetComponents<Collider>();
            foreach (var c in _colliders) Registry[c.GetEntityId()] = this;
        }

        void OnDisable()
        {
            if (_colliders == null) return;
            foreach (var c in _colliders) if (c != null) Registry.Remove(c.GetEntityId());
        }

        internal static bool TryGet(Collider c, out SurfaceType s)
        {
            if (Registry.TryGetValue(c.GetEntityId(), out var m) && m != null) { s = m.surface; return true; }
            s = SurfaceType.Asphalt; return false;
        }
    }
}
