using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>The metal title: the font material holds a wide picture (metal gradient with one light band); moving the picture sideways makes the light sweep. Works for any text.</summary>
    [RequireComponent(typeof(TMPro.TextMeshProUGUI))]
    public sealed class SlantMetalTitle : MonoBehaviour, ISlantTimed
    {
        /// <summary>The text covers this part of the picture's width; the band is in the middle.</summary>
        public const float Tiling = 0.25f, Rest = 0.65f;
        public float start = 1.2f, period = 4f, duration = 1.1f;
        static readonly int FaceTex = Shader.PropertyToID("_FaceTex");
        Material _own; float _offset = Rest;

        /// <summary>Horizontal offset of the picture; the band runs from left of the text to right of it.</summary>
        public float OffsetAt(float time)
        {
            float t = time - start, s = t < 0f ? 2f : Mathf.Repeat(t, period) / duration;
            return s <= 1f && UIShimmer.Enabled ? 0.5f - Tiling * (-0.3f + 1.6f * s) : Rest;
        }

        public void Step(float time)
        {
            float o = OffsetAt(time); if (_own != null && Mathf.Approximately(o, _offset)) return;
            if (_own == null) { var text = GetComponent<TMPro.TextMeshProUGUI>(); _own = new Material(text.fontSharedMaterial) { name = "Metal title (own copy)", hideFlags = HideFlags.DontSave }; text.fontSharedMaterial = _own; }
            _offset = o; _own.SetTextureOffset(FaceTex, new Vector2(o, 0f));
        }

        void OnDestroy() { if (_own == null) return; if (Application.isPlaying) Destroy(_own); else DestroyImmediate(_own); }
    }
}
