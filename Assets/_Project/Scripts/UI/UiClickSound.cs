using System.Collections.Generic;
using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The one button sound for every button in every screen (which sound: <see cref="TryRole"/>): on a press it looks what is under the finger (kit buttons, plain buttons and toggles, segmented options, the HUD's tap pads).
    /// Hold pads (steering, pedals, horn) make no click. Sits on the services root; it only does work on the frame of a press.
    /// </summary>
    public sealed class UiClickSound : MonoBehaviour
    {
        const float Debounce = 0.04f;   // a touch can also arrive as a mouse press
        readonly List<RaycastResult> _hits = new List<RaycastResult>(16);
        float _next;

        void Update()
        {
            long t0 = AudioCpu.Begin();
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) Press(mouse.position.ReadValue());
            var screen = Touchscreen.current;
            if (screen != null)
                for (int i = 0; i < screen.touches.Count; i++) if (screen.touches[i].press.wasPressedThisFrame) Press(screen.touches[i].position.ReadValue());
            AudioCpu.End(t0);
        }

        void Press(Vector2 position)
        {
            var events = EventSystem.current;
            if (events == null || Time.unscaledTime < _next) return;
            var data = new PointerEventData(events) { position = position };
            _hits.Clear();
            events.RaycastAll(data, _hits);
            if (_hits.Count == 0 || !TryRole(_hits[0].gameObject, out var sound)) return;
            _next = Time.unscaledTime + Debounce;
            Sfx.Play(sound, 0.7f);
        }

        /// <summary>
        /// Which sound pressing this object makes (itself or the nearest parent that is a button); false = none. The rule, first match wins: a <see cref="UiSound"/> component on the button;
        /// disabled button, locked level or locked mode = error; HUD tap pad = click (hold pads are silent); selector = toggle when another option is picked; a Toggle, or a name ending in "Toggle" = toggle;
        /// a name containing Back / Close / Cancel, or "No" = back; Play, Start, Save, Ok, CreditsOk, Claim, Yes, Confirm, Accept, Continue, DoubleReward, Select = confirm (Next only on Level Complete); anything else = click.
        /// </summary>
        public static bool TryRole(GameObject go, out SfxId sound)
        {
            sound = SfxId.UiClick;
            for (var t = go.transform; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out HudPad pad)) return pad.tap;
                if (t.TryGetComponent(out SegmentedOption option)) { sound = option.owner != null && option.owner.Index != option.index ? SfxId.UiToggle : SfxId.UiClick; return true; }
                bool enabled;
                if (t.TryGetComponent(out UIButton kit)) enabled = kit.Interactable;
                else if (t.TryGetComponent(out Selectable s) && (s is Button || s is Toggle)) enabled = s.IsInteractable();
                else continue;
                if (t.TryGetComponent(out UiSound own)) { sound = own.Sound(enabled); return own.role != UiSoundRole.Silent; }
                var badge = t.GetComponentInParent<LevelBadgeView>();
                var card = t.GetComponentInParent<ModeCardView>();
                if (!enabled || badge != null && badge.State == LevelState.Locked || card != null && card.Locked) sound = SfxId.UiError;
                else if (t.TryGetComponent(out Toggle _)) sound = SfxId.UiToggle;
                else sound = ByName(t);
                return true;
            }
            return false;
        }

        static SfxId ByName(Transform button)
        {
            string n = button.name;
            if (n.EndsWith("Toggle")) return SfxId.UiToggle;
            if (n.Contains("Back") || n.Contains("Close") || n.Contains("Cancel") || n == "No") return SfxId.UiBack;
            switch (n)
            {
                case "Play": case "Start": case "Save": case "Ok": case "CreditsOk": case "Claim": case "Yes": case "Confirm": case "Accept": case "Continue": case "DoubleReward": case "Select":
                    return SfxId.UiConfirm;
                case "Next": return button.GetComponentInParent<LevelCompleteScreen>() != null ? SfxId.UiConfirm : SfxId.UiClick;
            }
            return SfxId.UiClick;
        }

        /// <summary>True when pressing this object makes a sound.</summary>
        public static bool Clicks(GameObject go) => TryRole(go, out _);
    }
}
