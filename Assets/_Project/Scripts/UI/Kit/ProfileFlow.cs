using System;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Where profiles fit into the screen flow, plus the 6 avatar colours.</summary>
    public static class ProfileFlow
    {
        public static readonly Color[] Colors =
        {
            new Color(0.20f, 0.55f, 1.00f), new Color(0.15f, 0.80f, 0.50f), new Color(1.00f, 0.60f, 0.15f),
            new Color(0.70f, 0.38f, 0.95f), new Color(0.95f, 0.28f, 0.33f), new Color(1.00f, 0.82f, 0.20f),
        };
        public static Color ColorFor(int index) => Colors[Mathf.Clamp(index, 0, Colors.Length - 1)];

        /// <summary>HOOK called once right after a driver was created (the profile is already saved). Default: <see cref="GoToGender"/> (create -> Gender -> MainMenu).</summary>
        public static Action<ProfileEntry> AfterCreate = GoToGender;
        public static void ResetToDefault() { AfterCreate = GoToGender; OpenedFromMenu = false; EditId = 0; }

        /// <summary>The driver whose country or gender is being changed from EDIT on the profile screen (0 = none, the normal first start). The Country and Gender screens then change this driver and return to the profile screen.</summary>
        public static int EditId;

        /// <summary>Default AfterCreate: make the new driver current and show the gender screen (BACK there returns to the profile screen).</summary>
        public static void GoToGender(ProfileEntry e)
        {
            ProfileService p = null; ISceneLoader loader = null;
            var gs = GameServices.Instance; if (gs == null) return;
            gs.TryGet(out p); gs.TryGet(out loader);
            if (p == null || e == null || !p.Select(e.id)) return;
            GenderFlow.OpenedFromCreate = true;
            LoadingFlow.Go(loader, SceneNames.Gender);
        }

        /// <summary>After PLAY: the gender screen once while the profile's gender is unset, else the main menu.</summary>
        public static string SceneAfterPlay(ProfileEntry e) => e != null && e.gender == Gender.Unset ? SceneNames.Gender : SceneNames.MainMenu;

        /// <summary>True when the profile screen was opened from the menu or settings (BACK is shown), false on first launch.</summary>
        public static bool OpenedFromMenu;

        /// <summary>The scene after Loading on a normal start: the profile screen when no profile is current, else the main menu.</summary>
        public static string EntryScene(ProfileService profiles)
        {
            OpenedFromMenu = false; GenderFlow.OpenedFromCreate = false; EditId = 0;
            if (profiles == null) return SceneNames.MainMenu;
            return !profiles.HasCurrent ? SceneNames.Profile : SceneAfterPlay(profiles.Current);   // an existing driver without a gender (old save) sees Gender once
        }

        /// <summary>The scene after Loading with the country step: no saved country sends a first launch to the country screen; with a saved country (or a null service = unknown) it is <see cref="EntryScene(ProfileService)"/>.</summary>
        public static string EntryScene(ProfileService profiles, CountryService country)
        {
            if (country != null && !country.HasCountry) { OpenedFromMenu = false; GenderFlow.OpenedFromCreate = false; EditId = 0; return SceneNames.Country; }
            return EntryScene(profiles);
        }

        public static string EntryScene()
        {
            ProfileService p = null; CountryService c = null;
            var gs = GameServices.Instance;
            if (gs != null) { gs.TryGet(out p); gs.TryGet(out c); }
            DailyFlow.OpenedFromMenu = false;
            return EntryScene(p, c);   // Country -> Profile -> Gender -> MainMenu; the Daily Reward opens over the Main Menu
        }

        /// <summary>Open the profile screen from the main menu / settings (BACK returns to the menu).</summary>
        public static bool OpenFromMenu(ISceneLoader loader)
        {
            OpenedFromMenu = true;
            return LoadingFlow.Go(loader, SceneNames.Profile);
        }
    }
}
