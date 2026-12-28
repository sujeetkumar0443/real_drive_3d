using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>A moving part of a slant-style screen. It has no Update of its own: <see cref="SlantFx"/> passes the seconds since the screen appeared.</summary>
    public interface ISlantTimed { void Step(float time); }

    /// <summary>
    /// The one clock of a slant-style screen: fades in from black, slides the panels in (ease-out, one after another) and steps every <see cref="ISlantTimed"/> child. Unscaled time, no allocation per frame.
    /// The slide-in plays once, when the scene opens. Without play mode nothing moves, so the built layout is the resting layout (tests, prefabs); stills call <see cref="Show"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SlantFx : MonoBehaviour
    {
        public const float SlideSeconds = 0.6f, PopSeconds = 0.35f, MaxStep = 0.05f;

        [Serializable] public struct Item { public RectTransform rect; public CanvasGroup group; public Vector2 rest, offset; public float delay; public bool pop; }

        public List<Item> items = new List<Item>();
        [Tooltip("Black picture over everything; off at rest.")] public Image fade;
        public float fadeSeconds = 0.5f;

        ISlantTimed[] _timed; float _time, _end = -1f; bool _introDone;
        public float Seconds => _time;
        public bool IntroDone => _introDone;

        /// <summary>Builder: this block slides in from `offset` (units, y up) after `delay` seconds. Call it after the block has its place.</summary>
        public void Slide(RectTransform rect, float delay, float dx, float dy)
        {
            var g = rect.GetComponent<CanvasGroup>(); if (g == null) g = rect.gameObject.AddComponent<CanvasGroup>();
            items.Add(new Item { rect = rect, group = g, rest = rect.anchoredPosition, offset = new Vector2(dx, dy), delay = delay });
        }

        /// <summary>Builder: this block pops up (scale 0 to 1 with a small overshoot) after `delay` seconds.</summary>
        public void Pop(RectTransform rect, float delay) => items.Add(new Item { rect = rect, rest = rect.anchoredPosition, delay = delay, pop = true });

        public static float Ease(float k) { k = 1f - Mathf.Clamp01(k); return 1f - k * k * k * k; }
        public static float Overshoot(float k) { if (k <= 0f) return 0f; k = Mathf.Min(k, 1f) - 1f; return 1f + 2.7f * k * k * k + 1.7f * k * k; }

        void Start() => Show(0f);
        void Update() => Show(_time + Mathf.Min(Time.unscaledDeltaTime, MaxStep));

        /// <summary>The whole screen as it looks `time` seconds after it appeared.</summary>
        public void Show(float time)
        {
            if (_timed == null) _timed = GetComponentsInChildren<ISlantTimed>(true);
            if (time < _time) _introDone = false;
            _time = time;
            if (!_introDone) Intro(time);
            for (int i = 0; i < _timed.Length; i++) _timed[i].Step(time);
        }

        void Intro(float t)
        {
            if (_end < 0f) { _end = fadeSeconds; foreach (var i in items) _end = Mathf.Max(_end, i.delay + (i.pop ? PopSeconds : SlideSeconds)); }
            for (int n = 0; n < items.Count; n++)
            {
                var i = items[n]; if (i.rect == null) continue;
                if (i.pop) { float s = Overshoot((t - i.delay) / PopSeconds); i.rect.localScale = new Vector3(s, s, 1f); continue; }
                float k = Ease((t - i.delay) / SlideSeconds);
                i.rect.anchoredPosition = i.rest + i.offset * (1f - k);
                if (i.group != null) i.group.alpha = Mathf.Clamp01(k * 1.4f);
            }
            if (fade != null) { float a = 1f - Mathf.Clamp01(t / fadeSeconds); fade.enabled = a > 0f; fade.color = new Color(0f, 0f, 0f, a); }
            _introDone = t >= _end;
        }
    }
}
