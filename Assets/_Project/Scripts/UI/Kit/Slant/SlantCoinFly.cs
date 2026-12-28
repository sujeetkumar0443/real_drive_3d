using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>After a claim: coins fly from the reward to the balance while the balance counts up (layout_04). Only shows a number that is already saved; ticks only while flying.</summary>
    public sealed class SlantCoinFly : MonoBehaviour
    {
        public const float Flight = 0.8f, Stagger = 0.07f, CountAt = 0.55f, CountSeconds = 0.9f;
        public Image[] coins;
        public TextMeshProUGUI amount;
        public RectTransform target;
        float _time; int _from, _to; Vector2 _start, _end;

        public bool Flying { get; private set; }

        /// <summary>The balance with no animation.</summary>
        public void Set(int value) { Stop(); amount.text = value.ToString("N0"); }

        public void Play(RectTransform source, int from, int to)
        {
            if (!Application.isPlaying) { Set(to); return; }
            _from = from; _to = to; _time = 0f; Flying = true; enabled = true; amount.text = from.ToString("N0");
            var space = (RectTransform)transform;
            _start = space.InverseTransformPoint(source.TransformPoint(source.rect.center)); _end = space.InverseTransformPoint(target.TransformPoint(target.rect.center));
        }

        void Stop()
        {
            Flying = false; enabled = false;
            if (coins != null) foreach (var c in coins) if (c != null) c.enabled = false;
        }

        void Update()
        {
            if (!Flying) { enabled = false; return; }
            _time += Mathf.Min(Time.unscaledDeltaTime, SlantFx.MaxStep);
            for (int i = 0; i < coins.Length; i++)
            {
                float k = Mathf.Clamp01((_time - i * Stagger) / Flight), q = SlantFx.Ease(k);
                coins[i].enabled = k > 0f && k < 1f;
                var p = Vector2.Lerp(_start, _end, q) + new Vector2((1f - q) * q * (i - 5) * 75f, Mathf.Sin(k * Mathf.PI) * (100f + i * 10f));
                coins[i].rectTransform.localPosition = p; float s = 1.3f - q * 0.5f; coins[i].rectTransform.localScale = new Vector3(s, s, 1f);
            }
            float n = Mathf.Clamp01((_time - CountAt) / CountSeconds);
            amount.text = Mathf.RoundToInt(Mathf.Lerp(_from, _to, n)).ToString("N0");
            if (n >= 1f && _time >= Flight + Stagger * coins.Length) Set(_to);
        }
    }
}
