namespace RealDrive.Core
{
    public static class SceneNames
    {
        public const string Bootstrap = "Bootstrap";
        public const string MainMenu = "MainMenu";
        public const string WorldTest = "World_Test";
        public const string MegaCity = "World_MegaCity";
        /// <summary>PROMPT_55, THE SWITCH: true = Free Roam and Taxi Missions play in the owner's city pack, false = in the old generated city. After changing it run
        /// Real Drive > Mega City > Apply world switch to build list. Scene, level catalog and place catalog all follow it.</summary>
        public const bool UseMegaCity = true;
        /// <summary>The scene the game is played in.</summary>
        public const string GameWorld = UseMegaCity ? MegaCity : WorldTest;
        /// <summary>Name of a per-world Resources asset: of the world scene that is open, or (in the menus) of the world the game is played in.</summary>
        public static string WorldAsset(string name)
        {
            string open = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool mega = IsWorld(open) ? open == MegaCity : UseMegaCity;
            return mega ? name + "_MegaCity" : name;
        }
        public static bool IsWorld(string scene) => scene == WorldTest || scene == MegaCity;
        public const string Splash = "Splash";
        public const string Loading = "Loading";
        /// <summary>PROMPT_69: the privacy popup, only until ACCEPT.</summary>
        public const string Privacy = "Privacy";
        public const string Country = "Country";
        public const string Profile = "Profile";
        public const string Gender = "Gender";
        public const string DailyReward = "DailyReward";
        public const string ModeSelection = "ModeSelection";
        public const string LevelSelection = "LevelSelection";
        public const string LevelComplete = "LevelComplete";
        public const string LevelFailed = "LevelFailed";
        public const string Settings = "Settings";
        public const string Garage = "Garage";
    }
}
