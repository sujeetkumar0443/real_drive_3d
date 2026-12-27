using RealDrive.Core;
using Unity.Services.LevelPlay;
using UnityEngine;

namespace RealDrive.AdNetwork
{
    /// <summary>
    /// Unity LevelPlay (mediation) with AdMob as the only network. One object per ad unit for the whole game; nothing is destroyed while the player changes screens. Used in every APK when all IDs in AdsConfig are filled in. A test APK first starts AdMob with this phone as a Google test device, so only test ads load; if that fails, no ad is asked for.
    /// The square ad and the banner cannot be moved through the LevelPlay API after they were created, so the Java class AdBridge moves their Android view to the place of the plate.
    /// </summary>
    public sealed class LevelPlayProvider : IAdProvider
    {
        const string Bridge = "com.realdrive.ads.AdBridge";

        readonly AdsConfig _config;
        IAdEvents _events; bool _created;
        readonly LevelPlayBannerAd[] _views = new LevelPlayBannerAd[2]; readonly Vector2[] _places = new Vector2[2]; readonly bool[] _visible = new bool[2];
        LevelPlayInterstitialAd _interstitial; LevelPlayRewardedAd _rewarded;

        public LevelPlayProvider(AdsConfig config) { _config = config; }

        public bool IsTest => false;

        public void Initialize(IAdEvents events)
        {
            _events = events;
            LevelPlay.OnInitSuccess -= InitDone; LevelPlay.OnInitFailed -= InitFailed; LevelPlay.OnInitSuccess += InitDone; LevelPlay.OnInitFailed += InitFailed;
#if RD_RELEASE || !UNITY_ANDROID || UNITY_EDITOR
            StartLevelPlay();
        }

        bool TestAdsOnly => true;
        public void Tick(float dt) { }
#else
            _waited = 0f; Bridged("startAsTestDevice", _config.adMobAppId.Trim());
        }

        /// <summary>Test APK: how long AdMob may take to start before the service tries again.</summary>
        const float TestDeviceTimeout = 20f;
        float _waited = -1f;

        static void Bridged(string method, string text)
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity")) using (var bridge = new AndroidJavaClass(Bridge)) bridge.CallStatic(method, activity, text);
        }

        /// <summary>Asked before every load: true when this phone is a Google test device.</summary>
        bool TestAdsOnly
        {
            get { using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity")) using (var bridge = new AndroidJavaClass(Bridge)) return bridge.CallStatic<bool>("keepTestDevice", activity); }
        }

        public void Tick(float dt)
        {
            if (_waited < 0f) return;
            int state; using (var bridge = new AndroidJavaClass(Bridge)) state = bridge.GetStatic<int>("testDevice");
            if (state == 1) { _waited = -1f; Debug.Log("[Ads] this phone is a Google test device: AdMob test ads only"); LevelPlay.SetMetaData("is_test_suite", "enable"); StartLevelPlay(); }   // the metadata must be set before Init
            else if (state == 2 || (_waited += dt) > TestDeviceTimeout) { _waited = -1f; _events.Post(AdEvent.InitFailed, AdFormat.Mrec, "this phone could not be registered as a Google test device; a test APK then loads no ads"); }
        }
#endif

        void StartLevelPlay() => LevelPlay.Init(_config.appKey.Trim());

        void InitDone(LevelPlayConfiguration c) => _events.Post(AdEvent.Initialized, AdFormat.Mrec);
        void InitFailed(LevelPlayInitError e) => _events.Post(AdEvent.InitFailed, AdFormat.Mrec, e?.ToString());

        /// <summary>LevelPlay allows ad objects only after Init has succeeded. Load is first called then, on the main thread.</summary>
        void Create()
        {
            if (_created) return; _created = true;
            for (int i = 0; i < 2; i++)
            {
                var f = (AdFormat)i; int n = i;
                var ad = new LevelPlayBannerAd(_config.UnitId(f), new LevelPlayBannerAd.Config.Builder()
                    .SetSize(f == AdFormat.Mrec ? LevelPlayAdSize.MEDIUM_RECTANGLE : LevelPlayAdSize.BANNER).SetPosition(LevelPlayBannerPosition.BottomCenter).SetDisplayOnLoad(false).SetRespectSafeArea(false).Build());
                ad.OnAdLoaded += _ => { _events.Post(AdEvent.Loaded, f); if (_visible[n]) Place(n); };
                ad.OnAdLoadFailed += e => _events.Post(AdEvent.LoadFailed, f, e?.ToString());
                ad.OnAdDisplayed += _ => { if (_visible[n]) Place(n); };
                _views[i] = ad;
            }
            _interstitial = new LevelPlayInterstitialAd(_config.UnitId(AdFormat.Interstitial));
            _interstitial.OnAdLoaded += _ => _events.Post(AdEvent.Loaded, AdFormat.Interstitial);
            _interstitial.OnAdLoadFailed += e => _events.Post(AdEvent.LoadFailed, AdFormat.Interstitial, e?.ToString());
            _interstitial.OnAdDisplayed += _ => _events.Post(AdEvent.Displayed, AdFormat.Interstitial);
            _interstitial.OnAdDisplayFailed += (_, e) => _events.Post(AdEvent.DisplayFailed, AdFormat.Interstitial, e?.ToString());
            _interstitial.OnAdClosed += _ => _events.Post(AdEvent.Closed, AdFormat.Interstitial);
            _rewarded = new LevelPlayRewardedAd(_config.UnitId(AdFormat.Rewarded));
            _rewarded.OnAdLoaded += _ => _events.Post(AdEvent.Loaded, AdFormat.Rewarded);
            _rewarded.OnAdLoadFailed += e => _events.Post(AdEvent.LoadFailed, AdFormat.Rewarded, e?.ToString());
            _rewarded.OnAdDisplayed += _ => _events.Post(AdEvent.Displayed, AdFormat.Rewarded);
            _rewarded.OnAdDisplayFailed += (_, e) => _events.Post(AdEvent.DisplayFailed, AdFormat.Rewarded, e?.ToString());
            _rewarded.OnAdRewarded += (_, r) => _events.Post(AdEvent.Rewarded, AdFormat.Rewarded);
            _rewarded.OnAdClosed += _ => _events.Post(AdEvent.Closed, AdFormat.Rewarded);
        }

        public void Load(AdFormat f)
        {
            if (!TestAdsOnly) { _events.Post(AdEvent.LoadFailed, f, "not a Google test device"); return; }
            Create();
            if (f == AdFormat.Interstitial) _interstitial.LoadAd(); else if (f == AdFormat.Rewarded) _rewarded.LoadAd(); else { _views[(int)f].LoadAd(); if (!_visible[(int)f]) _views[(int)f].PauseAutoRefresh(); }
        }

        public bool IsReady(AdFormat f) => _created && (f == AdFormat.Interstitial ? _interstitial.IsAdReady() : f == AdFormat.Rewarded && _rewarded.IsAdReady());

        public bool Show(AdFormat f)
        {
            if (!IsReady(f)) return false;
            if (f == AdFormat.Interstitial) _interstitial.ShowAd(); else _rewarded.ShowAd();
            return true;
        }

        public void ShowView(AdFormat f, Vector2 centre, Vector2 size)
        {
            int i = (int)f; _places[i] = centre; Place(i);
            if (!_visible[i]) { _visible[i] = true; _views[i].ShowAd(); _views[i].ResumeAutoRefresh(); Place(i); }   // placed before it is seen, and again in case the view did not exist yet
        }

        public void HideView(AdFormat f) { int i = (int)f; if (!_visible[i]) return; _visible[i] = false; _views[i].HideAd(); _views[i].PauseAutoRefresh(); }

        void Place(int i)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var bridge = new AndroidJavaClass(Bridge))
                bridge.CallStatic("place", activity, _views[i].GetAdId(), _places[i].x, 1f - _places[i].y);   // Android counts from the top
#endif
        }

#if RD_RELEASE
        public bool CanOpenTestSuite => false;
        public void OpenTestSuite() { }
#else
        public bool CanOpenTestSuite => _created;
        public void OpenTestSuite() => LevelPlay.LaunchTestSuite();
#endif

        public void Dispose()
        {
            if (_events == null) return;   // never started (the game was closed before ACCEPT): do not wake LevelPlay now
            LevelPlay.OnInitSuccess -= InitDone; LevelPlay.OnInitFailed -= InitFailed;
            foreach (var v in _views) v?.DestroyAd();
            _interstitial?.DestroyAd(); _rewarded?.DestroyAd();
        }
    }
}
