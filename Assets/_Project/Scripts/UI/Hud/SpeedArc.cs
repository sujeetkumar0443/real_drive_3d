using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PROMPT_64: engine speed as an arc of 26 blocks. Its rect is the visible arc (HudLayout.SpeedArc); the middle of the circle lies below it.</summary>
    public sealed class SpeedArc : HudQuads
    {
        /// <summary>The picture is a block of 11.6 x 16 in the middle of 28 x 32 (the rest is its soft light).</summary>
        public const float BlockWidth = 11.6f, PictureWidth = 28f, PictureHeight = 32f;
        float _arc, _blink; int _key = int.MinValue;
        public float Arc => _arc;

        public void Set(float arc, float blink)
        {
            arc = Mathf.Clamp01(arc); if (arc < SpeedoMath.RedFrom) blink = 0f; int key = Mathf.RoundToInt(arc * 1000f) * 32 + Mathf.RoundToInt(blink * 24f); if (key == _key) return;
            _key = key; _arc = arc; _blink = blink; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var middle = new Vector2(HudLayout.SpeedCentre.x - HudLayout.SpeedArc.center.x, HudLayout.SpeedArc.center.y - HudLayout.SpeedCentre.y);
            for (int i = 0; i < SpeedoMath.Blocks; i++)
            {
                float a = SpeedoMath.Angle(i) * Mathf.Deg2Rad; var up = new Vector2(Mathf.Cos(a), -Mathf.Sin(a)); var right = new Vector2(up.y, -up.x);   // screen degrees: 270 is the top
                Quad(vh, middle + up * SpeedoMath.Radius, right * (PictureWidth * 0.5f), up * (PictureHeight * 0.5f), new Rect(0, 0, 1, 1), SpeedoMath.Colour(i, _arc, _blink) * color);
            }
        }
    }
}