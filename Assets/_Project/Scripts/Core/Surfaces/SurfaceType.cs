using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>What a collider is made of, as far as driving is concerned.</summary>
    public enum SurfaceType { Asphalt = 0, Grass = 1, Dirt = 2, Concrete = 3 }

    /// <summary>Per-surface driving numbers. Grip scales the WheelCollider friction stiffness; the vehicle effects
    /// phase can also use the colours / skid flags for smoke and marks.</summary>
    public static class SurfaceProperties
    {
        public static float Grip(SurfaceType s)
        {
            switch (s)
            {
                case SurfaceType.Grass: return 0.55f;
                case SurfaceType.Dirt: return 0.7f;
                case SurfaceType.Concrete: return 0.95f;
                default: return 1f;
            }
        }

        /// <summary>Extra rolling resistance factor (grass drags more than asphalt).</summary>
        public static float RollingResistance(SurfaceType s)
        {
            switch (s)
            {
                case SurfaceType.Grass: return 3.0f;
                case SurfaceType.Dirt: return 2.0f;
                default: return 1f;
            }
        }

        /// <summary>True when sliding leaves a visible skid mark (asphalt/concrete); loose surfaces make dust instead.</summary>
        public static bool LeavesSkidMarks(SurfaceType s) => s == SurfaceType.Asphalt || s == SurfaceType.Concrete;
    }

    /// <summary>Surface type lookup for vehicle code: by collider (what a wheel touches) or by world position.</summary>
    public static class SurfaceLookup
    {
        /// <summary>Surface of a collider. Unmarked colliders (props, the old test ground) count as asphalt.</summary>
        public static SurfaceType FromCollider(Collider c)
        {
            if (c == null) return SurfaceType.Asphalt;
            SurfaceMarker.TryGet(c, out var s);
            return s;
        }

        /// <summary>Casts straight down at the position; returns false when nothing is below (surface = Asphalt then).</summary>
        public static bool AtPosition(Vector3 worldPos, out SurfaceType surface, float rayStartHeight = 3f, float maxDistance = 20f)
        {
            if (Physics.Raycast(worldPos + Vector3.up * rayStartHeight, Vector3.down, out RaycastHit hit, maxDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                surface = FromCollider(hit.collider);
                return true;
            }
            surface = SurfaceType.Asphalt;
            return false;
        }
    }
}
