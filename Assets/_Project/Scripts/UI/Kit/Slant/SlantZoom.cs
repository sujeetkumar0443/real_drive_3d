using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Slow zoom of the background picture around a point (the car), with a short stronger zoom when the screen opens.</summary>
    public sealed class SlantZoom : MonoBehaviour, ISlantTimed
    {
        public UIBackground background;
        public float rest = 1.015f, amount = 0.025f, period = 8f, intro = 0.06f, introSeconds = 1.6f;
        [Tooltip("Fixed point, 0..1 of the picture, y up.")] public Vector2 origin = new Vector2(0.65f, 0.38f);

        public float ScaleAt(float time) => rest + amount * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * time / period)) + intro * (1f - SlantFx.Ease(time / introSeconds));

        public void Step(float time)
        {
            var pic = background != null ? background.PictureRect : null; if (pic == null) return;
            float s = ScaleAt(time); pic.localScale = new Vector3(s, s, 1f);
            pic.anchoredPosition = -Vector2.Scale(origin - new Vector2(0.5f, 0.5f), pic.sizeDelta) * (s - 1f);
        }
    }
}
