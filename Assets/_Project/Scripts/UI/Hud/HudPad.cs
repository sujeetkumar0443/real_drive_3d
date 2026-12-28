using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Which pointers (fingers) are down on one pad. Every pad owns its own set, so a finger that pressed another pad never counts here (multi-touch). Fixed array, no allocation.
    /// </summary>
    public sealed class PadPointers
    {
        const int Max = 10;
        readonly int[] _ids = new int[Max];
        int _count;

        public int Count => _count;
        public bool Held => _count > 0;
        public bool Down(int id)
        {
            for (int i = 0; i < _count; i++) if (_ids[i] == id) return false;
            if (_count >= Max) return false;
            _ids[_count++] = id; return true;
        }
        public bool Up(int id)
        {
            for (int i = 0; i < _count; i++) if (_ids[i] == id) { _ids[i] = _ids[--_count]; return true; }
            return false;
        }
        public void Clear() { _count = 0; }
    }

    /// <summary>
    /// One touch pad of the gameplay HUD. Hold pads (steer, pedals, handbrake, horn) are held while at least one finger that went down on THIS pad is still down (uGUI sends the up event to the pad that got the down event,
    /// wherever the finger is by then); tap pads fire <see cref="Tapped"/> the moment the first finger goes down (no waiting for the release). Pressed = scale 0.94 and a brighter face. No Update: visuals change only on press / release.
    /// </summary>
    public sealed class HudPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public const float PressedScale = 0.95f;
        public static readonly Color NormalTint = new Color(0.88f, 0.88f, 0.88f, 1f), PressedTint = Color.white;   // UI colours cannot exceed 1: the idle face is a little dimmer, pressed = full brightness

        public readonly PadPointers pointers = new PadPointers();
        public Image face;                 // the glass pad
        public Image glow;                 // optional border glow (headlights / indicators on)
        public RectTransform visual;       // what scales when pressed (the pad itself by default)
        public Image symbol;               // PROMPT_78: faded while an on/off button is off
        public bool glowWhileHeld;         // hand brake: lit while it is held
        public const float OffAlpha = 0.6f;
        [Tooltip("Tap pads fire Tapped when pressed (the pressed look still follows the finger).")] public bool tap;
        public event System.Action Tapped;
        public event System.Action<bool> HeldChanged;

        bool _pressed;
        public bool IsHeld => pointers.Held;
        public bool Pressed => _pressed;

        void Awake() { if (visual == null) visual = (RectTransform)transform; }

        public void OnPointerDown(PointerEventData e) { PointerDown(e.pointerId); }
        public void OnPointerUp(PointerEventData e) { PointerUp(e.pointerId); }

        /// <summary>The same as the uGUI event, callable from tests and from the editor keyboard.</summary>
        public void PointerDown(int id) { if (!pointers.Down(id)) return; bool first = pointers.Count == 1; Refresh(); if (tap && first) Tapped?.Invoke(); }
        public void PointerUp(int id) { if (pointers.Up(id)) Refresh(); }

        void Refresh()
        {
            bool now = pointers.Held;
            if (now == _pressed) return;
            _pressed = now;
            if (visual == null) visual = (RectTransform)transform;
            visual.localScale = now ? new Vector3(PressedScale, PressedScale, 1f) : Vector3.one;
            if (face != null) face.color = now ? PressedTint : NormalTint;
            if (glowWhileHeld) SetOn(now);
            HeldChanged?.Invoke(now);
        }

        /// <summary>Headlights / hand brake: glow and full symbol when on, symbol at 60% when off.</summary>
        public void SetOn(bool on)
        {
            SetGlow(on);
            if (symbol != null) { var c = symbol.color; float a = on ? 1f : OffAlpha; if (c.a != a) { c.a = a; symbol.color = c; } }
        }

        public void SetGlow(bool on) { if (glow != null && glow.gameObject.activeSelf != on) glow.gameObject.SetActive(on); }

        void OnDisable() { pointers.Clear(); _pressed = false; if (visual != null) visual.localScale = Vector3.one; if (face != null) face.color = NormalTint; if (glowWhileHeld) SetOn(false); }
    }
}
