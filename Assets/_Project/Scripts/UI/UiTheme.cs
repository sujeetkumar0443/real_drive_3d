using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>PLACEHOLDER look for the level UI in ONE place (colours, sizes), so Prompt 12 can restyle every level screen by editing this file or swapping the values.</summary>
    public static class UiTheme
    {
        public static readonly Color Panel = new Color(0f, 0f, 0f, 0.62f);
        public static readonly Color PanelStrong = new Color(0.05f, 0.07f, 0.1f, 0.94f);
        public static readonly Color Button = new Color(0.18f, 0.45f, 0.85f, 1f);
        public static readonly Color ButtonLocked = new Color(0.25f, 0.25f, 0.28f, 1f);
        public static readonly Color Good = new Color(0.35f, 0.9f, 0.45f, 1f);
        public static readonly Color Bad = new Color(0.95f, 0.35f, 0.3f, 1f);
        public static readonly Color Gold = new Color(1f, 0.82f, 0.2f, 1f);
        public static readonly Color Text = Color.white;
        public static readonly Color MarkerPickup = new Color(1f, 0.85f, 0.15f, 1f);
        public static readonly Color MarkerDrop = new Color(0.25f, 0.95f, 0.4f, 1f);

        public const int TitleSize = 64, BodySize = 36, SmallSize = 28, HudSize = 40;
        public const string StarOn = "*", StarOff = "-", LockText = "LOCKED";

        /// <summary>"***", "**-", "*--" ...</summary>
        public static string Stars(int stars)
        {
            stars = Mathf.Clamp(stars, 0, 3);
            return new string('*', stars) + new string('-', 3 - stars);
        }
    }
}
