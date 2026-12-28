using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One card of the Mode Selection screen. The whole card is the button (UIButton gives the press scale); the PLAY plate is only a picture of it.</summary>
    public sealed class ModeCardView : MonoBehaviour
    {
        /// <summary>The PLAY plate becomes this large (layout pixels) when it shows a lock and the unlock level.</summary>
        public static readonly Vector2 LockedPill = new Vector2(176f, 58f);

        public GameMode mode;
        public UIButton button;
        [Tooltip("The slanted card; its edge is the coloured rim.")] public Image frame;
        [Tooltip("The card picture.")] public SlantPicture icon;
        public Image pill, pillLine, lockIcon;
        public TextMeshProUGUI title, description, pillLabel;
        public UIShimmer shimmer;
        public bool Locked { get; private set; }

        [SerializeField] Sprite _card, _cardLocked, _pillOn, _pillOff;   // set by SetSprites at build time; serialized
        [SerializeField] Sprite _picture, _pictureLocked;
        [SerializeField] Vector2 _pillSize;

        public void SetPictures(Sprite picture, Sprite locked) { _picture = picture; _pictureLocked = locked; }

        public void SetSprites(SlantArt art) { _card = art.cardEdge; _cardLocked = art.steelEdge; _pillOn = art.gold; _pillOff = art.glass; }

        /// <summary>Locked = steel rim, darkened picture, glass plate with a lock and the unlock level. Unlocked = gold rim and gold PLAY. Set on binding only.</summary>
        public void SetLocked(bool locked, int unlockLevel)
        {
            if (_pillSize == Vector2.zero) _pillSize = pill.rectTransform.sizeDelta;
            Locked = locked;
            var edge = locked ? _cardLocked : _card; frame.sprite = edge; button.SetupSprites(edge); SlantKit.Plate(frame, ModeSelectionScreen.CardSlant);   // the button puts its own sprite back on release
            icon.sprite = locked ? _pictureLocked : _picture;
            pill.sprite = locked ? _pillOff : _pillOn; SlantKit.Plate(pill, locked ? SlantKit.Slant : 22f); pill.rectTransform.sizeDelta = locked ? LockedPill * SlantKit.U : _pillSize;
            pillLine.gameObject.SetActive(locked); lockIcon.gameObject.SetActive(locked);
            pillLabel.text = locked ? "LEVEL " + unlockLevel : "PLAY";
            pillLabel.color = locked ? Color.white : SlantKit.Ink; pillLabel.fontSizeMax = (locked ? 30f : mode == GameMode.TaxiMissions ? 50f : 35f) * SlantKit.U;
            var r = pillLabel.rectTransform; r.offsetMin = new Vector2(locked ? 80f : 16f, 0f); r.offsetMax = new Vector2(locked ? -20f : -16f, 0f);
        }
    }
}
