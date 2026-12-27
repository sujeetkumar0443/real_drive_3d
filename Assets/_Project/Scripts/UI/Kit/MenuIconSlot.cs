using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>The replaceable icon of a menu card: assign another Sprite here and the Image follows (also in the editor, through OnValidate).</summary>
    [DisallowMultipleComponent]
    public sealed class MenuIconSlot : MonoBehaviour
    {
        public Sprite sprite;
        public Image image;

        public void Apply() { if (image != null && image.sprite != sprite) image.sprite = sprite; if (image != null) image.enabled = sprite != null; }
        void OnValidate() { Apply(); }
    }
}
