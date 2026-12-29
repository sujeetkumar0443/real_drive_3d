using System;
using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// What each main-menu button does. One hook method each, so later screens only change this file.
    /// START goes to <see cref="PlayTarget"/> (the Garage, whose NEXT leads to Mode Selection). SETTINGS opens the Settings screen, GARAGE the car selection. GET COINS and + open the Get Coins screen over the menu (MainMenuScreen). PRIVACY opens the privacy policy page (<see cref="AppLinks.OpenPrivacy"/>). RATE US opens the store page (<see cref="AppLinks.OpenRate"/>).
    /// </summary>
    public static class MainMenuFlow
    {
        public const string ComingSoon = "COMING SOON";
        /// <summary>Scene START loads (through Loading): the Garage, to choose a car first.</summary>
        public static string PlayTarget = SceneNames.Garage;
        /// <summary>True while the player is on the START way: the Garage shows NEXT, and BACK on Mode Selection returns to the Garage.</summary>
        public static bool GarageFromStart;
        /// <summary>Quit action (tests replace it; Application.Quit does nothing in the editor).</summary>
        public static Action Quit = DefaultQuit;

        public static void ResetToDefault() { PlayTarget = SceneNames.Garage; GarageFromStart = false; Quit = DefaultQuit; }

        static void DefaultQuit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public static bool OnPlay(ISceneLoader loader) { LevelSession.Selected = null; GarageFromStart = PlayTarget == SceneNames.Garage; return LoadingFlow.Go(loader, PlayTarget); }
        public static void OnPrivacy(ToastView toast) => SettingsFlow.OpenPrivacy(toast);
        public static void OnRateUs(ToastView toast) => SettingsFlow.OpenRate(toast);
        /// <summary>BACK in the top bar: the profile screen (BACK there returns here).</summary>
        public static bool OnBack(ISceneLoader loader) => ProfileFlow.OpenFromMenu(loader);
        /// <summary>GARAGE: the Garage scene through Loading (BACK there returns to the menu).</summary>
        public static bool OnGarage(ISceneLoader loader) { GarageFromStart = false; return LoadingFlow.Go(loader, SceneNames.Garage); }
        /// <summary>The Daily Reward as a scene of its own (BACK returns here). The menu uses it only when it has no pop-up prefab.</summary>
        public static bool OnDailyReward(ISceneLoader loader) => DailyFlow.OpenFromMenu(loader);
        /// <summary>SETTINGS: the Settings scene through Loading (BACK there returns to the menu).</summary>
        public static bool OnSettings(ISceneLoader loader) => SettingsFlow.OpenFromMenu(loader);
        /// <summary>Opens the profile screen (BACK there returns here). Nothing is deleted.</summary>
        public static bool OnSwitchProfile(ISceneLoader loader) => ProfileFlow.OpenFromMenu(loader);
    }
}

