using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>PROMPT_38: the layout of the shared crowd atlas (2048 x 2048, 4 x 5 cells of 512 x 409 pixels, one cell per character, 4 pixel pad inside each cell).</summary>
    public static class CrowdAtlas
    {
        public const int Size = 2048, Cols = 4, Rows = 5, CellW = 512, CellH = 409, Pad = 4;

        public static RectInt CellPixels(int slot) => new RectInt((slot % Cols) * CellW, (slot / Cols) * CellH, CellW, CellH);
        public static RectInt InnerPixels(int slot) { var c = CellPixels(slot); return new RectInt(c.x + Pad, c.y + Pad, c.width - 2 * Pad, c.height - 2 * Pad); }
        public static Rect CellUv(int slot) { var c = CellPixels(slot); return new Rect(c.x / (float)Size, c.y / (float)Size, c.width / (float)Size, c.height / (float)Size); }
        public static Rect InnerUv(int slot) { var c = InnerPixels(slot); return new Rect(c.x / (float)Size, c.y / (float)Size, c.width / (float)Size, c.height / (float)Size); }

        /// <summary>Maps a UV of the source atlas (inside `srcBox`, the bounding box of the UVs of that character) into the inner rectangle of the character's cell.</summary>
        public static Vector2 Remap(int slot, Rect srcBox, Vector2 uv)
        {
            var inner = InnerUv(slot);
            float fx = srcBox.width > 1e-6f ? Mathf.Clamp01((uv.x - srcBox.x) / srcBox.width) : 0f, fy = srcBox.height > 1e-6f ? Mathf.Clamp01((uv.y - srcBox.y) / srcBox.height) : 0f;
            return new Vector2(inner.x + fx * inner.width, inner.y + fy * inner.height);
        }
    }
}
