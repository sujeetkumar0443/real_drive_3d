using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// Keeps a 1920x1080 design layout inside any screen shape. The targets (children anchored to a corner or an edge with a fixed size) are scaled uniformly by min(1, width / designWidth, height / designHeight) of this rect.
    /// On a 16:9 screen the scale is 1. On wider phones (the canvas scaler gives less than 1080 units of height) the blocks shrink instead of overlapping. Runs only when the rect changes, never per frame.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class DesignFit : MonoBehaviour
    {
        public Vector2 design = new Vector2(1920f, 1080f);
        public RectTransform[] targets;
        public float Scale { get; private set; } = 1f;

        public static float ScaleFor(Vector2 area, Vector2 design)
        {
            if (area.x <= 0f || area.y <= 0f || design.x <= 0f || design.y <= 0f) return 1f;
            return Mathf.Min(1f, Mathf.Min(area.x / design.x, area.y / design.y));
        }

        public void Apply()
        {
            Scale = ScaleFor(((RectTransform)transform).rect.size, design);
            if (targets == null) return;
            var s = new Vector3(Scale, Scale, 1f);
            foreach (var t in targets) if (t != null && t.localScale != s) t.localScale = s;
        }

        void OnEnable() { Apply(); }
        void OnRectTransformDimensionsChange() { if (isActiveAndEnabled) Apply(); }
    }
}
