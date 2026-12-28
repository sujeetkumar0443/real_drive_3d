using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Opacity and size that swing or run in a loop: glows, headlights, the arrows on START, the rings around the current level.</summary>
    public sealed class SlantPulse : MonoBehaviour, ISlantTimed
    {
        public enum Kind { Swing, Arrow, Ring }
        public Kind kind; public Graphic target;
        public float low = 0.3f, high = 0.75f, period = 2f, phase, from;

        public float AlphaAt(float t)
        {
            switch (kind)
            {
                case Kind.Arrow: { float k = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * (t / period - phase)); return Mathf.Lerp(low, high, k * k); }
                case Kind.Ring: return (1f - Mathf.Repeat(t / period + phase, 1f)) * high;
                default: return Mathf.Lerp(low, high, 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / period)) * Mathf.Clamp01((t - from) * 3f + (from <= 0f ? 1f : 0f));
            }
        }

        public void Step(float t)
        {
            if (target == null || !target.gameObject.activeInHierarchy) return;
            var c = target.color; c.a = AlphaAt(t); target.color = c;
            if (kind == Kind.Ring) { float s = 1f + 0.65f * Mathf.Repeat(t / period + phase, 1f); transform.localScale = new Vector3(s, s, 1f); }
        }
    }
}
