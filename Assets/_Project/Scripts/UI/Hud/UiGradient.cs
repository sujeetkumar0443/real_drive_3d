using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Vertical two-colour gradient over a UI graphic (vertex colours, so no extra texture or draw call). Rebuilds the mesh only when the colours change.</summary>
    [RequireComponent(typeof(Graphic))]
    public sealed class UiGradient : BaseMeshEffect
    {
        [SerializeField] Color _top = Color.white, _bottom = Color.white;
        public Color Top => _top;
        public Color Bottom => _bottom;

        public void Set(Color top, Color bottom)
        {
            if (top == _top && bottom == _bottom) return;
            _top = top; _bottom = bottom;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            var r = graphic.rectTransform.rect;
            UIVertex v = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.color = (Color)v.color * Color.Lerp(_bottom, _top, Mathf.InverseLerp(r.yMin, r.yMax, v.position.y));
                vh.SetUIVertex(v, i);
            }
        }
    }
}
