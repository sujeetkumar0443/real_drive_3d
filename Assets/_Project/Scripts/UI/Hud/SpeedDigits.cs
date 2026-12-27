using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PROMPT_64: the speed in big slanted digits (picture: 5 x 2 cells, 0-4 in the upper row), centred, no zeros in front, with a trace of the unlit segments behind.</summary>
    public sealed class SpeedDigits : HudQuads
    {
        static readonly Color32 Unlit = new Color32(150, 190, 220, 9);
        int _value;
        public int Value { get => _value; set { if (value == _value) return; _value = value; SetVerticesDirty(); } }
        public int Count => SpeedoMath.Digits(_value, out _, out _, out _);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); int n = SpeedoMath.Digits(_value, out int a, out int b, out int c); float pitch = n == 3 ? HudLayout.DigitPitch3 : HudLayout.DigitPitch;
            for (int pass = 0; pass < 2; pass++) for (int i = 0; i < n; i++) { int d = pass == 0 ? 8 : i == n - 1 ? c : i == n - 2 ? b : a; Cell(vh, (i - (n - 1) * 0.5f) * pitch, d, pass == 0 ? Unlit : (Color32)color); }
        }

        void Cell(VertexHelper vh, float x, int digit, Color32 c) => Quad(vh, new Vector2(x, 0f), new Vector2(HudLayout.DigitWidth * 0.5f, 0f), new Vector2(0f, HudLayout.DigitHeight * 0.5f), new Rect(digit % 5 * 0.2f, digit < 5 ? 0.5f : 0f, 0.2f, 0.5f), c);
    }
}