using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One profile slot card: either a filled driver (avatar, name, level, coins, PLAY, EDIT, delete) or an empty slot (+, NEW DRIVER, CREATE). All fields are assigned by <see cref="Build"/> and saved in the prefab.</summary>
    public sealed class ProfileCardView : MonoBehaviour
    {
        public const float Width = 480f, Height = 600f;

        public int slot;
        public Card card;
        public GameObject filledRoot, emptyRoot;
        public Image avatarRing, avatarCircle, avatarIcon;
        public TextMeshProUGUI nameText, levelText, coinsText;
        public UIButton playButton, deleteButton, createButton, editButton;
        public Button selectArea;
        public bool IsFilled { get; private set; }

        public static ProfileCardView Build(UITheme t, Transform parent, int slotNumber)
        {
            var c = KitFactory.CreateCard(t, parent, "SLOT " + slotNumber, "", new Vector2(Width, Height));
            c.name = "ProfileCard" + slotNumber;
            var title = c.transform.Find("Title"); if (title != null) title.gameObject.SetActive(false);   // the kit card's bottom title is not used here
            var v = c.gameObject.AddComponent<ProfileCardView>(); v.slot = slotNumber; v.card = c;
            v.selectArea = c.frame.gameObject.AddComponent<Button>(); v.selectArea.targetGraphic = c.frame; v.selectArea.transition = Selectable.Transition.None;
            var tc = new Vector2(0.5f, 0.5f);

            // ---- filled
            var f = UiFactory.CreateRect("Filled", c.transform); UiFactory.Stretch(f); v.filledRoot = f.gameObject;
            v.avatarRing = UiFactory.CreateImage("AvatarRing", f, Color.white); v.avatarRing.sprite = t.circle; v.avatarRing.raycastTarget = false;
            UiFactory.Place(v.avatarRing.rectTransform, tc, tc, new Vector2(0, 100), new Vector2(190, 190));
            v.avatarCircle = UiFactory.CreateImage("AvatarCircle", f, Color.white); v.avatarCircle.sprite = t.circle; v.avatarCircle.raycastTarget = false;
            UiFactory.Place(v.avatarCircle.rectTransform, tc, tc, new Vector2(0, 100), new Vector2(172, 172));
            v.avatarIcon = UiFactory.CreateImage("Person", f, Color.white); v.avatarIcon.sprite = t.Icon(UiIcon.Person); v.avatarIcon.raycastTarget = false; v.avatarIcon.preserveAspect = true;
            UiFactory.Place(v.avatarIcon.rectTransform, tc, tc, new Vector2(0, 100), new Vector2(112, 112));

            v.nameText = KitFactory.Text(t, "Name", f, "DRIVER", t.bodySize + 4, TextAlignmentOptions.Center, true);
            UiFactory.Place(v.nameText.rectTransform, tc, tc, new Vector2(0, -25), new Vector2(440, 56));
            v.levelText = KitFactory.Text(t, "Level", f, "LEVEL 1", t.smallSize + 4, TextAlignmentOptions.Center, false, t.cyan);
            UiFactory.Place(v.levelText.rectTransform, tc, tc, new Vector2(0, -72), new Vector2(440, 40));
            var coin = UiFactory.CreateImage("Coin", f, Color.white); coin.sprite = t.Icon(UiIcon.Coin); coin.raycastTarget = false;
            UiFactory.Place(coin.rectTransform, tc, tc, new Vector2(-70, -122), new Vector2(46, 46));
            v.coinsText = KitFactory.Text(t, "Coins", f, "0", t.bodySize, TextAlignmentOptions.Left, true, t.yellow);
            UiFactory.Place(v.coinsText.rectTransform, tc, new Vector2(0f, 0.5f), new Vector2(-38, -122), new Vector2(190, 50));
            v.playButton = KitFactory.Button(t, "Play", f, "PLAY", ButtonVariant.Green, new Vector2(300, 92), UiIcon.None);
            UiFactory.Place((RectTransform)v.playButton.transform, tc, tc, new Vector2(0, -218), new Vector2(300, 92));
            v.deleteButton = KitFactory.Button(t, "Delete", f, "", ButtonVariant.SquareRed, new Vector2(66, 66), UiIcon.Trash);
            UiFactory.Place((RectTransform)v.deleteButton.transform, tc, tc, new Vector2(172, 228), new Vector2(66, 66));
            v.editButton = KitFactory.Button(t, "Edit", f, "EDIT", ButtonVariant.Blue, new Vector2(124, 66));
            UiFactory.Place((RectTransform)v.editButton.transform, tc, tc, new Vector2(-143, 228), new Vector2(124, 66));
            v.editButton.label.rectTransform.offsetMin = new Vector2(18f, 0f); v.editButton.label.rectTransform.offsetMax = new Vector2(-18f, 0f);

            // ---- empty
            var e = UiFactory.CreateRect("Empty", c.transform); UiFactory.Stretch(e); v.emptyRoot = e.gameObject;
            var plus = UiFactory.CreateImage("BigPlus", e, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 0.9f)); plus.sprite = t.Icon(UiIcon.Plus); plus.raycastTarget = false; plus.preserveAspect = true;
            UiFactory.Place(plus.rectTransform, tc, tc, new Vector2(0, 80), new Vector2(150, 150));
            var nd = KitFactory.Text(t, "NewDriver", e, "NEW DRIVER", t.bodySize + 4, TextAlignmentOptions.Center, true);
            UiFactory.Place(nd.rectTransform, tc, tc, new Vector2(0, -62), new Vector2(440, 56));
            v.createButton = KitFactory.Button(t, "Create", e, "CREATE", ButtonVariant.Blue, new Vector2(300, 92));
            UiFactory.Place((RectTransform)v.createButton.transform, tc, tc, new Vector2(0, -218), new Vector2(300, 92));
            v.SetEmpty();
            return v;
        }

        public void SetFilled(string driverName, int level, int coins, int colorIndex)
        {
            IsFilled = true; filledRoot.SetActive(true); emptyRoot.SetActive(false);
            nameText.text = driverName; levelText.text = "LEVEL " + level; coinsText.text = coins.ToString("N0");
            avatarCircle.color = ProfileFlow.ColorFor(colorIndex);
        }

        public void SetEmpty() { IsFilled = false; filledRoot.SetActive(false); emptyRoot.SetActive(true); }
        public void SetSelected(bool selected) { card.SetSelected(selected); }
    }
}
