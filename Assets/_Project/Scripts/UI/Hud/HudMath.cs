using System.Globalization;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.UI
{
    public enum MoodFace { Happy = 0, Neutral = 1, Angry = 2 }
    public enum MoodColour { Green = 0, Yellow = 1, Red = 2 }

    /// <summary>
    /// The numbers and texts of the gameplay HUD as pure functions (no scene, no allocation per call except the strings the caller caches): mood face / colour / stars, distance and timer text,
    /// route-arrow angle and the control-scheme rules. Unit-tested.
    /// </summary>
    public static class HudMath
    {
        // ---- passenger mood (HUD thresholds: happy >= 60, neutral 30-59, angry < 30)
        public const float HappyMood = 60f, NeutralMood = 30f;
        public static MoodFace FaceFor(float moodPercent) => moodPercent >= HappyMood ? MoodFace.Happy : moodPercent >= NeutralMood ? MoodFace.Neutral : MoodFace.Angry;
        public static MoodColour ColourFor(float moodPercent) => moodPercent >= HappyMood ? MoodColour.Green : moodPercent >= NeutralMood ? MoodColour.Yellow : MoodColour.Red;

        /// <summary>Lit stars (0-3) of the live mood, from the existing star thresholds (<see cref="RealDrive.Levels.MoodSettings"/>: 3 stars from 80 %, 2 from 50 %, 1 while above 0).</summary>
        public static int StarsFor(float moodPercent, float threeStarMood, float twoStarMood) => moodPercent >= threeStarMood ? 3 : moodPercent >= twoStarMood ? 2 : moodPercent > 0f ? 1 : 0;

        // ---- mood bar fill: green at 100, yellow-orange at 60, red at 25 and below, blended in between
        static readonly Color GreenTop = new Color32(178, 240, 70, 255), GreenBottom = new Color32(36, 128, 18, 255);
        static readonly Color AmberTop = new Color32(255, 230, 90, 255), AmberBottom = new Color32(200, 118, 8, 255);
        static readonly Color RedTop = new Color32(255, 108, 86, 255), RedBottom = new Color32(158, 16, 22, 255);
        public const float AmberMood = 60f, RedMood = 25f;

        public static void MoodGradient(float moodPercent, out Color top, out Color bottom)
        {
            if (moodPercent >= AmberMood)
            {
                float k = Mathf.InverseLerp(AmberMood, 100f, moodPercent);
                top = Color.Lerp(AmberTop, GreenTop, k); bottom = Color.Lerp(AmberBottom, GreenBottom, k);
            }
            else
            {
                float k = Mathf.InverseLerp(RedMood, AmberMood, moodPercent);
                top = Color.Lerp(RedTop, AmberTop, k); bottom = Color.Lerp(RedBottom, AmberBottom, k);
            }
        }

        // ---- text
        /// <summary>"450 M" below 1000 m (rounded to 10 m), "1.2 KM" from 1000 m (one decimal). Negative counts as 0.</summary>
        public static string DistanceText(float metres)
        {
            if (metres < 0f) metres = 0f;
            if (metres < 995f) { int m = Mathf.RoundToInt(metres / 10f) * 10; return m + " M"; }
            return (Mathf.Round(metres / 100f) / 10f).ToString("0.0", CultureInfo.InvariantCulture) + " KM";
        }

        /// <summary>The value the distance text changes with (10 m steps below 1 km, 100 m steps above): the HUD rewrites the text only when this changes.</summary>
        public static int DistanceKey(float metres) => metres < 995f ? Mathf.RoundToInt(Mathf.Max(0f, metres) / 10f) : 100000 + Mathf.RoundToInt(metres / 100f);

        /// <summary>mm:ss of the whole seconds left (rounded up, so 0:00 shows only when the time is really up).</summary>
        public static string TimerText(float secondsLeft)
        {
            int s = Mathf.CeilToInt(Mathf.Max(0f, secondsLeft));
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        public static int TimerSeconds(float secondsLeft) => Mathf.CeilToInt(Mathf.Max(0f, secondsLeft));
        public const int CriticalSeconds = 10;
        /// <summary>At 10 seconds or less the timer turns red and pulses.</summary>
        public static bool TimerCritical(float secondsLeft) => TimerSeconds(secondsLeft) <= CriticalSeconds;

        /// <summary>Mission banner: PICK UP THE PASSENGER (heading to the pickup / boarding), DRIVE TO THE DROP-OFF (riding), HURRY, TIME IS RUNNING OUT at 10 seconds or less. `objective` is the text of <c>TaxiJob.Objective</c>.</summary>
        public static string BannerText(string objective, bool critical)
        {
            if (critical) return "HURRY, TIME IS RUNNING OUT";
            if (!string.IsNullOrEmpty(objective) && (objective.StartsWith("PICK UP: ", System.StringComparison.Ordinal) || objective.EndsWith(" IS GETTING IN", System.StringComparison.Ordinal))) return objective;   // PROMPT_63: TaxiJob.Banner
            if (!string.IsNullOrEmpty(objective) && objective.StartsWith("Drop to:", System.StringComparison.OrdinalIgnoreCase)) return objective.ToUpperInvariant();   // "DROP TO: GRAND HOTEL"
            if (!string.IsNullOrEmpty(objective) && objective.StartsWith("Drop", System.StringComparison.OrdinalIgnoreCase)) return "DRIVE TO THE DROP-OFF";
            return "PICK UP THE PASSENGER";
        }

        // ---- speedometer
        public const float MaxSpeedMph = 300f, MphPerMetrePerSecond = 2.23694f, DeadZoneMph = 0.5f;
        /// <summary>The speed the speedometer shows: mph from the vehicle speed in m/s, clamped to 0..300, below 0.5 mph = 0.</summary>
        public static float SpeedMph(float metresPerSecond)
        {
            float mph = Mathf.Abs(metresPerSecond) * MphPerMetrePerSecond;
            return mph < DeadZoneMph ? 0f : Mathf.Min(mph, MaxSpeedMph);
        }

        // ---- route arrow
        /// <summary>Signed angle (degrees, positive = target is to the right of the heading) from the car's heading to the direction of the target. Heading and positions on the ground plane (x, z); yaw in degrees.</summary>
        public static float RelativeBearing(Vector3 carPosition, float carYawDeg, Vector3 target)
        {
            float dx = target.x - carPosition.x, dz = target.z - carPosition.z;
            if (dx * dx + dz * dz < 1e-6f) return 0f;
            float world = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;   // yaw of the direction (0 = +Z, 90 = +X)
            return Mathf.DeltaAngle(carYawDeg, world);
        }

        /// <summary>The arrow image rotates around Z (counter-clockwise positive), so a target to the right turns the arrow by -bearing.</summary>
        public static float ArrowZRotation(float relativeBearingDeg) => -relativeBearingDeg;

        // ---- control schemes
        /// <summary>A value that is not a scheme counts as Buttons (ARROWS).</summary>
        public static ControlScheme EffectiveScheme(ControlScheme chosen) => ControlSchemes.IsImplemented(chosen) ? chosen : ControlScheme.Buttons;
        /// <summary>The two steering pads show only with Buttons (ARROWS).</summary>
        public static bool SteerPadsVisible(ControlScheme chosen) => EffectiveScheme(chosen) == ControlScheme.Buttons;

        // ---- camera names for the toast
        public static string CameraName(CameraMode m)
        {
            switch (m)
            {
                case CameraMode.ChaseClose: return "CLOSE CAMERA";
                case CameraMode.Hood: return "HOOD CAMERA";
                case CameraMode.Cockpit: return "COCKPIT CAMERA";
                default: return "CHASE CAMERA";
            }
        }

        // ---- speed pill
        public static string GearLetter(int gear) => gear < 0 ? "R" : "D";
        public static bool IsReverse(int gear) => gear < 0;
    }
}
