using System;

namespace RealDrive.Core
{
    /// <summary>
    /// PROMPT_65 Part 4: the ONE rule class for full-screen ads between two screens. No Unity time and no SDK inside: the caller says what time it is (seconds, any origin that keeps running between starts).
    /// Only six placements exist. Pause, RESUME, RESTART, FREE ROAM PLAY, PLAY in Level Selection, the start of a level, driving, Splash, Loading, coming back from the background and leaving the game are not placements
    /// and must never become one: Google Play and AdMob forbid unexpected full-screen ads there.
    /// </summary>
    public sealed class InterstitialPolicy
    {
        /// <summary>Saved between starts.</summary>
        [Serializable]
        public sealed class State
        {
            public int finishedGames;
            public bool resultDue;
            public double lastFullScreen;
        }

        readonly AdsConfig _config;
        public State Saved { get; }

        public InterstitialPolicy(AdsConfig config, State state) { _config = config; Saved = state ?? new State(); }

        public static bool IsInterstitial(AdPlacement p) => p >= AdPlacement.CountryDone && p <= AdPlacement.LevelResult;

        /// <summary>Counts one finished game. None after the first 2, then due after every 2nd one: 4, 6, 8 ...</summary>
        public void GameFinished()
        {
            Saved.finishedGames++;
            int over = Saved.finishedGames - _config.gamesWithoutAd;
            if (over > 0 && over % Math.Max(1, _config.everyNthGame) == 0) Saved.resultDue = true;
        }

        /// <param name="firstStart">The country / gender question of the first start (false: opened by EDIT).</param>
        /// <param name="freeRoamSeconds">Seconds driven in the Free Roam drive that ends now.</param>
        public AdDecision Decide(AdPlacement p, double now, bool ready, bool firstStart, float freeRoamSeconds, bool busy)
        {
            if (!IsInterstitial(p)) return AdDecision.NotAllowed;
            if (!_config.IsOn(p)) return AdDecision.Off;
            if ((p == AdPlacement.CountryDone || p == AdPlacement.GenderDone) && !firstStart) return AdDecision.NotFirstStart;
            if (p == AdPlacement.FreeRoamExit && freeRoamSeconds < _config.freeRoamMinutes * 60f) return AdDecision.ShortDrive;
            if (p == AdPlacement.LevelResult && !Saved.resultDue) return AdDecision.NotDue;
            if (busy) return AdDecision.Busy;
            if (Saved.lastFullScreen > now) Saved.lastFullScreen = now;   // the phone's clock was set back: wait the full time from now on, not until the old time comes again
            if (Saved.lastFullScreen > 0 && now - Saved.lastFullScreen < _config.secondsBetweenFullScreenAds) return AdDecision.TooSoon;
            return ready ? AdDecision.Show : AdDecision.NotReady;
        }

        /// <summary>A full-screen ad is (or was until now) on the screen. A rewarded video counts too.</summary>
        public void FullScreenSeen(double now) => Saved.lastFullScreen = now;

        /// <summary>The due ad of the result screen was really shown. Until then it stays due for the next result.</summary>
        public void ResultAdShown() => Saved.resultDue = false;
    }
}
