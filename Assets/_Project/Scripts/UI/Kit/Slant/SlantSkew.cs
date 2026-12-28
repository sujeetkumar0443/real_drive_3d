using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Leans a picture to the side (the checker flags of the logo): the top edge moves right by height x tan(angle).</summary>
    [RequireComponent(typeof(Graphic))]
    public sealed class SlantSkew : BaseMeshEffect
    {
        public float skew = 17f;
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            var v = new UIVertex(); float tan = Mathf.Tan(skew * Mathf.Deg2Rad), mid = ((RectTransform)transform).rect.center.y;
            for (int i = 0; i < vh.currentVertCount; i++) { vh.PopulateUIVertex(ref v, i); v.position.x += (v.position.y - mid) * tan; vh.SetUIVertex(v, i); }
        }
    }
}
