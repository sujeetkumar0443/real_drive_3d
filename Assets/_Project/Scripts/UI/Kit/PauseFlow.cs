using System;
using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 12: PAUSE. Static entry point for the pause overlay of the game scene. <see cref="Open"/> remembers the current Time.timeScale, freezes the game (timeScale 0, <see cref="GamePauseState.Paused"/>, game audio paused,
    /// UI sounds keep playing) and shows the registered <see cref="PauseOverlay"/>; <see cref="Close"/> restores exactly the remembered timeScale. Opening twice does not stack. RESTART / HOME go through a confirm popup and
    /// only act on YES: they restore the time scale first, then load through the existing Loading flow (World_Test / Main Menu). Nothing here runs per frame.
    /// </summary>
    public static class PauseFlow
    {
        /// <summary>SETTINGS calls this hook: by default it opens the Settings panel above the pause (<see cref="SettingsFlow.OpenOverlay"/>); tests replace it.</summary>
        public static Action OnSettings = DefaultOnSettings;
        public const string ComingSoon = "COMING SOON";
        public const string RestartQuestion = "RESTART LEVEL?", LeaveQuestion = "LEAVE LEVEL? PROGRESS WILL BE LOST.";

        static PauseOverlay _overlay;
        static IGameSettings _settings; static ISceneLoader _loader; static IAudioService _audio;
        static float _previousScale = 1f;
        static bool _open;

        public static bool IsOpen => _open;
        public static float PreviousScale => _previousScale;
        public static PauseOverlay Overlay => _overlay;

        // ------------------------------------------------------------------ wiring
        /// <summary>Called by the game scene (and by tests) with the services; anything left null is looked up in <see cref="GameServices"/> when needed.</summary>
        public static void Configure(IGameSettings settings, ISceneLoader loader, IAudioService audio) { _settings = settings; _loader = loader; _audio = audio; }

        public static IGameSettings Settings { get { if (_settings == null && GameServices.Instance != null) GameServices.Instance.TryGet(out _settings); return _settings; } }
        public static ISceneLoader Loader { get { if (_loader == null && GameServices.Instance != null) GameServices.Instance.TryGet(out _loader); return _loader; } }
        static IAudioService Audio { get { if (_audio == null && GameServices.Instance != null) GameServices.Instance.TryGet(out _audio); return _audio; } }

        public static void Register(PauseOverlay o) { _overlay = o; }
        public static void Unregister(PauseOverlay o) { if (_overlay != o) return; if (_open) Release(false); _overlay = null; }

        /// <summary>Back to a clean state (scene unload, tests): restores the time scale if the pause was open and forgets the services and the overlay.</summary>
        public static void Reset()
        {
            if (_open) Release(false);
            _overlay = null; _settings = null; _loader = null; _audio = null; OnSettings = DefaultOnSettings; _previousScale = 1f; SettingsFlow.Reset();
        }

        // ------------------------------------------------------------------ open / close
        /// <summary>Freezes the game and shows the pause screen. False when there is no overlay in the scene; true (and no change) when it is already open.</summary>
        public static bool Open()
        {
            if (_overlay == null) return false;
            if (_open) return true;
            _open = true;
            _previousScale = Time.timeScale;
            Time.timeScale = 0f;
            GamePauseState.Paused = true;
            Audio?.SetPaused(true);
            _overlay.Show();
            return true;
        }

        /// <summary>RESUME: hides the screen and restores the remembered time scale. False when it was not open.</summary>
        public static bool Close()
        {
            if (!_open) return false;
            Release(true);
            return true;
        }

        static void Release(bool hide)
        {
            _open = false;
            SettingsFlow.CloseOverlay(); // a Settings panel above the pause goes away with it (nothing to show again)
            Time.timeScale = _previousScale;
            GamePauseState.Paused = false;
            Audio?.SetPaused(false);
            if (hide && _overlay != null) _overlay.Hide();
        }

        /// <summary>The pause button / Esc: opens the screen, or acts as Back while it is open.</summary>
        public static bool Toggle() { if (Ads.InputBlocked) return true; if (_open) return Back(); return Open(); }

        /// <summary>Android Back / Esc while paused: closes an open confirm popup (= NO), otherwise RESUME. False when the pause is not open.</summary>
        public static bool Back()
        {
            if (!_open) return false;
            if (Ads.InputBlocked) return true;   // a full-screen ad lies above
            if (SettingsFlow.OverlayOpen) { if (!SettingsFlow.Overlay.CloseCredits()) SettingsFlow.CloseOverlay(); return true; }   // BACK: the Credits panel first, then the Settings panel
            if (_overlay != null && _overlay.ConfirmOpen) { _overlay.CloseConfirm(); return true; }
            return Close();
        }

        // ------------------------------------------------------------------ buttons
        /// <summary>RESTART after YES: same level again through Loading -> World_Test. The time scale is restored before the load.</summary>
        public static bool ConfirmedRestart()
        {
            if (!_open) return false;
            Release(true);
            int level = LevelSession.CurrentLevel;
            if (LevelInfoCatalog.IsValid(level)) return LevelResultFlow.OnRetry(level, Loader);   // keeps CurrentLevel, taxi mode, BonusSeconds 0
            return LoadingFlow.Go(Loader, SceneNames.GameWorld);
        }

        /// <summary>HOME after YES: Main Menu through Loading, after a possible full-screen ad. The game stays paused until the ad is gone; the time scale is restored before the load.</summary>
        public static bool ConfirmedHome()
        {
            if (!_open) return false;
            return Ads.Through(IsFreeRoam ? AdPlacement.FreeRoamExit : AdPlacement.PauseHome, () => { Release(true); return LevelResultFlow.OnHome(Loader); });
        }

        static void DefaultOnSettings() { if (!SettingsFlow.OpenOverlay() && _overlay != null) _overlay.ShowToast(ComingSoon); }

        // ------------------------------------------------------------------ text
        public static bool IsFreeRoam => !LevelInfoCatalog.IsValid(LevelSession.CurrentLevel);

        /// <summary>The line under the banner: "LEVEL n | NAME", or "FREE ROAM" when no level is being played.</summary>
        public static string TitleLine()
        {
            int level = LevelSession.CurrentLevel;
            if (!LevelInfoCatalog.IsValid(level)) return "FREE ROAM";
            return "LEVEL " + level + " | " + LevelInfoCatalog.Get(level).name;
        }
    }
}
