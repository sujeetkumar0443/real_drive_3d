namespace RealDrive.Core
{
    /// <summary>The game modes offered on the Mode Selection screen. Challenges has no content yet.</summary>
    public enum GameMode { TaxiMissions, FreeRoam, Challenges }

    /// <summary>Remembers the mode the player chose so later screens (Level Selection, the game) can read it. Memory only: the choice is made again on every visit to Mode Selection.</summary>
    public static class GameModeService
    {
        public static GameMode Current { get; private set; } = GameMode.FreeRoam;
        public static void Set(GameMode mode) { Current = mode; }
        public static void ResetToDefault() { Current = GameMode.FreeRoam; }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { ResetToDefault(); }
    }
}
