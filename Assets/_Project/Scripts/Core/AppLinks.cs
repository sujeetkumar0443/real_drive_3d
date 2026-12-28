using System;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Outside links of the Main Menu and the Settings screen: the owner's privacy policy page and RATE US.</summary>
    public static class AppLinks
    {
        /// <summary>The owner's privacy policy page. PRIVACY (Main Menu) and PRIVACY POLICY (Settings, also from Pause) open it.</summary>
        public const string PrivacyPolicyUrl = "https://sites.google.com/view/real-drive-3d/home";

        /// <summary>Overridable for tests (the real value is <see cref="PrivacyPolicyUrl"/>).</summary>
        public static string PrivacyOverride;
        public static string PrivacyUrl => PrivacyOverride ?? PrivacyPolicyUrl;

        public static string RateMarketUrl(string id) => "market://details?id=" + id;
        public static string RateWebUrl(string id) => "https://play.google.com/store/apps/details?id=" + id;

        /// <summary>URLs opened by the last <see cref="Open"/> (tests).</summary>
        public static string LastOpened { get; private set; }

        /// <summary>Tests put a fake browser here (true = the page opened). Null = the real one, which never opens anything in the Editor.</summary>
        public static Func<string, bool> BrowserOverride;

        /// <summary>Opens the URL in the browser. False (nothing opened, never an exception) when it is empty, when running in the Editor, or when the phone has no app that can show it.</summary>
        public static bool Open(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            try { if (!(BrowserOverride ?? Browse)(url)) return false; }
            catch (Exception e) { Debug.LogWarning("[AppLinks] The page could not be opened: " + e.Message); return false; }
            LastOpened = url; return true;
        }

        static bool Browse(string url)
        {
            if (Application.isEditor) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
            // Not Application.OpenURL: it does not tell when no browser took the link. startActivity throws then.
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var uriClass = new AndroidJavaClass("android.net.Uri"))
            using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", url))
            using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW", uri))
                activity.Call("startActivity", intent);
#else
            Application.OpenURL(url);
#endif
            return true;
        }

        public static bool OpenPrivacy() => Open(PrivacyUrl);

        /// <summary>A second tap within this many seconds after the store was opened opens nothing: the phone needs a moment to bring the store to the front.</summary>
        public const double RateTapGuard = 1.5;
        static double _rateOpened = double.NegativeInfinity;
        /// <summary>Tests put a fake clock here (seconds). Null = the real one, which also runs while the game is paused.</summary>
        public static Func<double> ClockOverride;

        /// <summary>RATE US: the page of this app in the Play Store app; when no app takes that address, the same page on play.google.com in the browser. False (nothing opened, never an exception) when both fail and always in the Editor.</summary>
        public static bool OpenRate()
        {
            string id = Application.identifier; if (string.IsNullOrEmpty(id)) return false;
            double now = ClockOverride != null ? ClockOverride() : Time.realtimeSinceStartupAsDouble;
            if (now - _rateOpened < RateTapGuard) return true;
            if (!Open(RateMarketUrl(id)) && !Open(RateWebUrl(id))) return false;
            _rateOpened = now; return true;
        }

        public static void ResetForTests() { ClockOverride = null; _rateOpened = double.NegativeInfinity; PrivacyOverride = null; BrowserOverride = null; LastOpened = null; }
    }
}
