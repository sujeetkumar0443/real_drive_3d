#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.AdNetwork
{
    /// <summary>
    /// Google's User Messaging Platform through the small Java class ConsentBridge. UMP stores the answer where AdMob and LevelPlay read it themselves, and it alone decides who is asked: this game never reads the country, region or language of the phone.
    /// The answers are polled, and only while one is awaited: no call into Java in a normal frame.
    /// </summary>
    public sealed class UmpConsent : IConsentProvider
    {
        const string Bridge = "com.realdrive.ads.ConsentBridge";
        Action<bool> _request; Action _form;

        public bool CanRequestAds { get; private set; }
        public bool FormRequired { get; private set; }
        public bool PrivacyOptionsRequired { get; private set; }

        static void WithActivity(string method)
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var bridge = new AndroidJavaClass(Bridge)) bridge.CallStatic(method, activity);
        }

        void ReadState()
        {
            using (var bridge = new AndroidJavaClass(Bridge))
            {
                CanRequestAds = bridge.GetStatic<bool>("canRequestAds"); FormRequired = bridge.GetStatic<bool>("formRequired"); PrivacyOptionsRequired = bridge.GetStatic<bool>("privacyRequired");
            }
        }

        public void Request(Action<bool> done) { _request = done; WithActivity("readStored"); ReadState(); WithActivity("request"); }
        public void ShowFormIfRequired(Action done) { _form = done; WithActivity("showForm"); }
        public void ShowPrivacyOptions(Action done) { _form = done; WithActivity("showPrivacyOptions"); }

        public void Tick()
        {
            if (_request == null && _form == null) return;
            int request, form; using (var bridge = new AndroidJavaClass(Bridge)) { request = bridge.GetStatic<int>("requestResult"); form = bridge.GetStatic<int>("formResult"); }
            if (_request != null && request != 0) { var cb = _request; _request = null; ReadState(); cb(request == 1); }
            if (_form != null && form != 0) { var cb = _form; _form = null; ReadState(); cb(); }
        }
    }
}
#endif
