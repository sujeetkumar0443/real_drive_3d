namespace RealDrive.Core
{
    /// <summary>Every sound effect of the game. The value is the index into the sound library, so only add at the end.</summary>
    public enum SfxId
    {
        EngineIdle, EngineLow, EngineMid, EngineHigh, EngineStart, EngineStop,
        HornShort, HornLong, Skid, IndicatorTick, IndicatorTock, Bump, Crash, DoorOpen, DoorClose,
        PassengerPickup, Coin, LevelComplete, LevelFailed, UiClick, CityAmbience,
        // still placeholder sounds: no recording was supplied for these
        RoadWind, GearShift, Handbrake,
        // interface sounds (Kenney, CC0); UiClick above is the normal button
        UiBack, UiConfirm, UiToggle, UiError, UiOpen, UiClose
    }
}
