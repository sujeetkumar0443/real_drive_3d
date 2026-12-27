using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Three-part selector (LOW | MEDIUM | HIGH): one dark track, exactly one gold segment. Each option is a transparent hit area (>= 90 px high) with its own click; <see cref="Changed"/> fires only when the user picks another option.
    /// Not related to the older <see cref="Selector"/> of the kit preview.
    /// </summary>
    public sealed class SegmentedSelector : MonoBehaviour
    {
        public const float OptionWidth = 150f, OptionHeight = 62f, HitHeight = 90f;
        public Image[] segments;
        public TextMeshProUGUI[] labels;
        public Image[] glows;
        public RectTransform[] hitAreas;
        public int Index { get; private set; } = -1;
        public int Count => segments != null ? segments.Length : 0;
        public event Action<int> Changed;

        [SerializeField] Sprite _on, _off; [SerializeField] Color _textOn, _textOff;

        public void Init(Sprite on, Sprite off, Color textOn, Color textOff) { _on = on; _off = off; _textOn = textOn; _textOff = textOff; }

        /// <summary>Marks one option (and only one) as selected without raising <see cref="Changed"/>.</summary>
        public void SetIndex(int index)
        {
            Index = Mathf.Clamp(index, 0, Count - 1);
            for (int i = 0; i < Count; i++)
            {
                bool sel = i == Index;
                segments[i].sprite = sel ? _on : _off; labels[i].color = sel ? _textOn : _textOff;
                if (glows != null && i < glows.Length && glows[i] != null) glows[i].gameObject.SetActive(sel);
            }
        }

        public bool IsOptionVisible(int i) => i >= 0 && i < Count && segments[i].gameObject.activeSelf;

        /// <summary>Hides one option (the code behind it stays): the others move together and the track shrinks by one option around its old centre.</summary>
        public void HideOption(int index)
        {
            if (!IsOptionVisible(index)) return;
            segments[index].gameObject.SetActive(false); hitAreas[index].gameObject.SetActive(false);
            if (glows != null && glows[index] != null) glows[index].gameObject.SetActive(false);
            glows[index] = null;   // SetIndex must not switch it back on

            var track = (RectTransform)transform;
            float width = track.sizeDelta.x - OptionWidth;
            track.anchoredPosition -= new Vector2((track.pivot.x - 0.5f) * OptionWidth, 0f);
            track.sizeDelta = new Vector2(width, track.sizeDelta.y);
            int visible = 0; for (int i = 0; i < Count; i++) if (IsOptionVisible(i)) visible++;
            float x = (width - visible * OptionWidth) / 2f;
            for (int i = 0; i < Count; i++)
            {
                if (!IsOptionVisible(i)) continue;
                Move(segments[i].rectTransform, x); Move(hitAreas[i], x);
                if (glows[i] != null) Move(glows[i].rectTransform, x - 12f);
                x += OptionWidth;
            }
        }

        static void Move(RectTransform rt, float x) => rt.anchoredPosition = new Vector2(x, rt.anchoredPosition.y);

        /// <summary>The user picked option `i` (button click or test).</summary>
        public void Pick(int i) { if (i < 0 || i >= Count || i == Index) return; SetIndex(i); Changed?.Invoke(i); }
    }
}
