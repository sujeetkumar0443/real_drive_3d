using System;

namespace RealDrive.Core
{
    /// <summary>One-shot driving commands (set on the frame the button was pressed).</summary>
    [Flags]
    public enum DriveCommands
    {
        None = 0,
        ShiftUp = 1 << 0,
        ShiftDown = 1 << 1,
        ToggleTransmission = 1 << 2,
        ToggleHeadlights = 1 << 3,
        LeftIndicator = 1 << 4,
        RightIndicator = 1 << 5,
        Hazards = 1 << 6,
        ResetVehicle = 1 << 7,
        CycleCamera = 1 << 8,
        ToggleTouchUi = 1 << 9,
        ToggleDevReadout = 1 << 10,
        ToggleEngine = 1 << 11,
        // Debug time-of-day controls
        TimeFaster = 1 << 12,
        TimeSlower = 1 << 13,
        TimePause = 1 << 14,
        TimeDawn = 1 << 15,
        TimeNoon = 1 << 16,
        TimeSunset = 1 << 17,
        TimeNight = 1 << 18,
        // Debug: teleport the car to the next map spawn point
        NextSpawn = 1 << 19,
        // Debug: performance overlay
        ToggleProfiler = 1 << 20,
        // Debug (dev builds only): switch to the next player car, respawning at the same spot
        CycleCar = 1 << 21,
        // Debug (dev builds only): F5 next level, F6 complete the current trip, F7 reset progress, F8 open the Level Complete screen (sample result), F9 open the Level Failed screen (sample result), F4 navigation debug (was F9), F10 mood -10%
        LevelSkip = 1 << 22,
        LevelComplete = 1 << 23,
        ResetProgress = 1 << 24,
        MoodDrop = 1 << 25,
        NavDebug = 1 << 26,
        ShowLevelComplete = 1 << 27,
        ShowLevelFailed = 1 << 28,
        // Debug (dev builds): F11 opens the old developer pause menu (quality, controls, time of day). It used to open on Esc; Esc / Android Back / the HUD pause button now open the real Pause screen.
        ToggleDevMenu = 1 << 29,
    }
}
