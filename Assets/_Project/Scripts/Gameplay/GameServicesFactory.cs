using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>Builds the one GameServices root with every service, in dependency order.</summary>
    public static class GameServicesFactory
    {
        public static GameServices Create()
        {
            var root = new GameObject("GameServices");
            var services = root.AddComponent<GameServices>(); // Awake sets Instance + DontDestroyOnLoad

            var save = new SaveService(null, true);   // written by a worker, so that a save never holds up a frame
            root.AddComponent<SaveGuard>().Bind(save);
            var settings = new GameSettingsService(save); // loads persisted settings and applies quality / 60 FPS / vSync off

            var audio = root.AddComponent<AudioManager>();
            audio.Initialize(settings);
            root.AddComponent<UiClickSound>();
#if !RD_RELEASE
            FpsTapTarget.OpenSoundTest = SoundTestPanel.Open;
#endif

            var input = new InputService();

            var poolRoot = new GameObject("PoolRoot").transform;
            poolRoot.SetParent(root.transform, false);
            var pool = new PoolService(poolRoot);

            // ONE loading screen only: the Loading scene (LoadingScreen, reached through LoadingFlow.Go). The old code-built LoadingScreenView overlay was removed, so SceneLoader runs without an overlay.
            var loader = new SceneLoader(services, null);

            services.Register<ISaveService>(save);
            var profiles = new ProfileService(save);
            var country = new CountryService(save);
            profiles.Country = country;   // new drivers copy the device country
            services.Register(profiles);
            services.Register(country);
            services.Register<IGameSettings>(settings);
            services.Register<IAudioService>(audio);
            services.Register<IInputService>(input);
            services.Register<IPoolService>(pool);
            services.Register<ISceneLoader>(loader);
            var privacy = new PrivacyGate(save); services.Register(privacy);
            // Everything that may collect data of the phone starts through this gate, after ACCEPT. Later analytics (Firebase, GA4): privacy.WhenAccepted(...), never directly here.
            AdsFactory.Create(services, save, privacy);   // last: a problem with ads never stops the game
            return services;
        }
    }
}
