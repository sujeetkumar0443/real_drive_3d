using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RealDrive.UI
{
    public enum ButtonVariant { Green, Orange, Yellow, Blue, Red, SquareRed }

    public enum UiIcon { None = -1, Coin, Star, Lock, Back, Settings, Garage, Play, Pause, Home, Retry, Next, Gift, Store, Shop, Sound, Car, Plus, Trash, Person, Close, Check }

    [Serializable]
    public struct ButtonSet { public Sprite normal, pressed, disabled; }

    /// <summary>
    /// The one place to restyle the new UI: colours, the TMP font, every kit sprite and sizes. Filled by the editor tool "Real Drive > UI > Build UI Kit".
    /// (Not the same as the older static <see cref="UiTheme"/>, which only holds the placeholder level-screen colours.)
    /// </summary>
    [CreateAssetMenu(fileName = "UITheme", menuName = "Real Drive/UI Theme")]
    public sealed class UITheme : ScriptableObject
    {
        public const string ResourceName = "UITheme";

        [Header("Font")]
        public TMP_FontAsset font;

        [Header("Colours")]
        public Color navy = new Color(0.04f, 0.07f, 0.16f, 1f);
        public Color navyLight = new Color(0.10f, 0.18f, 0.34f, 1f);
        public Color cyan = new Color(0.30f, 0.92f, 1f, 1f);
        public Color electricBlue = new Color(0.20f, 0.45f, 1f, 1f);
        public Color green = new Color(0.25f, 0.95f, 0.65f, 1f);
        public Color yellow = new Color(1f, 0.85f, 0.2f, 1f);
        public Color red = new Color(0.95f, 0.2f, 0.25f, 1f);
        public Color text = Color.white;
        public Color textOutline = new Color(0.02f, 0.04f, 0.1f, 1f);
        public Color mutedText = new Color(0.65f, 0.78f, 0.9f, 1f);

        [Header("Sizes (reference 1920x1080)")]
        public float topBarHeight = 110f;
        public float buttonHeight = 100f;
        public int titleSize = 92, bodySize = 38, buttonTextSize = 42, smallSize = 26;
        public float transitionSeconds = 0.2f;

        [Header("Buttons")]
        public ButtonSet green_, orange_, yellow_, blue_, red_, squareRed_;

        [Header("Frames and panels")]
        public Sprite roundedRect, panel, cardFrame, cardFrameSelected, tag;
        public Sprite sliderTrack, sliderFill, sliderHandle, selectorOff, selectorOn, progressTrack, progressFill;
        public Sprite topBarBand, coinPill, plusButton, avatarFrame, glow, lightStreak;
        [Tooltip("Plain white disc (avatar circles, colour pickers).")] public Sprite circle;

        [Header("Gender portraits (index: jacket, skin, hair for male, then for female)")]
        public Sprite[] portraits = new Sprite[6];

        [Header("Shimmer")]
        [Tooltip("Master switch for the light sweep on the main buttons (also see UIShimmer.Enabled for a runtime Settings option).")] public bool shimmerEnabled = true;
        public Sprite shimmerStreak;

        [Header("Brand")]
        [Tooltip("The OPEN CITY TAXI logo (transparent picture) of Splash and Loading. Set by Real Drive > UI > Build Logo.")] public Sprite logo;

        [Header("Screen background")]
        [Tooltip("Plain dark navy vertical gradient used by every screen until a real background sprite is assigned on the screen.")] public Sprite backgroundGradient;

        [Header("Icons (index = UiIcon)")]
        public Sprite[] icons = new Sprite[Enum.GetValues(typeof(UiIcon)).Length - 1];

        public ButtonSet Button(ButtonVariant v)
        {
            switch (v)
            {
                case ButtonVariant.Orange: return orange_;
                case ButtonVariant.Yellow: return yellow_;
                case ButtonVariant.Blue: return blue_;
                case ButtonVariant.Red: return red_;
                case ButtonVariant.SquareRed: return squareRed_;
                default: return green_;
            }
        }

        public Sprite Icon(UiIcon i) { int k = (int)i; return k >= 0 && icons != null && k < icons.Length ? icons[k] : null; }

        /// <summary>Everything the kit needs; lists what is missing.</summary>
        public bool Validate(List<string> missing)
        {
            void Need(UnityEngine.Object o, string n) { if (o == null) missing.Add(n); }
            Need(font, "font");
            foreach (ButtonVariant v in Enum.GetValues(typeof(ButtonVariant)))
            {
                var b = Button(v);
                Need(b.normal, v + ".normal"); Need(b.pressed, v + ".pressed"); Need(b.disabled, v + ".disabled");
            }
            Need(roundedRect, "roundedRect"); Need(panel, "panel"); Need(cardFrame, "cardFrame"); Need(cardFrameSelected, "cardFrameSelected"); Need(tag, "tag");
            Need(sliderTrack, "sliderTrack"); Need(sliderFill, "sliderFill"); Need(sliderHandle, "sliderHandle"); Need(selectorOff, "selectorOff"); Need(selectorOn, "selectorOn");
            Need(progressTrack, "progressTrack"); Need(progressFill, "progressFill"); Need(topBarBand, "topBarBand"); Need(coinPill, "coinPill"); Need(plusButton, "plusButton");
            Need(backgroundGradient, "backgroundGradient"); Need(avatarFrame, "avatarFrame"); Need(glow, "glow"); Need(lightStreak, "lightStreak"); Need(circle, "circle"); Need(logo, "logo"); Need(shimmerStreak, "shimmerStreak");
            if (portraits == null || portraits.Length != 6) missing.Add("portraits"); else for (int k = 0; k < 6; k++) Need(portraits[k], "portrait " + k);
            foreach (UiIcon i in Enum.GetValues(typeof(UiIcon))) if (i != UiIcon.None) Need(Icon(i), "icon " + i);
            return missing.Count == 0;
        }

        public static UITheme Load() => Resources.Load<UITheme>(ResourceName);
    }
}
