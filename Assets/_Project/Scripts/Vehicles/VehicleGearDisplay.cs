namespace RealDrive.Vehicles
{
    /// <summary>Decides when the gear indicator (and the reverse light) may show R: only while the car really rolls backwards.</summary>
    public static class VehicleGearDisplay
    {
        public const float ShowBelow = -0.3f;   // m/s forward speed (negative = backwards) to start showing R
        public const float HideAbove = -0.1f;   // hysteresis: R stays until the car is nearly stopped

        public static bool ShowReverse(bool reverseSelected, float forwardSpeed, bool wasShowing)
        {
            if (!reverseSelected) return false;
            return wasShowing ? forwardSpeed < HideAbove : forwardSpeed < ShowBelow;
        }
    }
}
