using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Keeps a RectTransform inside Screen.safeArea (notches, rounded corners, gesture bars).</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        RectTransform _rt;
        Rect _lastArea;
        Vector2Int _lastSize;

        void OnEnable() { _rt = (RectTransform)transform; Apply(); }

        void Update()
        {
            if (Screen.safeArea != _lastArea || _lastSize.x != Screen.width || _lastSize.y != Screen.height) Apply();
        }

        void Apply()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;
            _lastArea = Screen.safeArea;
            _lastSize = new Vector2Int(Screen.width, Screen.height);
            var size = new Vector2(Screen.width, Screen.height);
            _rt.anchorMin = _lastArea.position / size;
            _rt.anchorMax = (_lastArea.position + _lastArea.size) / size;
            _rt.offsetMin = Vector2.zero;
            _rt.offsetMax = Vector2.zero;
        }
    }
}
