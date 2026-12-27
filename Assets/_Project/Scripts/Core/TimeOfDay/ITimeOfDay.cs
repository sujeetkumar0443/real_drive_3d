namespace RealDrive.Core
{
    public enum TimeOfDayPreset { Dawn, Noon, Sunset, Night }

    /// <summary>Game clock + sky state as seen by UI, debug controls and gameplay (implemented by the World assembly).</summary>
    public interface ITimeOfDay
    {
        /// <summary>Hours since midnight, 0 &lt;= value &lt; 24.</summary>
        float Hours { get; }
        bool Paused { get; }
        /// <summary>Debug time multiplier (1 = normal).</summary>
        float SpeedMultiplier { get; }
        /// <summary>0 at night, 1 in full daylight (smooth).</summary>
        float Daylight01 { get; }
        /// <summary>0 when bright, 1 when dark enough that headlights are wanted (smooth).</summary>
        float Darkness01 { get; }
        /// <summary>Sun elevation above the horizon in degrees (negative at night).</summary>
        float SunElevationDeg { get; }
        void SetHours(float hours);
        void SetPaused(bool paused);
        /// <summary>Steps through the debug speed list; wraps to the first entry after the last.</summary>
        void CycleSpeed();
        /// <summary>Moves one entry up (+1) or down (-1) the debug speed list, clamped.</summary>
        void StepSpeed(int direction);
        void Jump(TimeOfDayPreset preset);
    }

    public static class TimeOfDayFormat
    {
        /// <summary>"HH:MM" for an hours value.</summary>
        public static string Clock(float hours)
        {
            int total = (int)(hours * 60f);
            total = ((total % 1440) + 1440) % 1440;
            return string.Format("{0:00}:{1:00}", total / 60, total % 60);
        }
    }
}
