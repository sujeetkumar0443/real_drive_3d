using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_76: the entrance of a pop-up. It starts again every time the pop-up is opened: the panel grows from 92 % and fades in, and the metal title gets its light sweep.
    /// Unscaled time (the pause stops the game's time). Without play mode nothing moves, so the built layout is the resting layout.
    /// </summary>
    public sealed class SlantAppear : MonoBehaviour
    {
        public const float Seconds = 0.3f, From = 0.92f;
        public RectTransform target; public CanvasGroup group;
        ISlantTimed[] _timed; float _time;

        void OnEnable() { _time = 0f; Show(0f); }
        void Update() { _time += Mathf.Min(Time.unscaledDeltaTime, SlantFx.MaxStep); Show(_time); }

        /// <summary>The pop-up as it looks `time` seconds after it was opened.</summary>
        public void Show(float time)
        {
            if (!Application.isPlaying) time = Mathf.Max(time, Seconds);
            float k = SlantFx.Ease(time / Seconds);
            if (target != null) { float s = Mathf.LerpUnclamped(From, 1f, k); target.localScale = new Vector3(s, s, 1f); }
            if (group != null) group.alpha = k;
            if (_timed == null) _timed = GetComponentsInChildren<ISlantTimed>(true);
            for (int i = 0; i < _timed.Length; i++) _timed[i].Step(time);
        }
    }
}
