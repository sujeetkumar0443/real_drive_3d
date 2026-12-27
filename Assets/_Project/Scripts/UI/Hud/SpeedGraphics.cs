using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Several pieces of one atlas picture in one graphic. The mesh changes only when a value changes; nothing is allocated.</summary>
    [RequireComponent(typeof(CanvasRenderer))]   // Graphic itself does not ask for one, and without it nothing is drawn
    public abstract class HudQuads : MaskableGraphic
    {
        public Sprite sprite;
        public override Texture mainTexture => sprite != null ? sprite.texture : s_WhiteTexture;

        /// <summary>One piece: `centre` (pixels from the middle of the rect), `x` and `y` = half axes, `part` = part of the picture (0..1).</summary>
        protected void Quad(VertexHelper vh, Vector2 centre, Vector2 x, Vector2 y, Rect part, Color32 c)
        {
            Rect r = sprite != null ? sprite.rect : new Rect(0, 0, 1, 1); float w = sprite != null ? sprite.texture.width : 1f, h = sprite != null ? sprite.texture.height : 1f; int i = vh.currentVertCount; centre += rectTransform.rect.center;
            float u0 = (r.x + part.xMin * r.width) / w, u1 = (r.x + part.xMax * r.width) / w, v0 = (r.y + part.yMin * r.height) / h, v1 = (r.y + part.yMax * r.height) / h;
            vh.AddVert(centre - x - y, c, new Vector2(u0, v0)); vh.AddVert(centre - x + y, c, new Vector2(u0, v1)); vh.AddVert(centre + x + y, c, new Vector2(u1, v1)); vh.AddVert(centre + x - y, c, new Vector2(u1, v0));
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}