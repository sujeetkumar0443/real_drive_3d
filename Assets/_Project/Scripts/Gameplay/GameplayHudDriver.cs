using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Feeds the non-mission parts of the gameplay HUD in World_Test: the real speed and gear of the player car, the coins of the current profile (live), the control scheme, the minimap pose and visibility, and the car for the pads / route arrow.
    /// The mission parts (timer, mood, banner, target) come from <see cref="LevelManager"/> through <see cref="IMissionHud"/>. Per frame it only reads a few values; every text and fill checks "did it change" before it touches the UI.
    /// </summary>
    public sealed class GameplayHudDriver : MonoBehaviour
    {
        [SerializeField] GameplayHud hud;
        [SerializeField] HudControls controls;
        [SerializeField] HudMinimap minimap;
        [SerializeField] PlayerCarSpawner spawner;
        public const float CoinRefreshSeconds = 0.5f;

        IGameSettings _settings;
        ProgressStore _progress;
        VehicleController _car;
        float _nextCoins;
        bool _minimapShown = true;

        public void Configure(GameplayHud h, HudControls c, HudMinimap m, PlayerCarSpawner s) { hud = h; controls = c; minimap = m; spawner = s; }

        void Awake()
        {
            if (GameServices.Instance == null) { enabled = false; return; }
            var gs = GameServices.Instance;
            gs.TryGet(out _settings); gs.TryGet(out IInputService input); gs.TryGet(out ISaveService save); gs.TryGet(out ProfileService profiles);
            _progress = new ProgressStore(save, profiles != null ? profiles.CurrentProgressKey : ProgressStore.SaveKey);
            if (hud == null) hud = GetComponentInChildren<GameplayHud>(true) ?? FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include);
            if (controls == null && hud != null) controls = hud.GetComponent<HudControls>();
            if (minimap == null) minimap = FindAnyObjectByType<HudMinimap>(FindObjectsInactive.Include);
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();
            if (hud == null) { enabled = false; return; }
            if (minimap != null && hud.minimap != null) minimap.Bind(hud.minimap);   // the view of this HUD, also after the prefab was rebuilt
            UiFactory.EnsureEventSystem();
            if (controls != null) controls.Bind(hud, input, _settings);
            hud.SetControlScheme(_settings != null ? _settings.ControlScheme : ControlScheme.Buttons);
            hud.SetCoins(_progress.Coins);
            if (hud.minimap != null) hud.minimap.gameObject.SetActive(true);
        }

        void Update()
        {
            if (hud == null) return;
            var car = spawner != null ? spawner.Car : null;
            if (car != _car)
            {
                _car = car;
                hud.SetCar(car != null ? car.transform : null);
                if (controls != null) controls.SetCar(car);
            }
            if (_car != null)
            {
                var t = _car.Telemetry;
                hud.SetSpeed(t.SpeedKmh / 3.6f, t.Gear); hud.SetEngine(t.RpmArc);
                if (minimap != null) minimap.UpdateView(_car.transform.position, _car.transform.eulerAngles.y);
            }
            if (Time.unscaledTime >= _nextCoins) { _nextCoins = Time.unscaledTime + CoinRefreshSeconds; hud.SetCoins(_progress.Coins); }
            bool mapOn = _settings == null || _settings.MinimapEnabled;
            if (mapOn != _minimapShown) { _minimapShown = mapOn; if (minimap != null) { if (mapOn) minimap.Show(); else minimap.Hide(); } else hud.SetMinimap(mapOn); }
        }
    }
}
