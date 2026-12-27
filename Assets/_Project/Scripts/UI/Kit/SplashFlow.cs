using RealDrive.Core;

namespace RealDrive.UI
{
    /// <summary>Where the splash goes next. A single configurable function: later prompts re-route it (splash -> loading) by assigning <see cref="NextScene"/>.</summary>
    public static class SplashFlow
    {
        public const float TotalSeconds = 2.5f, FadeIn = 0.5f, FadeOut = 0.4f, SkipAfter = 1f;

        /// <summary>The scene loaded when the splash ends. Defaults to the Loading screen, which then loads <see cref="AfterLoading"/>.</summary>
        public static System.Func<string> NextScene = () => SceneNames.Loading;
        /// <summary>What the Loading screen loads when it was reached from the splash. The default (main menu) is replaced by the profile screen while no profile is chosen (<see cref="ProfileFlow.EntryScene()"/>).</summary>
        public static string AfterLoading = SceneNames.MainMenu;

        public static string Resolve()
        {
            var s = NextScene != null ? NextScene() : null;
            if (string.IsNullOrEmpty(s)) s = SceneNames.Loading;
            if (s == SceneNames.Loading) LoadingFlow.Target = PrivacyFlow.Needed ? SceneNames.Privacy : FirstScene();
            return s;
        }
        /// <summary>The normal first screen (Country, Profile, Gender or the menu). The privacy popup goes on with it after ACCEPT.</summary>
        public static string FirstScene() => AfterLoading == SceneNames.MainMenu ? ProfileFlow.EntryScene() : AfterLoading;
        public static void ResetToDefault() { NextScene = () => SceneNames.Loading; AfterLoading = SceneNames.MainMenu; }

        /// <summary>Tap/click skips the splash, but only after the first second.</summary>
        public static bool CanSkip(float elapsed) => elapsed >= SkipAfter;
        public static bool IsDone(float elapsed) => elapsed >= TotalSeconds;

        /// <summary>Whole-screen alpha for a time on the splash: fade in 0.5 s, hold, fade out in the last 0.4 s.</summary>
        public static float Alpha(float elapsed)
        {
            if (elapsed < FadeIn) return elapsed / FadeIn;
            if (elapsed > TotalSeconds - FadeOut) return UnityEngine.Mathf.Clamp01((TotalSeconds - elapsed) / FadeOut);
            return 1f;
        }
    }
}
