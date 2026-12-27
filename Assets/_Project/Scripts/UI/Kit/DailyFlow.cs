using RealDrive.Core;

namespace RealDrive.UI
{
    /// <summary>Where the Daily Reward screen fits: over the Main Menu, by itself or with the DAILY REWARD card (PROMPT_54, see MainMenuScreen); the startup flow never routes to its scene.</summary>
    public static class DailyFlow
    {
        /// <summary>True when the screen was opened by the Main Menu card (OK then stays on the screen), false when the flow brought the player here (OK continues to the Main Menu).</summary>
        public static bool OpenedFromMenu;

        public static void ResetToDefault() { OpenedFromMenu = false; }

        /// <summary>Main Menu DAILY REWARD card: always allowed.</summary>
        public static bool OpenFromMenu(ISceneLoader loader)
        {
            OpenedFromMenu = true;
            return LoadingFlow.Go(loader, SceneNames.DailyReward);
        }
    }
}
