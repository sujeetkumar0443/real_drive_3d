using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PROMPT_64: a RawImage with its four corners cut off by its mesh, the shape of Documentation/Art64/kit/map_mask.png. Replaces a stencil Mask, which costs extra material switches (SetPass calls).</summary>
    public sealed class CutRawImage : RawImage
    {
        [Tooltip("Length of the cut corners (reference pixels).")] public float cut = HudLayout.MapCut;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = GetPixelAdjustedRect(); var uv = uvRect; Color32 c = color; float x = cut / Mathf.Max(1f, r.width), y = cut / Mathf.Max(1f, r.height);
            void Vert(float u, float v) => vh.AddVert(new Vector3(r.x + u * r.width, r.y + v * r.height), c, new Vector2(uv.x + u * uv.width, uv.y + v * uv.height));
            Vert(x, 0f); Vert(0f, y); Vert(0f, 1f - y); Vert(x, 1f); Vert(1f - x, 1f); Vert(1f, 1f - y); Vert(1f, y); Vert(1f - x, 0f);
            for (int i = 1; i < 7; i++) vh.AddTriangle(0, i, i + 1);
        }
    }
}