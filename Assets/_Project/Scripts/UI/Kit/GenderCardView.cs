using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One gender card: portrait box (gold frame and glow when selected), the driver, the look arrows and the MALE / FEMALE label. Fields are assigned by <see cref="Build"/> and saved in the prefab.</summary>
    public sealed class GenderCardView : MonoBehaviour
    {
        public const float Width = 412f, Height = 625f;

        public Gender gender;
        public Card card;
        public Image glowImage, jacket, skin, hair, customPortrait, badge, badgeCheck;
        public TextMeshProUGUI label;
        public Button selectArea;
        [Header("Look browsing (real portraits from the CharacterLibrary)")]
        public Image libraryPortrait;
        public UIButton prevButton, nextButton;
        public TextMeshProUGUI counter;
        [Tooltip("Shown look, 0..9.")] public int lookIndex;
        CharacterLibrary _library;
        [Tooltip("Fallback portrait: shown when the library has no portrait for the current look (replaces the three generated placeholder layers).")] public Sprite portraitSprite;

        public static GenderCardView Build(UITheme t, Transform parent, Gender g)
        {
            var art = SlantArt.Need();
            Vector2 mid = new Vector2(0.5f, 0.5f), top = new Vector2(0.5f, 1f);
            var root = UiFactory.CreateRect(g + "Card", parent); root.sizeDelta = new Vector2(Width, Height);
            var c = root.gameObject.AddComponent<Card>();
            var v = root.gameObject.AddComponent<GenderCardView>(); v.gender = g; v.card = c;

            // the gold glow of the chosen card lies behind it
            v.badge = SlantKit.Pic("CheckBadge", root, art.boxGlow, new Color(1f, 0.76f, 0.1f, 0.95f)); v.badge.type = Image.Type.Sliced; v.badge.pixelsPerUnitMultiplier = 1.7f;
            UiFactory.Place(v.badge.rectTransform, mid, mid, Vector2.zero, new Vector2(Width + 72f, Height + 72f));
            var frame = SlantKit.Pic("Frame", root, art.portraitBox); frame.raycastTarget = true;
            c.Init(t, frame, null, null); frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = mid; frame.rectTransform.sizeDelta = new Vector2(Width, Height); c.normal = art.portraitBox; c.selected = art.portraitBoxOn;
            v.selectArea = frame.gameObject.AddComponent<Button>(); v.selectArea.targetGraphic = frame; v.selectArea.transition = Selectable.Transition.None;
            v.badgeCheck = SlantKit.Pic("Check", v.badge.transform, art.flagRingOn, new Color(1f, 1f, 1f, 0f)); UiFactory.Stretch(v.badgeCheck.rectTransform);

            v.glowImage = SlantKit.Pic("Glow", root, t.glow, new Color(0.55f, 0.66f, 0.9f, 0.18f));
            UiFactory.Place(v.glowImage.rectTransform, top, mid, new Vector2(0f, -200f), new Vector2(400f, 400f));

            int o = g == Gender.Male ? 0 : 3;
            v.jacket = Layer(t, root, "Jacket", t.portraits[o]);
            v.skin = Layer(t, root, "Skin", t.portraits[o + 1]);
            v.hair = Layer(t, root, "Hair", t.portraits[o + 2]);
            v.customPortrait = Layer(t, root, "CustomPortrait", null); v.customPortrait.gameObject.SetActive(false);
            v.libraryPortrait = Layer(t, root, "LibraryPortrait", null); v.libraryPortrait.gameObject.SetActive(false);
            // bottom edge of the pictures at 362 layout pixels, as in the layout
            foreach (var im in new[] { v.jacket, v.skin, v.hair, v.customPortrait, v.libraryPortrait }) UiFactory.Place(im.rectTransform, top, mid, new Vector2(0f, -240f), new Vector2(340f, 425f));
            foreach (var im in new[] { v.jacket, v.skin, v.hair }) im.rectTransform.sizeDelta = new Vector2(360f, 360f);

            // look arrows and the "3 / 10" counter under the portrait
            UIButton Arrow(string name, Sprite icon, float x)
            {
                var hit = SlantKit.Pic(name, root, null, new Color(0f, 0f, 0f, 0f)); UiFactory.Place(hit.rectTransform, top, mid, new Vector2(x, -495f), new Vector2(96f, 96f));
                var b = SlantKit.MakeButton(hit, 1f); hit.type = Image.Type.Simple; b.Mark(ButtonVariant.SquareRed);
                b.icon = SlantKit.Pic("Icon", hit.transform, icon, SlantKit.Gold); UiFactory.Place(b.icon.rectTransform, mid, mid, Vector2.zero, new Vector2(48f, 48f));
                return b;
            }
            v.prevButton = Arrow("Prev", art.iconLeft, -156f); v.nextButton = Arrow("Next", art.iconRight, 156f);
            v.counter = SlantKit.Text(art, "Counter", root, "1 / 10", SlantWeight.Bold, 26f, Color.white, TextAlignmentOptions.Center);
            UiFactory.Place(v.counter.rectTransform, top, mid, new Vector2(0f, -495f), new Vector2(180f, 40f));
            v.label = SlantKit.Text(art, "Title", root, g == Gender.Male ? "MALE" : "FEMALE", SlantWeight.Black, 44f, Color.white, TextAlignmentOptions.Center);
            UiFactory.Place(v.label.rectTransform, top, mid, new Vector2(0f, -569f), new Vector2(Width - 30f, 66f));

            v.SetColor(ProfileFlow.ColorFor(0)); v.SetSelected(false);
            return v;
        }

        static Image Layer(UITheme t, Transform parent, string name, Sprite s)
        {
            var im = UiFactory.CreateImage(name, parent, Color.white); im.sprite = s; im.raycastTarget = false; im.preserveAspect = true;
            return im;
        }

        /// <summary>Hair and jacket take the profile's avatar colour (hair a bit darker).</summary>
        public void SetColor(Color avatar)
        {
            jacket.color = avatar; hair.color = new Color(avatar.r * 0.55f, avatar.g * 0.55f, avatar.b * 0.55f, 1f);
            RefreshPortrait();
        }

        /// <summary>Binds the library (null = none: only the placeholder / portraitSprite is shown) and shows the given look.</summary>
        public void SetLibrary(CharacterLibrary library, int index) { _library = library; ShowLook(index); }

        public int LookCount => _library != null && _library.Count(gender) > 0 ? _library.Count(gender) : CharacterLibrary.LooksPerGender;

        /// <summary>Shows look `index` (wrapped 0..count-1) and updates the counter.</summary>
        public void ShowLook(int index)
        {
            lookIndex = CharacterLibrary.Wrap(index, LookCount);
            if (counter != null) counter.text = (lookIndex + 1) + " / " + LookCount;
            RefreshPortrait();
        }

        /// <summary>Step to the next (+1) or previous (-1) look, wrapping around.</summary>
        public void Browse(int delta) { ShowLook(lookIndex + delta); }

        /// <summary>The portrait that is currently chosen from the library (null when missing).</summary>
        public Sprite LibrarySprite { get { var e = _library != null ? _library.Get(gender, lookIndex) : null; return e != null ? e.portrait : null; } }

        void RefreshPortrait()
        {
            var lib = LibrarySprite;
            bool haveLib = lib != null, haveCustom = !haveLib && portraitSprite != null, generated = !haveLib && !haveCustom;
            libraryPortrait.sprite = lib; libraryPortrait.gameObject.SetActive(haveLib);
            customPortrait.sprite = portraitSprite; customPortrait.gameObject.SetActive(haveCustom);
            jacket.gameObject.SetActive(generated); skin.gameObject.SetActive(generated); hair.gameObject.SetActive(generated);
        }

        public void SetSelected(bool selected) { card.SetSelected(selected); badge.gameObject.SetActive(selected); }
    }
}
