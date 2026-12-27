using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One card of the Mode Selection screen. The whole card is the button (UIButton gives the press scale); the PLAY pill is only a picture of it.</summary>
    public sealed class ModeCardView : MonoBehaviour
    {
        public GameMode mode;
        public UIButton button;
        public Image frame, inset, icon, border, pill, lockIcon;   // icon = the card picture
        public TextMeshProUGUI title, description, pillLabel;
        public UIShimmer shimmer;
        public bool Locked { get; private set; }

        [SerializeField] Sprite _card, _cardLocked, _inset, _insetLocked, _pillOn, _pillOff;   // set by SetSprites at build time; serialized
        [SerializeField] Sprite _border, _borderLocked, _picture, _pictureLocked;

        public void SetPictures(Sprite picture, Sprite locked) { _picture = picture; _pictureLocked = locked; }

        public void SetSprites(ModeArt art, UITheme t) { _card = art.card; _cardLocked = art.cardLocked; _inset = art.inset; _insetLocked = art.insetLocked; _border = art.border; _borderLocked = art.borderLocked; _pillOn = t.Button(ButtonVariant.Green).normal; _pillOff = t.Button(ButtonVariant.Green).disabled; }

        /// <summary>Locked = grey frame, darkened picture, grey pill with a lock and the unlock level. Unlocked = the normal blue / green look. Set on binding only.</summary>
        public void SetLocked(bool locked, int unlockLevel)
        {
            Locked = locked;
            frame.sprite = locked ? _cardLocked : _card;
            inset.sprite = locked ? _insetLocked : _inset;
            border.sprite = locked ? _borderLocked : _border;
            icon.sprite = locked ? _pictureLocked : _picture;
            description.color = locked ? new Color(0.78f, 0.82f, 0.9f) : new Color(0.84f, 0.92f, 1f);
            pill.sprite = locked ? _pillOff : _pillOn;
            lockIcon.gameObject.SetActive(locked);
            pillLabel.text = locked ? "LEVEL " + unlockLevel : "PLAY";
            pillLabel.color = locked ? Color.white : new Color(0.02f, 0.12f, 0.07f);
            pillLabel.outlineWidth = locked ? 0.2f : 0f;
            var r = pillLabel.rectTransform; r.offsetMin = new Vector2(locked ? 100f : 30f, 0f); r.offsetMax = new Vector2(-30f, 0f);
        }
    }
}
