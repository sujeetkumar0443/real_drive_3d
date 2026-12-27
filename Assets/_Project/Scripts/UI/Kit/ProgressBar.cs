using System;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace RealDrive.UI
{
        public sealed class ProgressBar : MonoBehaviour
        {
            public Image fill; RectTransform _fill; float _value = -1f;
            public void Init(Image f) { fill = f; _fill = f.rectTransform; }
            /// <summary>0..1. Only touches the rect when the value changes by more than 0.1%.</summary>
            public void SetValue(float v) { v = Mathf.Clamp01(v); if (Mathf.Abs(v - _value) < 0.001f) return; _value = v; if (_fill == null && fill != null) _fill = fill.rectTransform; if (_fill == null) return; _fill.anchorMax = new Vector2(v, 1f); }
        }
}
