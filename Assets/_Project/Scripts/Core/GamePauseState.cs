namespace RealDrive.Core
{
    /// <summary>True while the Pause screen is open. Gameplay code that reads input checks it (the Pause screen itself sets it through PauseFlow). Plain static flag, no per-frame work.</summary>
    public static class GamePauseState
    {
        public static bool Paused;
    }
}
