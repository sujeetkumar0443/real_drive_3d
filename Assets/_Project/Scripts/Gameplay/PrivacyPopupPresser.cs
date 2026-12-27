#if UNITY_EDITOR
using System.Collections;
using RealDrive.Core;
using RealDrive.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// DEVELOPER QA TOOL (editor only). The ONE place where the automatic driver and the play mode tests get past the privacy popup of a fresh install: they wait for the real popup and press its real ACCEPT button.
    /// The game itself has no switch that skips the popup.
    /// </summary>
    public static class PrivacyPopupPresser
    {
        /// <summary>Waits until the first screen after Loading is open; if it is the popup, presses ACCEPT and waits for the next scene. Done = false: it did not leave in time.</summary>
        public static bool Done { get; private set; }
        /// <summary>The popup was really there in the last run.</summary>
        public static bool Seen { get; private set; }

        public static IEnumerator Accept(float seconds, System.Func<IEnumerator> beforePress = null)
        {
            Done = Seen = false; float until = Time.realtimeSinceStartup + seconds;
            string Now() => SceneManager.GetActiveScene().name;
            bool Early(string n) => n == SceneNames.Bootstrap || n == SceneNames.Splash || n == SceneNames.Loading;
            while (Early(Now()) && Time.realtimeSinceStartup < until) yield return null;
            if (Now() == SceneNames.Privacy)
            {
                Seen = true; for (int i = 0; i < 10; i++) yield return null;
                if (beforePress != null) yield return beforePress();
                Object.FindAnyObjectByType<PrivacyScreen>().acceptButton.Click();
                while (Now() == SceneNames.Privacy && Time.realtimeSinceStartup < until) yield return null;
            }
            Done = !Early(Now()) && Now() != SceneNames.Privacy;
        }
    }
}
#endif