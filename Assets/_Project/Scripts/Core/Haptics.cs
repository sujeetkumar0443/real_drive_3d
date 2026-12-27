using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// Vibration helper for gameplay (crashes, rewards). Does nothing when the Settings switch is off, in the Editor and on platforms without a vibrator.
    /// On Android it calls <c>Handheld.Vibrate()</c>, whose length is fixed by the system; <paramref name="milliseconds"/> is kept so callers state their intent and a timed implementation can replace this later. NOT verified on a device.
    /// </summary>
    public static class Haptics
    {
        /// <summary>The current settings; looked up in <see cref="GameServices"/> when not set (tests set it directly).</summary>
        public static IGameSettings Settings;
        /// <summary>Number of vibrations requested while enabled (tests; also counts in the Editor where nothing vibrates).</summary>
        public static int RequestCount { get; private set; }

        public static bool Enabled
        {
            get
            {
                var s = Settings;
                if (s == null && GameServices.Instance != null) GameServices.Instance.TryGet(out s);
                return s == null || s.VibrationOn;
            }
        }

        public static bool Vibrate(int milliseconds = 50)
        {
            if (milliseconds <= 0 || !Enabled) return false;
            RequestCount++;
#if UNITY_ANDROID && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
            return true;
        }

        public static void ResetForTests() { Settings = null; RequestCount = 0; }
    }
}
