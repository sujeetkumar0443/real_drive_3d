using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// 0..1 slider of the Settings screen: drag the handle or tap / drag anywhere on the (padded) track. <see cref="Changed"/> fires while the value moves (the value text updates live), <see cref="Released"/> once when the finger lifts (save on release).
    /// Nothing runs per frame: only the pointer events move the handle. The component sits on the full hit area (track + padding), so the touch target is at least 90 px high.
    /// </summary>
    public sealed class SettingsSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform track, fill, handle;
        public float Value { get; private set; }
        public bool Dragging { get; private set; }
        public event Action<float> Changed;
        public event Action<float> Released;

        public RectTransform Area => (RectTransform)transform;

        /// <summary>Moves the handle without raising events (loading a saved value).</summary>
        public void SetValue(float v01) { Value = Mathf.Clamp01(float.IsNaN(v01) ? 0f : v01); Layout(); }

        /// <summary>Value for a screen point: position along the track, clamped to 0..1 (also used by the tests with a fake point).</summary>
        public static float ValueAt(float localX, float trackLeft, float trackWidth) => trackWidth <= 0f ? 0f : Mathf.Clamp01((localX - trackLeft) / trackWidth);

        public void Layout()
        {
            if (fill != null) { var a = fill.anchorMax; a.x = Value; fill.anchorMax = a; }
            if (handle != null) { var a = handle.anchorMin; a.x = Value; handle.anchorMin = a; handle.anchorMax = a; }
        }

        void Move(PointerEventData e)
        {
            if (track == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out var p)) return;
            float v = ValueAt(p.x, track.rect.xMin, track.rect.width);
            if (Mathf.Approximately(v, Value)) return;
            Value = v; Layout(); Changed?.Invoke(v);
        }

        public void OnPointerDown(PointerEventData e) { Dragging = true; Move(e); }
        public void OnDrag(PointerEventData e) { if (Dragging) Move(e); }
        public void OnPointerUp(PointerEventData e) { if (!Dragging) return; Dragging = false; Released?.Invoke(Value); }

        /// <summary>Same as a full drag from code (tests): sets the value, raises Changed, then Released.</summary>
        public void Simulate(float v01)
        {
            Dragging = true; v01 = Mathf.Clamp01(v01); Value = v01; Layout(); Changed?.Invoke(v01);
            Dragging = false; Released?.Invoke(Value);
        }
    }
}
