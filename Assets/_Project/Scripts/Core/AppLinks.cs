using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Outside links of the Settings screen. No URL is invented: <see cref="PrivacyPolicyUrl"/> stays empty until the owner publishes a policy.</summary>
    public static class AppLinks
    {
        /// <summary>Set this once the privacy policy page exists. Empty = the Settings screen shows "LINK NOT SET YET".</summary>
        public const string PrivacyPolicyUrl = "";

        /// <summary>Overridable for tests (the real value is <see cref="PrivacyPolicyUrl"/>).</summary>
        public static string PrivacyOverride;
        public static string PrivacyUrl => PrivacyOverride ?? PrivacyPolicyUrl;

        public static string RateMarketUrl(string id) => "market://details?id=" + id;
        public static string RateWebUrl(string id) => "https://play.google.com/store/apps/details?id=" + id;

        /// <summary>URLs opened by the last <see cref="Open"/> (tests).</summary>
        public static string LastOpened { get; private set; }

        public static bool CanOpen(string url) => !string.IsNullOrEmpty(url) && !Application.isEditor;

        /// <summary>Opens the URL; false (nothing opened) when it is empty or when running in the Editor.</summary>
        public static bool Open(string url)
        {
            if (!CanOpen(url)) return false;
            LastOpened = url; Application.OpenURL(url); return true;
        }

        public static bool OpenPrivacy() => Open(PrivacyUrl);

        /// <summary>RATE US: <c>market://details?id=</c> on Android, the play.google.com page elsewhere. False (nothing opened) in the Editor.</summary>
        public static bool OpenRate()
        {
            string id = Application.identifier;
            if (string.IsNullOrEmpty(id) || Application.isEditor) return false;
#if UNITY_ANDROID
            LastOpened = RateMarketUrl(id);   // opens the Play Store app; the web link is for devices without it
#else
            LastOpened = RateWebUrl(id);
#endif
            Application.OpenURL(LastOpened);
            return true;
        }

        public static void ResetForTests() { PrivacyOverride = null; LastOpened = null; }
    }
}
