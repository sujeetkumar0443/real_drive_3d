using System;
using UnityEngine;

namespace RealDrive.Traffic
{
    [Serializable]
    public struct WheelVisual
    {
        public Transform pivot;      // steers (front wheels) - origin at the wheel centre
        public Transform spin;       // child that rolls about local X
        public float radius;
        public bool front;
    }

    /// <summary>Visual description of one traffic car prefab (built by TrafficCarBuilder from an imported model). Placeholder-free: only generic ids, no brand names.</summary>
    public sealed class TrafficCarModel : MonoBehaviour
    {
        public string modelId;
        public float length = 4.4f, width = 1.8f, height = 1.4f, wheelBase = 2.6f;
        public int triangles;
        public WheelVisual[] wheels = new WheelVisual[0];
        public Renderer paint;          // body paint (tinted per spawn with a MaterialPropertyBlock)
        public Renderer headLights;
        public Renderer brakeLights;
        public Renderer[] detailRenderers = new Renderer[0];   // wheels + lights: switched off beyond LOD 1
        public Renderer lod1;           // PROMPT_35: about 3,000 triangles, one mesh, shared paint material (25 m to about 85 m)
        public Renderer lod2;           // about 1,200 triangles, one mesh (to 150 m)
        public Material[] lodPaint = new Material[0];   // one shared material per TrafficPaint colour, used by lod1 and lod2
        public Renderer[] lod0Renderers = new Renderer[0];   // every renderer of the full model (switched off when LOD1/LOD2 is shown)
        public int lod1Triangles, lod2Triangles;
        public Renderer[] insideRenderers = new Renderer[0];   // interior, seats, dashboard, engine, suspension: switched off beyond 40 m (LOD 1)
    }
}
