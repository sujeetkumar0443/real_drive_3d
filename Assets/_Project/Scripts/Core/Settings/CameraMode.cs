namespace RealDrive.Core
{
    public enum CameraMode { ChaseFar = 0, ChaseClose = 1, Hood = 2, Cockpit = 3 }

    public static class CameraModeExtensions
    {
        public const int Count = 4;
        public static CameraMode Next(this CameraMode mode) => (CameraMode)(((int)mode + 1) % Count);
    }

    /// <summary>How the player steers. The numbers are saved in the settings file: <c>Buttons</c> is shown as ARROWS.</summary>
    public enum ControlScheme { Buttons = 0, Tilt = 1, Wheel = 2 }

    public static class ControlSchemes
    {
        /// <summary>All three drive the car.</summary>
        public static bool IsImplemented(ControlScheme scheme) => scheme >= ControlScheme.Buttons && scheme <= ControlScheme.Wheel;
    }
}
