using System;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Results
{
    /// <summary>
    /// Shows a rewarded video ad. The real one is <see cref="AdsRewardedService"/> (PROMPT_65), which goes through the one ad service of the game. <see cref="Tick"/> is called every frame by the screen that waits for the ad (it is a no-op for a real SDK).
    /// </summary>
    public interface IRewardedAdService
    {
        /// <summary>False = the DOUBLE REWARD button is hidden (no provider, release build without an SDK).</summary>
        bool IsAvailable { get; }
        /// <summary>A video can start now. The button is shown while <see cref="IsAvailable"/> and active only while this is true.</summary>
        bool IsReady => IsAvailable;
        /// <summary>The last try to load a video failed (no internet, no ad); the next try comes by itself.</summary>
        bool LoadFailed => false;
        bool IsShowing { get; }
        /// <summary>Starts an ad. `onRewarded` runs when the reward was earned, `onFailed` when the ad could not be shown or was cancelled. Returns false when nothing was started.</summary>
        bool Show(Action onRewarded, Action onFailed);
        void Tick(float unscaledDeltaTime);
    }

    /// <summary>PROMPT_65: the rewarded videos of <see cref="Ads.Service"/> (LevelPlay with AdMob; in the Editor the drawn test ads). The reward comes only from the reward message of the ad, exactly once.</summary>
    public sealed class AdsRewardedService : IRewardedAdService
    {
        /// <summary>For the log and the statistics only.</summary>
        public static AdPlacement Placement = AdPlacement.RewardGetCoins;
        public bool IsAvailable => Ads.Service != null;
        public bool IsReady => Ads.Service != null && Ads.Service.RewardedReady;
        public bool LoadFailed => Ads.Service != null && Ads.Service.RewardedFailed;
        public bool IsShowing => Ads.Service != null && Ads.Service.FullScreenOpen;
        public bool Show(Action onRewarded, Action onFailed) { if (Ads.Service != null) return Ads.Service.ShowRewarded(Placement, onRewarded, onFailed); onFailed?.Invoke(); return false; }
        public void Tick(float unscaledDeltaTime) { }   // the ad service is ticked by GameServices
    }

    /// <summary>An APK without ad IDs: no ad provider. Never available, never rewards.</summary>
    public sealed class NoRewardedAdService : IRewardedAdService
    {
        public bool IsAvailable => false;
        public bool IsShowing => false;
        public bool Show(Action onRewarded, Action onFailed) { onFailed?.Invoke(); return false; }
        public void Tick(float unscaledDeltaTime) { }
    }

    /// <summary>
    /// Unity Editor only, never in an APK: pretends an ad was watched and grants the reward after <see cref="Delay"/> seconds (1 s). Not an ad; it exists so the DOUBLE REWARD flow can be tested without an SDK.
    /// </summary>
    public sealed class EditorFakeRewardedAdService : IRewardedAdService
    {
        public const float DefaultDelay = 1f;
        public readonly float Delay;
        Action _onRewarded, _onFailed; float _left;

        public EditorFakeRewardedAdService(float delay = DefaultDelay) { Delay = delay; }

        public static bool AllowedHere(bool isEditor) => isEditor;

        public bool IsAvailable => AllowedHere(Application.isEditor);
        public bool IsShowing => _onRewarded != null;

        public bool Show(Action onRewarded, Action onFailed)
        {
            if (!IsAvailable) { onFailed?.Invoke(); return false; }
            if (IsShowing) return false;
            _onRewarded = onRewarded ?? (() => { }); _onFailed = onFailed; _left = Delay;
            return true;
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (!IsShowing) return;
            _left -= unscaledDeltaTime;
            if (_left > 0f) return;
            var done = _onRewarded; _onRewarded = null; _onFailed = null;
            done();
        }
    }

    /// <summary>Which ad service the game uses. The real one comes from ONE place: <see cref="CreateReal"/>. While there is none <see cref="Current"/> is the Editor fake in the Editor, otherwise none.</summary>
    public static class RewardedAds
    {
        static IRewardedAdService _current, _real;

        /// <summary>
        /// The one place where the real ads are connected: WATCH on the Get Coins screen, DOUBLE REWARD and WATCH AD TO CONTINUE all use it. Null while the game has no ad service (tests, an APK without IDs).
        /// </summary>
        static IRewardedAdService CreateReal() => Ads.Service != null ? new AdsRewardedService() : null;

        /// <summary>Real ads only, never the Editor fake: not available until <see cref="CreateReal"/> returns something. (The tests set their own.)</summary>
        public static IRewardedAdService Real
        {
            get => _real ?? CreateRealOnce() ?? None;
            set => _real = value;
        }

        static readonly NoRewardedAdService None = new NoRewardedAdService();
        static IRewardedAdService _made;
        /// <summary>Kept once made, but "no service" is never remembered: the ad service may start later.</summary>
        static IRewardedAdService CreateRealOnce() { if (Ads.Service == null) return null; return _made ?? (_made = CreateReal()); }

        public static IRewardedAdService Create(bool isEditor) =>
            EditorFakeRewardedAdService.AllowedHere(isEditor) ? (IRewardedAdService)new EditorFakeRewardedAdService() : new NoRewardedAdService();

        public static IRewardedAdService Current
        {
            get => _current ?? (Real is NoRewardedAdService ? Create(Application.isEditor) : Real);
            set => _current = value;
        }
    }
}
