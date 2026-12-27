using RealDrive.Navigation;
using UnityEngine;

namespace RealDrive.UI
{
    public enum MapTurn { None = 0, Straight = 1, Left = 2, Right = 3 }

    /// <summary>
    /// PROMPT_64: the numbers of the map box. The map camera looks down on the car from behind; the driving direction is always up. The same projection places the pins and icons of the HUD over the picture, so they fit without asking the camera.
    /// Points on the map are in pixels of the 1920 x 1080 layout from the middle of the picture (x right, y up).
    /// </summary>
    public static class MapBoxMath
    {
        public const float Pitch = 50f, Fov = 50f, Ahead = 170f;
        public static float Width => HudLayout.MapPicture.width; public static float Height => HudLayout.MapPicture.height;
        static readonly float s_sin = Mathf.Sin(Pitch * Mathf.Deg2Rad), s_cos = Mathf.Cos(Pitch * Mathf.Deg2Rad), s_tan = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        /// <summary>Angle under the horizon at which the car is seen: it stands a little below the middle of the picture.</summary>
        static readonly float s_carAngle = Pitch * Mathf.Deg2Rad + Mathf.Atan(-HudLayout.MapCarY / (HudLayout.MapPicture.height * 0.5f) * s_tan);
        /// <summary>Height of the camera over the car: the upper edge of the picture is 170 m ahead.</summary>
        public static readonly float CameraHeight = Ahead / (1f / Mathf.Tan((Pitch - Fov * 0.5f) * Mathf.Deg2Rad) - 1f / Mathf.Tan(s_carAngle));
        public static readonly float CameraBack = CameraHeight / Mathf.Tan(s_carAngle);

        /// <summary>World point to map point. False: behind the camera.</summary>
        public static bool Project(Vector3 car, float yaw, Vector3 world, out Vector2 p)
        {
            float dx = world.x - car.x, dz = world.z - car.z, r = yaw * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r), right = dx * c - dz * s, forward = dx * s + dz * c + CameraBack, up = world.y - car.y - CameraHeight;
            float depth = forward * s_cos - up * s_sin, high = forward * s_sin + up * s_cos; p = default; if (depth < 1f) return false; float k = Height * 0.5f / (s_tan * depth); p = new Vector2(right * k, high * k); return true;
        }

        // ---- pins: the tip of the pin stays inside this field, clear of frame, plate and compass
        public const float PinLeft = -150f, PinRight = 150f, PinBottom = -86f, PinTop = 72f, CompassX = 104f, CompassY = 34f;
        static bool InField(Vector2 p) => p.x >= PinLeft && p.x <= PinRight && p.y >= PinBottom && p.y <= PinTop && !(p.x > CompassX && p.y > CompassY);

        /// <summary>Where the tip of a target pin is: on the target, or at the edge of the map in its direction. `inside` = the target itself is on the map.</summary>
        public static Vector2 Pin(Vector3 car, float yaw, Vector3 target, out bool inside)
        {
            inside = Project(car, yaw, target, out var p) && InField(p); if (inside) return p;
            var flat = new Vector3(target.x - car.x, 0f, target.z - car.z); if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward; Project(car, yaw, car, out var from); Project(car, yaw, car + flat.normalized * 20f, out var to); var d = (to - from).normalized;
            float k = float.MaxValue; if (d.x > 1e-4f) k = Mathf.Min(k, (PinRight - from.x) / d.x); if (d.x < -1e-4f) k = Mathf.Min(k, (PinLeft - from.x) / d.x); if (d.y > 1e-4f) k = Mathf.Min(k, (PinTop - from.y) / d.y); if (d.y < -1e-4f) k = Mathf.Min(k, (PinBottom - from.y) / d.y);
            // the corner with the compass is not part of the field
            var q = from + d * k; if (q.x > CompassX && q.y > CompassY) { float a = d.x > 1e-4f ? (CompassX - from.x) / d.x : 0f, b = d.y > 1e-4f ? (CompassY - from.y) / d.y : 0f; q = from + d * Mathf.Max(a, b); } return q;
        }

        // ---- plate
        public static MapTurn SymbolOf(TurnType type, float angle)
        {
            switch (type) { case TurnType.Left: case TurnType.SlightLeft: return MapTurn.Left; case TurnType.Right: case TurnType.SlightRight: return MapTurn.Right; case TurnType.UTurn: return angle < 0f ? MapTurn.Right : MapTurn.Left; case TurnType.RoundaboutExit: return Mathf.Abs(angle) < 30f ? MapTurn.Straight : angle > 0f ? MapTurn.Left : MapTurn.Right; default: return MapTurn.Straight; }
        }

        /// <summary>What the plate shows: the next turn, or straight on and the way to the target when there is no other turn. None: no route.</summary>
        public static MapTurn Guide(NavigationService nav, out float metres)
        {
            metres = 0f; if (nav == null || !nav.HasTarget || !nav.Route.Valid) return MapTurn.None; int i = nav.NextTurnIndex; if (i < 0) { metres = nav.DistanceToTarget; return MapTurn.Straight; }
            var t = nav.Route.turns[i]; metres = nav.DistanceToNextTurn; return SymbolOf(t.type, t.angle);
        }

        /// <summary>Needle of the compass (z rotation): its red end shows north (+z) on a map whose upward direction is `yaw`.</summary>
        public static float NeedleZ(float yaw) => yaw;
    }

    /// <summary>PROMPT_64: the numbers of the digital speedometer.</summary>
    public static class SpeedoMath
    {
        public const int Blocks = 26; public const float Radius = 158f, From = 200f, To = 340f, Thick = 16f, BlockDegrees = 4.2f, RedFrom = 0.86f, SpeedSeconds = 0.1f, ArcSmooth = 0.09f;
        static readonly Color Blue = new Color32(30, 225, 255, 255), Yellow = new Color32(255, 214, 60, 255), Red = new Color32(255, 58, 48, 255), Free = new Color(0.44f, 0.51f, 0.60f, 0.5f);

        /// <summary>Middle of a block: degrees on the screen (270 = top, growing to the right).</summary>
        public static float Angle(int block) => From + (block + 0.5f) * (To - From) / Blocks;
        /// <summary>0 at idle, 1 at the limiter.</summary>
        public static float Arc01(float rpm, float idle, float limit) => limit <= idle ? 0f : Mathf.Clamp01((rpm - idle) / (limit - idle));
        /// <summary>How much of a block is lit (the leading one grows, so the arc moves softly).</summary>
        public static float Lit(int block, float arc) => Mathf.Clamp01(arc * Blocks - block);
        public static Color ColourAt(int block)
        {
            float t = (block + 0.5f) / Blocks; return t < 0.66f ? Color.Lerp(Blue, Yellow, Mathf.InverseLerp(0.38f, 0.62f, t)) : Color.Lerp(Yellow, Red, Mathf.InverseLerp(0.70f, RedFrom, t));
        }
        /// <summary>Colour of a block; in the red area the last blocks blink softly (`blink` 0..1).</summary>
        public static Color Colour(int block, float arc, float blink)
        {
            var c = ColourAt(block); if (arc >= RedFrom && (block + 0.5f) / Blocks >= RedFrom) c = Color.Lerp(c, new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.45f, 0.75f), blink); return Color.Lerp(Free, c, Lit(block, arc));
        }
        public static float Blink(float time) => 0.5f - 0.5f * Mathf.Cos(time * Mathf.PI * 2f * 1.8f);

        /// <summary>Digits from the left, no zeros in front. Returns how many (1 to 3).</summary>
        public static int Digits(int value, out int a, out int b, out int c) { value = Mathf.Clamp(value, 0, 999); a = value / 100; b = value / 10 % 10; c = value % 10; return value > 99 ? 3 : value > 9 ? 2 : 1; }
    }
}