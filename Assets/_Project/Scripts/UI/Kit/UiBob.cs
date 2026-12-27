using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Makes a rect bob up and down a few pixels (the taxi above the current level). No allocations; only runs while enabled.</summary>
    public sealed class UiBob : MonoBehaviour
    {
        public float amplitude = 6f, speed = 3.2f;
        RectTransform _rt; float _baseY; bool _init;

        void OnEnable() { if (!_init) { _rt = (RectTransform)transform; _baseY = _rt.anchoredPosition.y; _init = true; } }
        void OnDisable() { if (_init) { var p = _rt.anchoredPosition; p.y = _baseY; _rt.anchoredPosition = p; } }
        void Update() { var p = _rt.anchoredPosition; p.y = _baseY + Mathf.Sin(Time.unscaledTime * speed) * amplitude; _rt.anchoredPosition = p; }
    }
}
