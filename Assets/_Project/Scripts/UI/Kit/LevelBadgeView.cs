using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One round level badge on the road. The root image is the button (the hit area); stars hang under it, the taxi sits above the current one.</summary>
    public sealed class LevelBadgeView : MonoBehaviour
    {
        public static readonly Vector2 NormalSize = new Vector2(120f, 120f), CurrentSize = new Vector2(150f, 150f);   // current = 1.25x
        static readonly string[] Numbers = BuildNumbers();

        public Image face, selectRing, glow, lockIcon, taxi;
        public TextMeshProUGUI number;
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
            Sprite gold = IconLibrary.Get(IconId.Star), empty = LevelArt.Load().starEmpty;
            for (int i = 0; i < images.Length; i++) { images[i].sprite = i < count ? gold : empty; images[i].color = Color.white; }
        }

        /// <summary>Applies a level and its state. Completed = blue with number and stars, current = bigger gold with glow, stars and the taxi, locked = grey with a lock.</summary>
        public void Set(int level, LevelState state, int starCount, bool selected, LevelArt art)
        {
            Level = level; State = state; Selected = selected;
            bool cur = state == LevelState.Current, locked = state == LevelState.Locked;
            Rect.sizeDelta = cur ? CurrentSize : NormalSize;
            var sprite = cur ? art.badgeGold : locked ? art.badgeGrey : art.badgeBlue;
            face.sprite = sprite; button.SetupSprites(sprite);   // the button restores its own sprites on press / release
            number.gameObject.SetActive(!locked); number.text = Numbers[level];
            number.fontSize = cur ? 76 : 60;
            lockIcon.gameObject.SetActive(locked);
            glow.gameObject.SetActive(cur);
            selectRing.gameObject.SetActive(selected && !locked);
            taxi.gameObject.SetActive(cur);
            if (bob != null) bob.enabled = cur;
            stars[0].transform.parent.gameObject.SetActive(!locked);
            if (!locked) SetStars(stars, starCount);
        }

        public void SetSelected(bool selected) { Selected = selected; selectRing.gameObject.SetActive(selected && State != LevelState.Locked); }
    }
}
