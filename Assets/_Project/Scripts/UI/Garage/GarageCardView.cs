using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum CarCardState { Selected, Owned, Locked }

    /// <summary>One card of the car strip. A tap previews the car.</summary>
    public sealed class GarageCardView : MonoBehaviour
    {
        public UIButton button;
        public Image face, glow, thumbnail, padlock;
        public TextMeshProUGUI title, locked;
        public string carId;

        public CarCardState State { get; private set; }

        public void SetState(CarCardState state, GarageArt art)
        {
            State = state;
            var sprite = state == CarCardState.Selected ? art.cardSelected : state == CarCardState.Owned ? art.cardOwned : art.cardLocked;
            button.UseSet(sprite, sprite, sprite);
            bool isLocked = state == CarCardState.Locked;
            glow.enabled = state == CarCardState.Selected;
            padlock.gameObject.SetActive(isLocked);
            locked.gameObject.SetActive(isLocked);
            thumbnail.color = isLocked ? new Color(0.5f, 0.5f, 0.5f, 1f) : Color.white;
        }
    }
}
