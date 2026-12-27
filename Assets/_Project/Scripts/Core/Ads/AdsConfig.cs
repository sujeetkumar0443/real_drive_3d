using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// All ad settings in one asset: Assets/_Project/Resources/AdsConfig.asset. The owner fills in the IDs (see BuildGuide.md, "Fill in the ad IDs"). While one is empty an APK has no ads at all. The drawn test ads exist only in the Unity Editor.
    /// </summary>
    public sealed class AdsConfig : ScriptableObject
    {
        public const string ResourceName = "AdsConfig";
        /// <summary>Google's public sample App ID. Only for test builds: an app without an App ID crashes at the start.</summary>
        public const string SampleAdMobAppId = "ca-app-pub-3940256099942544~3347511713";

        [Header("IDs from the LevelPlay dashboard")]
        [Tooltip("LevelPlay > Settings > Apps: App Key of the Android app.")] public string appKey = "";
        [Tooltip("Ad unit of type Banner, used for the 300x250 square ad.")] public string mrecUnitId = "";
        [Tooltip("Ad unit of type Banner, 320x50.")] public string bannerUnitId = "";
        public string interstitialUnitId = "";
        public string rewardedUnitId = "";

        [Header("ID from the AdMob dashboard")]
        [Tooltip("AdMob > App settings: App ID, with a ~ in the middle.")] public string adMobAppId = "";

        [Header("Full-screen ads: rules")]
        [Min(0)] public float secondsBetweenFullScreenAds = 120f;
        [Tooltip("No ad after the first finished games.")] [Min(0)] public int gamesWithoutAd = 2;
        [Tooltip("Then after every n-th game.")] [Min(1)] public int everyNthGame = 2;
        [Min(0)] public float freeRoamMinutes = 3f;

        [Header("Full-screen ads: on / off")]
        public bool countryDone = true;
        public bool genderDone = true, modeTaxi = true, freeRoamExit = true, pauseHome = true, levelResult = true;

        [Header("Square ads and banners: on / off")]
        public bool mrecCountry = true;
        public bool mrecGender = true, mrecPause = true, mrecLevelComplete = true, mrecLevelFailed = true, bannerMode = true, bannerLevel = true;

        [Header("Rewarded videos: on / off")]
        public bool rewardGetCoins = true;
        public bool rewardDouble = true, rewardContinue = true;

        public static AdsConfig Load() => Resources.Load<AdsConfig>(ResourceName);

        public bool IsOn(AdPlacement p)
        {
            switch (p)
            {
                case AdPlacement.CountryDone: return countryDone;
                case AdPlacement.GenderDone: return genderDone;
                case AdPlacement.ModeTaxi: return modeTaxi;
                case AdPlacement.FreeRoamExit: return freeRoamExit;
                case AdPlacement.PauseHome: return pauseHome;
                case AdPlacement.LevelResult: return levelResult;
                case AdPlacement.MrecCountry: return mrecCountry;
                case AdPlacement.MrecGender: return mrecGender;
                case AdPlacement.MrecPause: return mrecPause;
                case AdPlacement.MrecLevelComplete: return mrecLevelComplete;
                case AdPlacement.MrecLevelFailed: return mrecLevelFailed;
                case AdPlacement.BannerMode: return bannerMode;
                case AdPlacement.BannerLevel: return bannerLevel;
                case AdPlacement.RewardGetCoins: return rewardGetCoins;
                case AdPlacement.RewardDouble: return rewardDouble;
                case AdPlacement.RewardContinue: return rewardContinue;
                default: return false;
            }
        }

        public string UnitId(AdFormat f) => (f == AdFormat.Mrec ? mrecUnitId : f == AdFormat.Banner ? bannerUnitId : f == AdFormat.Interstitial ? interstitialUnitId : rewardedUnitId)?.Trim() ?? "";

        /// <summary>The IDs that are still empty (field name and meaning).</summary>
        public List<string> MissingIds()
        {
            var list = new List<string>();
            void Need(string value, string name) { if (string.IsNullOrWhiteSpace(value)) list.Add(name); }
            Need(appKey, "appKey (LevelPlay App Key)"); Need(mrecUnitId, "mrecUnitId"); Need(bannerUnitId, "bannerUnitId"); Need(interstitialUnitId, "interstitialUnitId"); Need(rewardedUnitId, "rewardedUnitId");
            Need(adMobAppId, "adMobAppId (AdMob App ID)");
            return list;
        }

        /// <summary>The App ID that goes into the Android manifest: the owner's, else the sample in a test build, else null (a release build must stop).</summary>
        public static string ManifestAppId(string adMobAppId, bool release) => !string.IsNullOrWhiteSpace(adMobAppId) ? adMobAppId.Trim() : release ? null : SampleAdMobAppId;

        /// <summary>What must not go into a release: empty or wrong IDs, the sample App ID.</summary>
        public List<string> ReleaseProblems()
        {
            var list = new List<string>();
            foreach (var m in MissingIds()) list.Add("empty ad ID: " + m);
            if (adMobAppId != null && adMobAppId.Trim().StartsWith("ca-app-pub-3940256099942544")) list.Add("the AdMob App ID is Google's public sample");
            list.AddRange(WrongIds());
            return list;
        }

        static readonly System.Text.RegularExpressions.Regex AppIdShape = new System.Text.RegularExpressions.Regex(@"^ca-app-pub-\d+~\d+$");

        /// <summary>IDs that are filled in but cannot be right: they would give an APK without ads, or one that stops at the start. The build refuses them.</summary>
        public List<string> WrongIds()
        {
            var list = new List<string>(); string app = adMobAppId?.Trim() ?? "";
            if (app != "" && !AppIdShape.IsMatch(app)) list.Add("adMobAppId must look like ca-app-pub-123~456 (App ID with ~, not an ad unit ID with /)");
            foreach (var (value, name) in new[] { (appKey, "appKey"), (mrecUnitId, "mrecUnitId"), (bannerUnitId, "bannerUnitId"), (interstitialUnitId, "interstitialUnitId"), (rewardedUnitId, "rewardedUnitId") })
                if (value != null && value.Trim().StartsWith("ca-app-pub-")) list.Add(name + " holds an AdMob ID; it needs the ID from LevelPlay (the AdMob ad unit IDs go into the LevelPlay dashboard)");
            string[] units = { UnitId(AdFormat.Mrec), UnitId(AdFormat.Banner), UnitId(AdFormat.Interstitial), UnitId(AdFormat.Rewarded) };
            for (int i = 0; i < 4; i++) for (int j = i + 1; j < 4; j++) if (units[i] != "" && units[i] == units[j]) list.Add($"the same ad unit ID is used for {(AdFormat)i} and {(AdFormat)j}");
            return list;
        }

        public enum Source { None, Test, LevelPlay }

        /// <summary>Which ads are used. The Editor: the drawn test ads. An APK of any kind: LevelPlay when every ID is there, else none. There is no way to the drawn test ads in an APK.</summary>
        public static Source SourceFor(AdsConfig c, bool editor, bool androidPhone)
        {
            if (editor) return Source.Test;
            return androidPhone && c != null && c.MissingIds().Count == 0 && c.WrongIds().Count == 0 ? Source.LevelPlay : Source.None;
        }
    }
}
