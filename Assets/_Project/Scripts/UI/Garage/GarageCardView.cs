using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum CarCardState { Selected, Owned, Locked }

    /// <summary>One card of the car strip. A tap previews the car. The selected car has a gold face and edge; a locked one is darker, with a padlock.</summary>
    public sealed class GarageCardView : MonoBehaviour
    {
        public UIButton button;
        public Image face, glow, thumbnail, padlock;
        public TextMeshProUGUI title, locked;
        public string carId;
        public Sprite normalFace, selectedFace;

        public CarCardState State { get; private set; }

        public void SetState(CarCardState state)
        {
            State = state;
            var sprite = state == CarCardState.Selected ? selectedFace : normalFace;
            button.UseSet(sprite, sprite, sprite);
            var skew = face.GetComponent<SlantSkew>(); if (skew != null) { skew.enabled = state == CarCardState.Selected; face.SetVerticesDirty(); }   // the gold box is upright art; lean it like the others
            bool isLocked = state == CarCardState.Locked;
            glow.enabled = state == CarCardState.Selected;
            padlock.gameObject.SetActive(isLocked);
            locked.gameObject.SetActive(state != CarCardState.Owned);
            locked.text = isLocked ? "LOCKED" : "SELECTED";
            locked.color = isLocked ? SlantKit.Hex(0xcbd3e2) : SlantKit.Gold;
            var at = locked.rectTransform.anchoredPosition; at.x = (isLocked ? 38f : 22f) * SlantKit.U; locked.rectTransform.anchoredPosition = at;
            thumbnail.color = isLocked ? new Color(0.65f, 0.65f, 0.65f, 1f) : Color.white;
        }
    }
}
