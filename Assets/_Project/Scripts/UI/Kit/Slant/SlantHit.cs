using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Touch area in the shape of the slanted plate: the bounding boxes of neighbouring cards overlap, their shapes do not.</summary>
    public sealed class SlantHit : MonoBehaviour, ICanvasRaycastFilter
    {
        public float slant;

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera cam)
        {
            var rt = (RectTransform)transform;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPoint, cam, out var p) && Inside(p, rt.rect, slant);
        }

        /// <summary>The top edge starts `slant` units further right than the bottom edge.</summary>
        public static bool Inside(Vector2 p, Rect r, float slant)
        {
            float v = Mathf.InverseLerp(r.yMin, r.yMax, p.y);
            return p.y >= r.yMin && p.y <= r.yMax && p.x >= r.xMin + slant * v && p.x <= r.xMax - slant * (1f - v);
        }
    }
}
