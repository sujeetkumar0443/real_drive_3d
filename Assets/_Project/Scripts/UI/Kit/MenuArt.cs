using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// The drawn frames of the main menu (banner cards, START, small buttons, top bar parts). Our own procedural art, built by "Real Drive > UI > Build Menu Art" into Resources/MenuArt.asset.
    /// Every sprite is replaceable. All are drawn at 2x (200 pixels per unit = 1 reference pixel per 2 texels).
    /// </summary>
    public sealed class MenuArt : ScriptableObject
    {
        public const string ResourceName = "MenuArt";

        [Header("Top bar")]
        public Sprite topBar, backButton, avatarFrame, levelChip, coinsPill, plusButton;
        [Header("Banner cards")]
        public Sprite chevron, cardPurple, cardGold, cardBlue, garageCard, startButton, indigoButton, readyBadge;
        [Tooltip("Black to transparent, left to right (the seam of the shifted background).")] public Sprite edgeFade;

        static MenuArt _cached;
        public static MenuArt Load() { if (_cached == null) _cached = Resources.Load<MenuArt>(ResourceName); return _cached; }
    }
}

