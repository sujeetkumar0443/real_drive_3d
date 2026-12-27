using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>PROMPT_66: one short line per ad event, for the owner's test phone (adb logcat -s RD_ADS). Main thread only. Does nothing in RD_RELEASE builds.</summary>
    public static class AdLog
    {
#if RD_RELEASE
        public static void Line(string text) { }
#else
        public const string Tag = "RD_ADS";

        public static void Line(string text)
        {
            text = OneLine(text);
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var log = new AndroidJavaClass("android.util.Log")) log.CallStatic<int>("i", Tag, text); return; }
            catch (AndroidJavaException) { }   // then the Unity log has to do
#endif
            Debug.Log(Tag + " " + text);
        }
#endif

        /// <summary>SDK messages may contain line breaks.</summary>
        public static string OneLine(string text) => string.IsNullOrEmpty(text) ? "no reason given" : text.Replace("\r", "").Replace('\n', ' ');
    }
}
