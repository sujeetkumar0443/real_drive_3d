using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>The reference layout of the gameplay HUD (1920x1080, origin top-left, y down): x, y, width, height of every element, exactly as in the approved pictures (PROMPT_32, changed by PROMPT_57: Documentation/Art57). Shared by the builder and the tests.</summary>
    public static class HudLayout
    {
        public const float W = 1920f, H = 1080f, EdgeMargin = 48f;
        static Rect R(float x, float y, float w, float h) => new Rect(x, y, w, h);

        // top-left
        public static readonly Rect Pause = R(38, 18, 116, 116), Coins = R(172, 38, 230, 64), Timer = R(410, 38, 222, 64), Passenger = R(170, 128, 380, 164);
        // top-centre
        public static readonly Rect Mission = R(660, 18, 600, 84), RouteArrow = R(908, 116, 104, 104), Distance = R(810, 224, 300, 52), DistancePlate = R(862, 225, 196, 50);
        // PROMPT_63: the progress ring and its plate, in place of arrow and distance while the passenger gets in or out
        public static readonly Rect ZoneRing = R(894, 124, 132, 132), ZonePlate = R(758, 266, 404, 62);
        public const float ZoneIcon = 72f;
        // top-right
        // PROMPT_64: the map box. Canvas of frame and mask; the picture in it (corners cut by MapCut); plate on the lower edge; compass on the upper right corner
        public static readonly Rect Minimap = R(1508, 2, 376, 304), MapPicture = R(1528, 20, 336, 240), MapPlate = R(1592, 232, 208, 58), MapCompass = R(1824, 12, 48, 48), MapArrow = R(1660, 122, 72, 56);
        public static readonly Rect MapTurnIcon = R(1636, 245, 32, 32), MapTurnText = R(1670, 240, 104, 42), MapPlaceText = R(1614, 240, 164, 42);
        /// <summary>Where the car is on the map picture, from its middle (y up).</summary>
        public const float MapCarY = -12f, MapCut = 26f, MapPinHeight = 46f, MapIcon = 28f;
        // left column under PAUSE, the same in every mode and control scheme (PROMPT_57)
        public static readonly Rect Camera = R(38, 142, 116, 116), Lights = R(38, 258, 116, 116), Horn = R(38, 374, 116, 116), Handbrake = R(38, 490, 116, 116);
        // bottom
        public static readonly Rect SteerLeft = R(48, 874, 176, 176), SteerRight = R(244, 874, 176, 176);
        // WHEEL: the touch circle and the picture inside it (bottom-left, in place of the arrows)
        public static readonly Rect WheelTouch = R(38, 628, 440, 440);
        public const float WheelSize = 400f;
        // TILT: recalibrate button left of the left indicator, indicator bar above the arc of the speedometer (PROMPT_64)
        public static readonly Rect Recalibrate = R(604, 938, 92, 92), TiltBar = R(860, 763, 200, 22);
        public const float TiltMarker = 30f, TiltTravel = 85f, RecalibrateIcon = 65f;
        public static readonly Rect IndicatorLeft = R(722, 920, 128, 128), IndicatorRight = R(1070, 920, 128, 128);
        // PROMPT_64: digital speedometer around (960, 962), in the middle of the screen: arc of blocks, digits, gear box, MPH; the soft shade lies behind all of it
        public static readonly Vector2 SpeedCentre = new Vector2(960f, 962f);
        public static readonly Rect SpeedArc = R(803, 795, 314, 118), SpeedDigits = R(858, 848, 204, 94), GearBox = R(898, 960, 36, 34), SpeedUnit = R(944, 958, 88, 38), SpeedShade = R(740, 750, 440, 290);
        /// <summary>Digit cells of the atlas (146 x 206: the kit cell and 18 px for the light, digit 141 high) at a digit height of 94; distance from digit to digit with 2 digits and with 3.</summary>
        public const float DigitWidth = 292f / 3f, DigitHeight = 412f / 3f, DigitPitch = 68f, DigitPitch3 = 63f;
        public static readonly Rect Brake = R(1420, 838, 190, 216), Accelerator = R(1716, 772, 79, 284);

        // passenger card children (relative to the card's top-left)
        public static readonly Rect FaceRing = R(22, 30, 104, 104), PassengerLabel = R(146, 22, 220, 30), MoodBar = R(146, 58, 212, 34);
        public const float StarSize = 42f, StarPitch = 48f, StarX = 146f, StarY = 104f;

        /// <summary>PROMPT_78: the round base fills 224 of its 256 px; a symbol picture is this part of the button.</summary>
        public const float ButtonArt = 256f / 224f, SymbolSize = 0.62f;

        public const float PadRadius = 30f, AcceleratorRadius = 34f;
        public const float SteerIcon = 116f, IndicatorIcon = 66f, HandbrakeIcon = 74f, BrakeIcon = 150f, AcceleratorIcon = 150f, CameraIcon = 72f, LightsIcon = 74f, HornIcon = 70f;
    }
}
