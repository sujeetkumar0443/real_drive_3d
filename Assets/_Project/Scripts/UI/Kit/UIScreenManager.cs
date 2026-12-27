using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>A full-screen UI page managed by <see cref="UIScreenManager"/>. Needs a CanvasGroup (added automatically) for the transition.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class UIScreen : MonoBehaviour
    {
        [Tooltip("Replace this sprite in the Inspector to change the screen background. Empty = the picture of the screen's UIBackground (library id).")]
        public Sprite backgroundSprite;
        [SerializeField] protected UIBackground background;

        /// <summary>Called by screen builders: remembers the screen's UIBackground. A set <see cref="backgroundSprite"/> overrides its library picture.</summary>
        public void BindBackground(UIBackground ui) { background = ui; ApplyBackground(); }

        public UIBackground Background => background;

        public void ApplyBackground() { if (background == null) return; if (backgroundSprite != null) background.backgroundSprite = backgroundSprite; background.Apply(); }

        // OnValidate must not touch the hierarchy (SendMessage from RectTransform changes is illegal there), so the work is deferred; editor only, runtime unchanged.
        protected virtual void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) ApplyBackground(); };
#endif
        }

        public virtual void OnShown() { }
        public virtual void OnHidden() { }
        /// <summary>Return true if the screen handled the Android back button itself.</summary>
        public virtual bool OnBack() => false;
    }

    /// <summary>
    /// Screen stack (push, pop, replace) with a 0.2 s fade. Transitions only touch CanvasGroup alpha and use a fixed-size list (no allocation). Handles the Android back button (Escape in the Input System):
    /// the top screen may consume it, otherwise the stack pops; at the root nothing happens.
    /// </summary>
    public sealed class UIScreenManager : MonoBehaviour
    {
        readonly List<UIScreen> _stack = new List<UIScreen>(8);
        UIScreen _outgoing, _incoming;
        float _t;
        float _duration = 0.2f;

        public int Count => _stack.Count;
        public UIScreen Top => _stack.Count > 0 ? _stack[_stack.Count - 1] : null;
        public bool Transitioning => _incoming != null || _outgoing != null;
        public float Duration { get => _duration; set => _duration = Mathf.Max(0f, value); }

        /// <summary>Show a new screen on top of the stack. instant = no fade (tests, first screen).</summary>
        public void Push(UIScreen s, bool instant = false)
        {
            var old = Top; _stack.Add(s);
            Begin(old, s, instant, false);
        }

        /// <summary>Remove the top screen and show the one below. Returns false at the root (the root stays).</summary>
        public bool Pop(bool instant = false)
        {
            if (_stack.Count <= 1) return false;
            var old = _stack[_stack.Count - 1]; _stack.RemoveAt(_stack.Count - 1);
            Begin(old, Top, instant, true);
            return true;
        }

        /// <summary>Swap the top screen for another one (the stack depth stays).</summary>
        public void Replace(UIScreen s, bool instant = false)
        {
            var old = Top;
            if (_stack.Count > 0) _stack[_stack.Count - 1] = s; else _stack.Add(s);
            Begin(old, s, instant, true);
        }

        /// <summary>The Android back button / Escape. Returns true if something happened.</summary>
        public bool Back(bool instant = false)
        {
            var top = Top; if (top == null) return false;
            if (top.OnBack()) return true;
            return Pop(instant);
        }

        void Begin(UIScreen outgoing, UIScreen incoming, bool instant, bool destroyOutgoing)
        {
            FinishNow();
            _outgoing = outgoing != incoming ? outgoing : null; _incoming = incoming;
            if (incoming != null) { incoming.gameObject.SetActive(true); var g = incoming.GetComponent<CanvasGroup>(); g.alpha = instant ? 1f : 0f; g.blocksRaycasts = false; }
            _t = 0f;
            if (instant || _duration <= 0f) FinishNow();
        }

        void FinishNow()
        {
            if (_outgoing != null) { _outgoing.GetComponent<CanvasGroup>().alpha = 0f; _outgoing.gameObject.SetActive(false); _outgoing.OnHidden(); _outgoing = null; }
            if (_incoming != null) { var g = _incoming.GetComponent<CanvasGroup>(); g.alpha = 1f; g.blocksRaycasts = true; var i = _incoming; _incoming = null; i.OnShown(); }
        }

        void Update()
        {
            if (Transitioning)
            {
                _t += Time.unscaledDeltaTime / Mathf.Max(0.0001f, _duration);
                if (_t >= 1f) FinishNow();
                else
                {
                    if (_outgoing != null) _outgoing.GetComponent<CanvasGroup>().alpha = 1f - _t;
                    if (_incoming != null) _incoming.GetComponent<CanvasGroup>().alpha = _t;
                }
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !RealDrive.Core.Ads.InputBlocked) Back();   // Back never acts behind a full-screen ad
        }
    }
}
