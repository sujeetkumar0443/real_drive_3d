using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Static description of one built player car prefab (written by PlayerCarBuilder): used by the camera framing, the dev car switch and the prefab tests.</summary>
    public sealed class PlayerCarInfo : MonoBehaviour
    {
        public string modelId;
        public string displayName;
        public float length = 4.4f, width = 1.8f, height = 1.4f, wheelBase = 2.6f;
        public int triangles;
        public int drawCalls;
        [Tooltip("Body paint colour (applied to a copy of the Paint materials).")]
        public Color paintColour = Color.white;
        public Renderer paint;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake() => ApplyPaint();

        public void SetPaint(Color c) { paintColour = c; ApplyPaint(); }

        Material[] _paintMats;

        // A property block would take the renderer out of the SRP batcher (one extra SetPass); the car owns copies of its paint materials instead.
        void ApplyPaint()
        {
            if (paint == null) return;
            if (_paintMats == null)
            {
                var shared = paint.sharedMaterials; _paintMats = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++) _paintMats[i] = shared[i] != null ? new Material(shared[i]) { name = shared[i].name + " (car)" } : null;
                paint.sharedMaterials = _paintMats;
            }
            foreach (var m in _paintMats) if (m != null) m.SetColor(BaseColorId, paintColour);
        }

        void OnDestroy() { if (_paintMats != null) foreach (var m in _paintMats) if (m != null) Destroy(m); }
    }
}
