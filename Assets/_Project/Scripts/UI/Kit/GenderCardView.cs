using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One gender card: cut-corner frame (green rim + check badge when selected), a stylised driver bust and the MALE / FEMALE label. Fields are assigned by <see cref="Build"/> and saved in the prefab.</summary>
    public sealed class GenderCardView : MonoBehaviour
    {
        public const float Width = 520f, Height = 600f;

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
            var c = KitFactory.CreateCard(t, parent, "", g == Gender.Male ? "MALE" : "FEMALE", new Vector2(Width, Height));
            c.name = g + "Card";
            var tag = c.transform.Find("Tag"); if (tag != null) tag.gameObject.SetActive(false);
            var v = c.gameObject.AddComponent<GenderCardView>(); v.gender = g; v.card = c;
            v.label = c.transform.Find("Title").GetComponent<TextMeshProUGUI>(); v.label.fontSize = t.bodySize + 8;
            v.selectArea = c.frame.gameObject.AddComponent<Button>(); v.selectArea.targetGraphic = c.frame; v.selectArea.transition = Selectable.Transition.None;
            var mid = new Vector2(0.5f, 0.5f);

            v.glowImage = UiFactory.CreateImage("Glow", c.transform, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 0.45f)); v.glowImage.sprite = t.glow; v.glowImage.raycastTarget = false;
            UiFactory.Place(v.glowImage.rectTransform, mid, mid, new Vector2(0, 40), new Vector2(430, 430));

            const float PortraitH = 350f, PortraitW = PortraitH * 0.8f, PortraitY = 112f;   // 512 x 640 portrait, above the arrows row
            int o = g == Gender.Male ? 0 : 3;
            v.jacket = Layer(t, c.transform, "Jacket", t.portraits[o]);
            v.skin = Layer(t, c.transform, "Skin", t.portraits[o + 1]);
            v.hair = Layer(t, c.transform, "Hair", t.portraits[o + 2]);
            v.customPortrait = Layer(t, c.transform, "CustomPortrait", null); v.customPortrait.gameObject.SetActive(false);
            v.libraryPortrait = Layer(t, c.transform, "LibraryPortrait", null); v.libraryPortrait.gameObject.SetActive(false);
            foreach (var im in new[] { v.jacket, v.skin, v.hair, v.customPortrait, v.libraryPortrait }) im.rectTransform.anchoredPosition = new Vector2(0, PortraitY);
            v.libraryPortrait.rectTransform.sizeDelta = new Vector2(PortraitW, PortraitH);
            v.customPortrait.rectTransform.sizeDelta = new Vector2(PortraitW, PortraitH);
            foreach (var im in new[] { v.jacket, v.skin, v.hair }) im.rectTransform.sizeDelta = new Vector2(300, 300);
            v.glowImage.rectTransform.anchoredPosition = new Vector2(0, PortraitY);

            // LEFT / RIGHT square icon buttons (no shimmer) and the "3 / 10" counter under the portrait
            v.prevButton = KitFactory.Button(t, "Prev", c.transform, "", ButtonVariant.SquareRed, new Vector2(70, 70), UiIcon.Back, null, false);
            v.nextButton = KitFactory.Button(t, "Next", c.transform, "", ButtonVariant.SquareRed, new Vector2(70, 70), UiIcon.Next, null, false);
            var bot = new Vector2(0.5f, 0f);
            UiFactory.Place((RectTransform)v.prevButton.transform, bot, bot, new Vector2(-150, 140), new Vector2(70, 70));
            UiFactory.Place((RectTransform)v.nextButton.transform, bot, bot, new Vector2(150, 140), new Vector2(70, 70));
            v.counter = KitFactory.Text(t, "Counter", c.transform, "1 / 10", t.bodySize - 4, TextAlignmentOptions.Center, true);
            UiFactory.Place(v.counter.rectTransform, bot, bot, new Vector2(0, 140), new Vector2(180, 56));

            v.badge = UiFactory.CreateImage("CheckBadge", c.transform, UiKitDark(t)); v.badge.sprite = t.circle; v.badge.raycastTarget = false;   // dark outer ring ...
            UiFactory.Place(v.badge.rectTransform, mid, mid, new Vector2(196, 246), new Vector2(80, 80));
            var fill = UiFactory.CreateImage("Fill", v.badge.transform, new Color(0.13f, 0.85f, 0.54f)); fill.sprite = t.circle; fill.raycastTarget = false;   // ... with the green disc inside
            UiFactory.Place(fill.rectTransform, mid, mid, Vector2.zero, new Vector2(66, 66));
            v.badgeCheck = UiFactory.CreateImage("Check", fill.transform, Color.white); v.badgeCheck.sprite = t.Icon(UiIcon.Check); v.badgeCheck.raycastTarget = false; v.badgeCheck.preserveAspect = true;
            UiFactory.Place(v.badgeCheck.rectTransform, mid, mid, Vector2.zero, new Vector2(46, 46));
            v.SetColor(ProfileFlow.ColorFor(0)); v.SetSelected(false);
            return v;
        }

        static Color UiKitDark(UITheme t) => new Color(0.01f, 0.03f, 0.06f, 1f);

        static Image Layer(UITheme t, Transform parent, string name, Sprite s)
        {
            var im = UiFactory.CreateImage(name, parent, Color.white); im.sprite = s; im.raycastTarget = false; im.preserveAspect = true;
            UiFactory.Place(im.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(380, 380));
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
