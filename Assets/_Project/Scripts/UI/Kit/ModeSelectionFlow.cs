using RealDrive.Core;
using RealDrive.Levels;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 8: where the Mode Selection screen leads. <see cref="OnModeChosen"/> is the single hook every playable card calls.
    /// </summary>
    public static class ModeSelectionFlow
    {
        /// <summary>Profile level needed for CHALLENGES.</summary>
        public const int ChallengesUnlockLevel = 10;
        public const string LockedMessage = "REACH LEVEL 10 TO UNLOCK";

        /// <summary>BACK / Android Back target.</summary>
        public const string BackTarget = SceneNames.MainMenu;

        public static bool IsUnlocked(GameMode mode, int profileLevel) => mode != GameMode.Challenges || profileLevel >= ChallengesUnlockLevel;

        /// <summary>The profile level shown everywhere (1 + completed levels, same as the Main Menu chip).</summary>
        public static int ProfileLevel(ProgressStore store) => store == null ? 1 : 1 + store.CompletedLevels();

        /// <summary>Scene a mode leads to: TAXI MISSIONS opens Level Selection (flow step 9), FREE ROAM goes straight to the game.</summary>
        public static string TargetFor(GameMode mode) => mode == GameMode.TaxiMissions ? SceneNames.LevelSelection : SceneNames.GameWorld;

        /// <summary>
        /// A card was chosen. Taxi Missions and Free Roam remember the mode in <see cref="GameModeService"/> and load <see cref="TargetFor"/> through Loading (returns the loader result).
        /// Challenges has no content yet: nothing is stored or loaded and false is returned (the screen shows COMING SOON).
        /// </summary>
        public static bool OnModeChosen(GameMode mode, ISceneLoader loader)
        {
            if (mode == GameMode.Challenges) return false;
            GameModeService.Set(mode);
            LevelSession.Selected = null; LevelSession.CurrentLevel = 0; LevelSession.Resume = null; LevelSession.BonusSeconds = 0;
            return LoadingFlow.Go(loader, TargetFor(mode));
        }

        public static bool OnBack(ISceneLoader loader) => LoadingFlow.Go(loader, MainMenuFlow.GarageFromStart ? SceneNames.Garage : BackTarget);
    }
}
