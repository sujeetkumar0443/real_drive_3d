using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Light sweep on the big kit buttons: a soft white diagonal streak (child Image, clipped to the button shape by a Mask on the button face) crosses the button every 2.6 s and then rests.
    /// Cheap by design: at most <see cref="MaxActive"/> shimmering buttons at once (more are refused with a warning), no allocation per frame, unscaled time, and it does nothing while the
    /// button is inactive in the hierarchy, suppressed (disabled button), switched off (<see cref="Enabled"/> / theme) or its screen is invisible (CanvasGroup alpha 0).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIShimmer : MonoBehaviour
    {
        public const int MaxActive = 4;
        public const float Cycle = 2.6f, SweepSeconds = 0.7f, StreakWidth = 128f;

        /// <summary>Global switch for a later Settings option. Off = no streak anywhere.</summary>
        public static bool Enabled = true;
        public static int ActiveCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { ActiveCount = 0; Enabled = true; }

        public Image streak;
        [Header("Per-button tuning (defaults = the kit look)")]
        [Tooltip("Seconds between sweeps.")] public float cycleSeconds = Cycle;
        [Tooltip("Seconds one sweep takes across the button.")] public float sweepSeconds = SweepSeconds;
        [Range(0f, 1f), Tooltip("Streak opacity (the sprite itself is already soft).")] public float streakAlpha = 1f;
        [Tooltip("Z rotation of the streak in degrees: a diagonal sweep. 0 = upright.")] public float tiltDegrees = 0f;
        [Tooltip("Fixed phase in seconds, so several buttons can be staggered. Negative = random start.")] public float fixedOffset = -1f;

        RectTransform _rt, _streakRt;
        CanvasGroup _group;
        bool _registered, _refused, _suppressed, _warned;
        float _offset = -1f;

        public bool IsRegistered => _registered;
        public bool Refused => _refused;
        public bool Suppressed { get => _suppressed; set { _suppressed = value; if (_suppressed) HideStreak(); } }

        // ---- pure rule (tested): 0..1 across the button during the sweep, -1 while resting
        public static float SweepAt(float time, float offset) => SweepAt(time, offset, Cycle, SweepSeconds);

        public static float SweepAt(float time, float offset, float cycle, float sweep)
        {
            float p = Mathf.Repeat(time + offset, Mathf.Max(cycle, 0.01f));
            return p < sweep ? p / Mathf.Max(sweep, 0.01f) : -1f;
        }

        public float Offset => _offset;

        void OnEnable() { Register(); }
        void OnDisable() { Unregister(); }

        /// <summary>Counts this button as shimmering. Refuses (warning, no streak) when 4 are already active. Safe to call twice.</summary>
        public void Register()
        {
            if (_registered) return;
            if (_offset < 0f) _offset = fixedOffset >= 0f ? fixedOffset : Random.value * cycleSeconds;    // random start (or the fixed stagger) so the buttons do not flash together
            if (ActiveCount >= MaxActive)
            {
                _refused = true;
                if (!_warned) { _warned = true; Debug.LogWarning($"[UIShimmer] '{name}' refused: at most {MaxActive} shimmering buttons at once."); }
                HideStreak(); return;
            }
            _registered = true; _refused = false; ActiveCount++;
            ResolveRefs();
            _group = GetComponentInParent<CanvasGroup>();
            HideStreak();
        }

        /// <summary>The streak is often assigned AFTER the component is added (so after OnEnable ran): the rects are resolved lazily here, in Register and in Tick.</summary>
        bool ResolveRefs()
        {
            if (_rt == null) _rt = transform as RectTransform;
            if (_streakRt == null && streak != null) _streakRt = streak.rectTransform;
            return _rt != null && _streakRt != null;
        }

        public void Unregister()
        {
            if (_registered) { _registered = false; ActiveCount = Mathf.Max(0, ActiveCount - 1); }
            _refused = false;
            HideStreak();
        }

        /// <summary>Sets the look of this button's sweep (idempotent, editor/builder time): cadence, brightness, diagonal tilt and phase. Tilted streaks are made taller so they still cover the face.</summary>
        public void Configure(float cycle, float sweep, float alpha, float tilt, float offset)
        {
            cycleSeconds = cycle; sweepSeconds = sweep; streakAlpha = alpha; tiltDegrees = tilt; fixedOffset = offset; _offset = -1f;
            if (streak == null) return;
            var c = streak.color; c.a = alpha; streak.color = c;
            var r = streak.rectTransform; r.localRotation = Quaternion.Euler(0f, 0f, tilt);
            float h = ((RectTransform)transform).sizeDelta.y; r.sizeDelta = new Vector2(r.sizeDelta.x, Mathf.Approximately(tilt, 0f) ? h : h * 1.7f);
        }

        void HideStreak() { if (streak != null && streak.gameObject.activeSelf) streak.gameObject.SetActive(false); }

        void Update() { Tick(Time.unscaledTime); }

        /// <summary>One step with an explicit time (Update passes unscaled time; tests pass their own).</summary>
        public void Tick(float time)
        {
            if (!_registered || streak == null || !ResolveRefs()) return;
            if (!Enabled || _suppressed || (_group != null && _group.alpha <= 0.01f)) { HideStreak(); return; }
            float s = SweepAt(time, _offset, cycleSeconds, sweepSeconds);
            if (s < 0f) { HideStreak(); return; }
            if (!streak.gameObject.activeSelf) streak.gameObject.SetActive(true);
            float w = _rt.rect.width, sw = Mathf.Max(StreakWidth, _streakRt.sizeDelta.x) + Mathf.Abs(_streakRt.sizeDelta.y * Mathf.Sin(tiltDegrees * Mathf.Deg2Rad)) * 0.5f;   // starts and ends fully outside the shape, also when wide and tilted
            _streakRt.anchoredPosition = new Vector2(Mathf.Lerp(-sw * 0.5f, w + sw * 0.5f, s), 0f);
        }

        /// <summary>Tests only: forget all registrations (edit mode does not always call OnDisable).</summary>
        public static void ResetForTests() { ActiveCount = 0; Enabled = true; }

        public bool StreakVisible => streak != null && streak.gameObject.activeSelf;
        public void SetOffsetForTest(float offset) { _offset = offset; }
    }
}

