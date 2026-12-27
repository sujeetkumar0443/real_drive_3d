using System;
using UnityEngine;

namespace RealDrive.Passengers
{
    /// <summary>
    /// PROMPT_45/46: the hinged passenger doors of a player car (clean panels laid on the car's side by CarDoorBuilder). Both doors are inactive while shut, so a parked or driving car
    /// draws exactly what it drew before. No collider, nothing allocated per frame.
    /// </summary>
    public sealed class CarDoors : MonoBehaviour
    {
        public const float OpenDeg = 60f;

        [Serializable] public struct Part { public MeshRenderer door; public Renderer source; public int[] materials; }
        [Serializable] public class Side { public Transform pivot; public GameObject opening; public Part[] parts; public float halfWidth; }

        public Side right = new Side(), left = new Side();
        public float rearZ, frontZ, floorY;
        [Header("Rear seat (PROMPT_64, written by PassengerSeatFitter from the real roof shape)")]
        public bool seatBaked;
        [Tooltip("Right-hand seat: x, height of the soles, z (car space). The left seat is the mirror image.")] public Vector3 seat;
        public float seatFit = 1f, seatLean;

        MaterialPropertyBlock _block;

        Side Of(float side) => side >= 0f ? right : left;
        Vector3 At(float side, float out_, float z) => new Vector3(Mathf.Sign(side) * (Of(side).halfWidth + out_), floorY, z);

        /// <summary>Car space: beside the opening, behind the swing of the door.</summary>
        public Vector3 Stand(float side) => At(side, 0.62f, rearZ - 0.2f);
        /// <summary>Car space: on the threshold of the opening (still just outside the body, so the legs do not cut through it).</summary>
        public Vector3 Inside(float side) => At(side, 0.12f, rearZ + 0.35f);
        /// <summary>Car space: clear of the open door, the way off starts here.</summary>
        public Vector3 Clear(float side) => At(side, 1.3f, rearZ);

        /// <param name="open">0 shut, 1 fully open (eased here).</param>
        public void SetOpen(float side, float open)
        {
            var s = Of(side);
            if (s.pivot == null) return;
            bool on = open > 0.001f;
            if (s.pivot.gameObject.activeSelf != on)
            {
                if (on) Dress(s);
                s.pivot.gameObject.SetActive(on);
                if (s.opening != null) s.opening.SetActive(on);
            }
            if (on) s.pivot.localRotation = Quaternion.Euler(0f, -Mathf.Sign(side) * OpenDeg * Mathf.SmoothStep(0f, 1f, open), 0f);
        }

        /// <summary>The panel takes the materials and property blocks the body has now (the Garage paint).</summary>
        void Dress(Side s)
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var p in s.parts)
            {
                if (p.door == null || p.source == null) continue;
                var from = p.source.sharedMaterials; var mats = new Material[p.materials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = from[Mathf.Min(p.materials[i], from.Length - 1)];
                p.door.sharedMaterials = mats;
                p.source.GetPropertyBlock(_block); p.door.SetPropertyBlock(_block);
                for (int i = 0; i < mats.Length; i++) { p.source.GetPropertyBlock(_block, p.materials[i]); if (!_block.isEmpty) p.door.SetPropertyBlock(_block, i); }
            }
        }
    }
}
