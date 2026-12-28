using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// Painted / chosen art of the gameplay HUD (Resources/GameplayHudArt.asset, written by "Real Drive > UI > Build Gameplay HUD"): the glass pad faces, shadow, rings, bars, world-marker ring and beam, and the
    /// the owner icon of the horn, the parts of the map box and the digital speedometer. When <see cref="horn"/> is empty the HUD paints a placeholder; run the builder again after icon_horn.png appears.
    /// </summary>
    public sealed class GameplayHudArt : ScriptableObject
    {
        public const string ResourceName = "GameplayHudArt";

        [Tooltip("Dark glass pad, 9-slice, corner radius 30.")] public Sprite pad;
        [Tooltip("Same with corner radius 34 (accelerator).")] public Sprite padBig;
        [Tooltip("Soft drop shadow behind a pad (9-slice, drawn 14 px larger).")] public Sprite padShadow;
        [Tooltip("White ring on the pad border; tinted yellow / orange for the glow.")] public Sprite padRing;
        [Tooltip("Dark pill (speed pill, mood bar track), 9-slice.")] public Sprite pillDark;
        [Tooltip("Mood bar: darker track, white fill (coloured by UiGradient), gloss and bottom edge on top. 9-slice.")] public Sprite moodTrack, moodFill, moodGloss;
        [Tooltip("Thin ring lying on the ground at the world marker.")] public Sprite groundRing;
        [Tooltip("Soft trapezoid light beam of the world marker.")] public Sprite beam;

        [Header("Steering (PROMPT_53)")]
        [Tooltip("The steering wheel picture, cyan marker at the top.")] public Sprite wheel;
        [Tooltip("Bright ring over the wheel's rim while it is touched.")] public Sprite wheelRim;
        [Tooltip("Recalibrate-tilt icon.")] public Sprite tiltIcon;

        [Header("Taxi target (PROMPT_63)")]
        [Tooltip("Distance plate: solid dark blue, and its white border (tinted yellow / green). 9-slice.")] public Sprite distPlate, distRing;
        [Tooltip("Progress ring: dark disc with the grey track, the white ring (filled clockwise, tinted), person and flag.")] public Sprite zoneDisc, zoneRing, zonePerson, zoneFlag;
        [Tooltip("Slanted plate under the ring and its white border.")] public Sprite zonePlate, zonePlateRing;

        [Header("Optional owner art")]
        [Tooltip("icon_horn.png when it exists. Empty = the code-painted megaphone below (PLACEHOLDER until icon_horn.png).")] public Sprite horn;
        public Sprite hornPlaceholder;
        [Header("Map box (PROMPT_64, from Documentation/Art64/kit)")]
        [Tooltip("Frame, plate, turn symbols (left = right mirrored), car arrow, compass.")] public Sprite mapFrame, mapPlate, turnRight, turnStraight, mapCar, compassDisc, compassNeedle;
        [Tooltip("Small copies of the target pins.")] public Sprite mapPinPickup, mapPinDropoff;
        [Tooltip("Round orange icons, in the order of MapPlaceKind.")] public Sprite[] mapPlaces = new Sprite[0];
        [Header("Digital speedometer (PROMPT_64)")]
        [Tooltip("Digits 0-9 of the kit with their blue light, 5 x 2 cells; one block of the arc with its light; soft shade; white rounded box of the gear.")] public Sprite speedDigits, speedBlock, speedShade, gearBox;

        [Header("New buttons and panels (PROMPT_78, Documentation/NewUI)")]
        public Sprite roundButton, pedalBrake, pedalGas, symPause, symCam, symLight, symHorn, symBrk, symLeft, symRight;
        public Sprite panelCoins, panelTimer, panelCard, panelBanner, buttonGlow, shadeCorner, shadeBottom;
        public Sprite[] NewArt => new[] { roundButton, pedalBrake, pedalGas, symPause, symCam, symLight, symHorn, symBrk, symLeft, symRight, panelCoins, panelTimer, panelCard, panelBanner, buttonGlow, shadeCorner, shadeBottom };
        public bool HasNewArt => System.Array.TrueForAll(NewArt, s => s != null);

        [Header("Atlas (written by the builder)")]
        [Tooltip("The same pictures on two shared pages, found by name (HudAtlasBuilder).")] public Sprite[] atlas = new Sprite[0];
        /// <summary>The atlas copy of a picture, or the picture itself when it is not on a page.</summary>
        public Sprite Packed(Sprite source)
        {
            if (source != null) foreach (var s in atlas) if (s != null && s.name == source.name) return s;
            return source;
        }

        static GameplayHudArt _cached;
        public static GameplayHudArt Load() { if (_cached == null) _cached = Resources.Load<GameplayHudArt>(ResourceName); return _cached; }
        public bool HasZone => distPlate != null && distRing != null && zoneDisc != null && zoneRing != null && zonePerson != null && zoneFlag != null && zonePlate != null && zonePlateRing != null;
        public bool HasRealHorn => horn != null;
        public bool HasSpeedometer => speedDigits != null && speedBlock != null && speedShade != null && gearBox != null;
        public bool HasMapBox => mapFrame != null && mapPlate != null && turnRight != null && turnStraight != null && mapCar != null && compassDisc != null && compassNeedle != null && mapPinPickup != null && mapPinDropoff != null && mapPlaces.Length == (int)MapPlaceKind.Count && System.Array.TrueForAll(mapPlaces, s => s != null);
        public Sprite HornSprite => horn != null ? horn : hornPlaceholder;
        public bool Complete => HasNewArt && pad != null && padBig != null && padShadow != null && padRing != null && pillDark != null && moodTrack != null && moodFill != null && moodGloss != null && HasSpeedometer && HasMapBox && groundRing != null && beam != null && HasZone && hornPlaceholder != null && wheel != null && wheelRim != null && tiltIcon != null;
    }
}
