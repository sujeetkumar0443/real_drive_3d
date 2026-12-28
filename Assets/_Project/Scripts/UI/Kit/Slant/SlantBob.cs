using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>A picture that floats slowly up and down around its built place.</summary>
    public sealed class SlantBob : MonoBehaviour, ISlantTimed
    {
        public float phase, height = 6.25f, speed = 2.2f;
        public Vector2 rest;
        public void Step(float time) => ((RectTransform)transform).anchoredPosition = rest + new Vector2(0f, -height * Mathf.Sin(time * speed + phase));
    }
}
