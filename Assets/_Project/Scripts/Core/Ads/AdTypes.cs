using System;
using UnityEngine;

namespace RealDrive.Core
{
    public enum AdFormat { Mrec, Banner, Interstitial, Rewarded }

    /// <summary>Every place in the game that may show an ad. There is no other place: a screen that is not in this list cannot ask for one.</summary>
    public enum AdPlacement
    {
        // full-screen ads between two screens (InterstitialPolicy)
        CountryDone, GenderDone, ModeTaxi, FreeRoamExit, PauseHome, LevelResult,
        // square ads and banners
        MrecCountry, MrecGender, MrecPause, MrecLevelComplete, MrecLevelFailed, BannerMode, BannerLevel,
        // rewarded videos
        RewardGetCoins, RewardDouble, RewardContinue,
    }

    /// <summary>Why a full-screen ad opened or did not open.</summary>
    public enum AdDecision { Show, NotAllowed, Off, NotFirstStart, ShortDrive, NotDue, Busy, TooSoon, NotReady }

    public enum AdEvent { Initialized, InitFailed, Loaded, LoadFailed, Displayed, DisplayFailed, Rewarded, Closed }

    /// <summary>Receives what an ad SDK reports. May be called from any thread.</summary>
    public interface IAdEvents { void Post(AdEvent e, AdFormat format, string info = null); }

    /// <summary>One source of ads: Unity LevelPlay on the phone, or the drawn test ads. Only <see cref="AdsService"/> talks to it, always on the main thread.</summary>
    public interface IAdProvider : IDisposable
    {
        /// <summary>True for the drawn test ads.</summary>
        bool IsTest { get; }
        /// <summary>Starts the SDK and creates one object per format. Ends with Initialized or InitFailed.</summary>
        void Initialize(IAdEvents events);
        void Load(AdFormat format);
        /// <summary>Full-screen formats: an ad is loaded and can open now.</summary>
        bool IsReady(AdFormat format);
        /// <summary>Opens a full-screen ad. False when it could not be started.</summary>
        bool Show(AdFormat format);
        /// <summary>Square ad / banner: shows the loaded view centred at `centre` (0..1 of the screen, y up). `size` is its size as a part of the screen; an SDK view has its own fixed size and ignores it.</summary>
        void ShowView(AdFormat format, Vector2 centre, Vector2 size);
        /// <summary>Hides the view and pauses its automatic refresh. The object stays alive.</summary>
        void HideView(AdFormat format);
        void Tick(float unscaledDeltaTime);
        bool CanOpenTestSuite { get; }
        void OpenTestSuite();
    }

    /// <summary>The consent form (Google UMP). UMP alone decides who is asked; the game never reads the country, region or language of the phone.</summary>
    public interface IConsentProvider
    {
        /// <summary>Asks the server whether a form is needed. `done(false)` = the question failed (no internet).</summary>
        void Request(Action<bool> done);
        /// <summary>UMP allows ad requests now (also true from an earlier start).</summary>
        bool CanRequestAds { get; }
        bool FormRequired { get; }
        void ShowFormIfRequired(Action done);
        bool PrivacyOptionsRequired { get; }
        void ShowPrivacyOptions(Action done);
        /// <summary>Called every frame; brings the answers of the consent library to the main thread.</summary>
        void Tick();
    }

    /// <summary>What the screens see of the ads.</summary>
    public interface IAdsService
    {
        bool IsTest { get; }
        bool IsOn(AdPlacement p);
        /// <summary>A full-screen ad or the consent form is open, or closed a moment ago: buttons and Android Back do nothing.</summary>
        bool InputBlocked { get; }
        bool FullScreenOpen { get; }

        /// <summary>One finished game (complete or failed; a retry is a new game).</summary>
        void GameFinished();
        /// <summary>Goes on through a possible full-screen ad: `proceed` runs exactly once, at once when no ad opens, otherwise after the ad. False = nothing happened (another ad is open, or `proceed` refused).</summary>
        bool Through(AdPlacement p, Func<bool> proceed, bool firstStart = true);

        bool RewardedReady { get; }
        /// <summary>The last try to load a rewarded video failed; the next one comes by itself.</summary>
        bool RewardedFailed { get; }
        /// <summary>Exactly one of the two callbacks runs, once, after the video is closed.</summary>
        bool ShowRewarded(AdPlacement p, Action onRewarded, Action onFailed);

        /// <summary>Asks for the square ad or the banner at this place. True while the ad is really on the screen. Called every frame by the visible <c>AdSlot</c>; allocates nothing.</summary>
        bool RequestView(AdFormat format, object owner, Vector2 centre, Vector2 size);
        void ReleaseView(AdFormat format, object owner);

        bool PrivacyNeeded { get; }
        void OpenPrivacy();
        bool CanOpenTestSuite { get; }
        void OpenTestSuite();
        /// <summary>Five lines for the Sound Test panel of test builds: consent and start, then the four ads.</summary>
        string StatusText();
    }

    /// <summary>The one place where the game reaches its ad service. Without a service (tests, no IDs in a release) every way goes on without ads.</summary>
    public static class Ads
    {
        static IAdsService _service;
        public static IAdsService Service { get => _service; set { _service = value; Changed?.Invoke(); } }

        /// <summary>Something changed that a button may show (an ad became ready, an ad failed, the privacy entry is needed). Always on the main thread.</summary>
        public static event Action Changed;
        internal static void RaiseChanged() => Changed?.Invoke();

        /// <summary>A panel lies over the screen (Sound Test): square ads and banners stay hidden.</summary>
        public static bool PanelOpen;
        /// <summary>Seconds really driven in the current Free Roam drive.</summary>
        public static float FreeRoamSeconds;

        public static bool InputBlocked => _service != null && _service.InputBlocked;
        public static bool IsOn(AdPlacement p) => _service == null || _service.IsOn(p);
        public static void GameFinished() => _service?.GameFinished();
        public static bool Through(AdPlacement p, Func<bool> proceed, bool firstStart = true) => _service != null ? _service.Through(p, proceed, firstStart) : proceed();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _service = null; Changed = null; PanelOpen = false; FreeRoamSeconds = 0f; }
    }
}
