using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Distance based LOD / culling for the map chunks (building detail -> flat boxes -> nothing, props and roads cut off by distance).
    /// Checked a few times per second, no allocations.</summary>
    public sealed class MapLodController : MonoBehaviour
    {
        public float NearDistance => nearDistance; public float FarDistance => farDistance; public float PropDistance => propDistance; public float RoadDistance => roadDistance; public float ShadowDistance => shadowDistance;
        [SerializeField] MapChunk[] chunks = Array.Empty<MapChunk>();
        [SerializeField] float nearDistance = 150f;
        [SerializeField] float farDistance = 380f;
        [SerializeField] float propDistance = 120f;
        [SerializeField] float roadDistance = 380f;
        [SerializeField, Tooltip("Building chunks further than this (m) from the camera do not cast shadows.")] float shadowDistance = 90f;
        [SerializeField] float interval = 0.25f;
        [SerializeField, Tooltip("Optional; defaults to Camera.main.")] Transform observer;
        float _next;

        public void Configure(MapChunk[] list) { chunks = list; }

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Apply();
        }

        public void Apply()
        {
            Vector3 p;
            if (observer != null) p = observer.position;
            else { var cam = Camera.main; if (cam == null) return; p = cam.transform.position; }
            foreach (var c in chunks)
                if (c != null) c.ApplyLod(c.DistanceTo(p), nearDistance, farDistance, propDistance, roadDistance, shadowDistance);
        }
    }
}
