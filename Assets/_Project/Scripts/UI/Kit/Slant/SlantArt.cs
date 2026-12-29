using TMPro;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_73: everything the slanted "night taxi" style needs: painted sprites, the Barlow Condensed fonts and the metal title material. Built by "Real Drive > UI > Build Slant Style" into Resources/SlantArt.asset.
    /// All slanted plates are 3-sliced: the slant sits in the left and right border, so one sprite serves every size (<see cref="SlantKit.Plate"/> sets how many units the slant is wide).
    /// </summary>
    public sealed class SlantArt : ScriptableObject
    {
        public const string ResourceName = "SlantArt";
        /// <summary>Width of the slant in every plate sprite, in texture pixels.</summary>
        public const float SlantPixels = 48f;

        [Header("Fonts (Barlow Condensed Italic, OFL)")]
        public TMP_FontAsset semiBold, bold, black;
        [Tooltip("Black weight with a soft shadow.")] public Material blackShadow;
        [Tooltip("Black weight with the metal gradient, the light band and a shadow.")] public Material metal;

        [Header("Plates (3-sliced)")]
        public Sprite glass, glassDark, gold, goldDisabled, goldEdge, cardEdge, steelEdge, plate;
        [Header("Lines and accents")]
        [Tooltip("Gold to transparent: the thin line on top of every glass panel.")] public Sprite topLine;
        [Tooltip("Slanted gold bar on the left edge of a menu row.")] public Sprite rowAccent;
        public Sprite checker, chevron, streak, dot, flare;
        [Header("Glows")]
        public Sprite startGlow, cardGlow;
        [Header("Level road")]
        public Sprite hexDone, hexCurrent, hexLocked, hexRing, hexSelect, shadow, starGold, starEmpty, cabSign;
        [Header("Icons")]
        public Sprite iconGarage, iconGift, iconVideo, iconGear, iconBack, iconNext, iconLock, iconLockGrey, iconPerson, iconCoin, iconStar, iconPlus;
        [Header("Backgrounds")]
        public Sprite menuBackground, menuBackgroundBlur, menuShade, levelShade;
        [Header("Daily Reward, Free Coins, Settings (PROMPT_74)")]
        public Sprite pageShade, dailyShade, cardBox, cardBoxOn, boxGlow, goldFade, tile, settingsRow, segmentOff, switchOn, switchOff, knob, sliderFill;
        public Sprite iconCheck, iconClose, iconSound, iconMusic, iconVibration, iconGraphics, iconControls, iconSensitivity;
        public Sprite coin, coinStack, pouch, camera, cityTaxi;
        [Header("Pause, Level Complete, Level Failed (PROMPT_75)")]
        public Material metalGold, metalRed;
        public Sprite pauseRow, statRow, darkButton, greenButton, roundButton, roundButtonOff, adFrame, sideShadePause, sideShadeResult, resultStarOn, resultStarOff, resultStarGlow;
        public Sprite iconPlay, iconRetry, iconHome, iconAdVideo, iconChevrons, iconMuteSlash;

        [Header("First start and pop-ups (PROMPT_76)")]
        public Sprite dialogBox, redButton, portraitBox, portraitBoxOn, flagRing, flagRingOn, flagGloss, dotGloss, dotRing;
        public Sprite iconShield, iconCross, iconLeft, iconRight;

        [Header("Screen colours: blue = garage and settings, purple = daily reward, green = coins")]
        public Sprite bluePlate, purplePlate, greenHead, purpleHead, goldHead, white, fadeRight, fadeDown;
        public Sprite iconGarageWhite, iconGiftWhite, iconVideoWhite;

        static SlantArt _cached;
        public static SlantArt Load() { if (_cached == null) _cached = Resources.Load<SlantArt>(ResourceName); return _cached; }

        /// <summary>The asset, or a clear message what to run.</summary>
        public static SlantArt Need()
        {
            var a = Load();
            if (a == null || a.glass == null || a.black == null || a.metal == null) throw new System.InvalidOperationException("SlantArt missing: run Real Drive > UI > Build Slant Style first.");
            return a;
        }
    }
}
