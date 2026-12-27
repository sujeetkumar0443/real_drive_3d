using RealDrive.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The touch area of the steering wheel (a circle). It follows the one finger that went down in it, wherever that finger goes (uGUI keeps sending that pointer's events here), so the other thumb stays free for the pedals.
    /// The wheel picture turns with <see cref="WheelSteering.AngleDegrees"/> and the rim brightens while touched.
    /// </summary>
    public sealed class WheelPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IInitializePotentialDragHandler, ICanvasRaycastFilter
    {
        public const float HighlightSeconds = 0.12f;

        public RectTransform wheel;   // the rotating picture
        public Image rim;             // highlight ring

        public readonly WheelSteering steering = new WheelSteering();
        int _pointer = int.MinValue;
        float _glow, _shown = float.NaN;

        public float Value => steering.Value;
        public bool IsHeld => steering.Held;

        public void OnInitializePotentialDrag(PointerEventData e) { e.useDragThreshold = false; }
        public void OnPointerDown(PointerEventData e) { PointerDown(e.pointerId, FromCentre(e)); }
        public void OnDrag(PointerEventData e) { PointerMove(e.pointerId, FromCentre(e)); }
        public void OnPointerUp(PointerEventData e) { PointerUp(e.pointerId); }

        // the same as the uGUI events, callable from tests
        public void PointerDown(int id, Vector2 fromCentre) { if (_pointer != int.MinValue) return; _pointer = id; steering.Press(fromCentre); }
        public void PointerMove(int id, Vector2 fromCentre) { if (id != _pointer) return; steering.Drag(fromCentre); Apply(); }
        public void PointerUp(int id) { if (id != _pointer) return; _pointer = int.MinValue; steering.Release(); }

        /// <summary>Spring back and highlight; called once per frame by <see cref="HudControls"/>.</summary>
        public void Step(float dt)
        {
            steering.Step(dt);
            Apply();
            float glow = Mathf.MoveTowards(_glow, steering.Held ? 1f : 0f, dt / HighlightSeconds);
            if (glow != _glow) { _glow = glow; PaintRim(); }
        }

        void Apply()
        {
            float a = steering.AngleDegrees;
            if (a == _shown || wheel == null) return;
            _shown = a; wheel.localRotation = Quaternion.Euler(0f, 0f, -a);
        }

        void PaintRim()
        {
            if (rim == null) return;
            rim.enabled = _glow > 0.001f;
            var c = rim.color; c.a = _glow; rim.color = c;
        }

        Vector2 FromCentre(PointerEventData e)
        {
            var rt = (RectTransform)transform;
            var centre = RectTransformUtility.WorldToScreenPoint(e.pressEventCamera, rt.TransformPoint(rt.rect.center));
            // screen pixels -> reference pixels, so the centre dead radius is the same on every phone
            float scale = Mathf.Max(0.01f, rt.lossyScale.x);
            return (e.position - centre) / scale;
        }

        public bool IsRaycastLocationValid(Vector2 screen, Camera eventCamera)
        {
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, eventCamera, out var local)) return false;
            return (local - rt.rect.center).magnitude <= rt.rect.width * 0.5f;
        }

        void OnDisable() { _pointer = int.MinValue; steering.Reset(); _glow = 0f; PaintRim(); Apply(); }
    }
}
