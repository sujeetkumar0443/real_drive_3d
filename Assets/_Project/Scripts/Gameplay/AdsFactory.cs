using RealDrive.Core;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>Chooses the source of the ads once at the start: LevelPlay with AdMob in an APK with all IDs, none in an APK without them (no ads, no plates, no rewarded buttons), the drawn test ads only in the Unity Editor.</summary>
    public static class AdsFactory
    {
        public static AdsService Create(GameServices services, ISaveService save, PrivacyGate privacy)
        {
            var config = AdsConfig.Load();
            if (config == null) { Debug.LogError("[Ads] Resources/AdsConfig.asset is missing: no ads."); return null; }
            var source = AdsConfig.SourceFor(config, Application.isEditor, Application.platform == RuntimePlatform.Android);
            IAdProvider provider = null; IConsentProvider consent = null;
            if (source == AdsConfig.Source.LevelPlay)
            {
                provider = new AdNetwork.LevelPlayProvider(config);
#if UNITY_ANDROID && !UNITY_EDITOR
                consent = new AdNetwork.UmpConsent();
#endif
            }
#if UNITY_EDITOR
            else if (source == AdsConfig.Source.Test) provider = new MockAdProvider();
#endif
            Debug.Log("[Ads] source: " + source + (config.MissingIds().Count > 0 ? ", IDs missing: " + config.MissingIds().Count : ""));
            if (provider == null) return null;
            var ads = new AdsService(config, provider, consent, save);
            services.Register<IAdsService>(ads); Ads.Service = ads; privacy.WhenAccepted(ads.Begin);   // no Google form, no LevelPlay and no ad load before ACCEPT; ACCEPT itself is not passed on as consent
            return ads;
        }
    }
}
