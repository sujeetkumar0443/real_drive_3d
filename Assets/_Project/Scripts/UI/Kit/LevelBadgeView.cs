using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One hexagon level badge on the road. The root image is the button (the hit area); stars hang under it, the TAXI sign floats above the current one.</summary>
    public sealed class LevelBadgeView : MonoBehaviour
    {
        public const float CurrentScale = 1.41f;
        public static readonly Vector2 NormalSize = new Vector2(121f, 104.5f), CurrentSize = NormalSize * CurrentScale;
        static readonly string[] Numbers = BuildNumbers();

        public Image face, selectRing, shadow, lockIcon, taxi;
        [Tooltip("Gold outlines that run outwards from the current level.")] public Image[] rings;
        public TextMeshProUGUI number;
        public RectTransform starsRoot;
        public Image[] stars = new Image[3];
        public UIButton button;
        public UiBob bob;

        public int Level { get; private set; }
        public LevelState State { get; private set; } = LevelState.Locked;
        public bool Selected { get; private set; }
        public RectTransform Rect => (RectTransform)transform;

        static string[] BuildNumbers() { var a = new string[LevelInfoCatalog.Count + 1]; for (int i = 0; i <= LevelInfoCatalog.Count; i++) a[i] = i.ToString(); return a; }

        /// <summary>The first `count` slots show the gold star, the rest the dark empty one. Two pictures, not a tint: a tinted gold star still reads as gold.</summary>
        public static void SetStars(Image[] images, int count)
        {
            var art = SlantArt.Load();
            for (int i = 0; i < images.Length; i++) { images[i].sprite = i < count ? art.starGold : art.starEmpty; images[i].color = Color.white; }
        }

        /// <summary>Applies a level and its state. Completed = dark hexagon with number and stars, current = bigger gold one with rings, stars and the TAXI sign, locked = steel with a lock.</summary>
        public void Set(int level, LevelState state, int starCount, bool selected, SlantArt art)
        {
            Level = level; State = state; Selected = selected;
            bool cur = state == LevelState.Current, locked = state == LevelState.Locked;
            Layout(cur);
            var sprite = cur ? art.hexCurrent : locked ? art.hexLocked : art.hexDone;
            face.sprite = sprite; button.SetupSprites(sprite);   // the button restores its own sprites on press / release
            number.gameObject.SetActive(!locked); number.text = Numbers[level]; number.color = cur ? SlantKit.Ink : Color.white;
            lockIcon.gameObject.SetActive(locked);
            foreach (var r in rings) r.gameObject.SetActive(cur);
            selectRing.gameObject.SetActive(selected && !locked);
            taxi.gameObject.SetActive(cur);
            if (bob != null) bob.enabled = cur;
            starsRoot.gameObject.SetActive(!locked);
            if (!locked) SetStars(stars, starCount);
        }

        /// <summary>Size of the badge and place of its stars: the current level is larger.</summary>
        public void Layout(bool current)
        {
            Rect.sizeDelta = current ? CurrentSize : NormalSize; number.fontSize = (current ? 62f : 44f) * SlantKit.U;
            float x = current ? 36f : 31f, side = current ? 84f : 62f, middle = current ? 91f : 68f, size = current ? 37.7f : 32.5f;
            for (int i = 0; i < 3; i++) UiFactory.Place(stars[i].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * x, -(i == 1 ? middle : side)) * SlantKit.U, new Vector2(size, size) * SlantKit.U);
        }

        public void SetSelected(bool selected) { Selected = selected; selectRing.gameObject.SetActive(selected && State != LevelState.Locked); }
    }
}
