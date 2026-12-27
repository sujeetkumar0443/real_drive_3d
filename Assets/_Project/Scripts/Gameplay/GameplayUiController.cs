using RealDrive.Core;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Creates and coordinates the gameplay UI (HUD, touch controls, pause menu) for a driving scene and
    /// handles the real Pause screen (<see cref="PauseFlow"/>: HUD pause button, Esc, Android Back) and, on F11, the old developer menu (quality, controls, time of day).
    /// </summary>
    public sealed class GameplayUiController : MonoBehaviour
    {
        [SerializeField] PlayerCarSpawner spawner;

        IInputService _input;
        IGameSettings _settings;
        ISceneLoader _loader;
        IAudioService _audio;
        ITimeOfDay _time;
        GameHud _hud;
        TouchControlsView _touch;
        GameplayHud _gameplayHud;
        PauseMenu _pause;
        bool _paused;
        Vector3 _lastCar;

        public bool IsPaused => _paused;

        public void Configure(PlayerCarSpawner s) { spawner = s; }

        void Awake()
        {
            if (GameServices.Instance == null) { enabled = false; return; } // WorldTestController redirects to Bootstrap
            var gs = GameServices.Instance;
            _input = gs.Get<IInputService>();
            _settings = gs.Get<IGameSettings>();
            _loader = gs.Get<ISceneLoader>();
            gs.TryGet(out _audio);
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();

            UiFactory.EnsureEventSystem();
            _hud = new GameObject("HUD").AddComponent<GameHud>();
            _hud.transform.SetParent(transform, false);
            _hud.Initialize(_settings);
            // The gameplay HUD (prefab in the scene) has its own pads and replaces the old developer HUD and the old placeholder touch buttons; without it the old ones stay.
            _gameplayHud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include);
            _hud.DevVisible = _gameplayHud == null;   // the old developer HUD is shown again by F11
            if (_gameplayHud == null)
            {
                _touch = new GameObject("TouchControls").AddComponent<TouchControlsView>();
                _touch.transform.SetParent(transform, false);
                _touch.Initialize(_input, _settings);
            }
            _pause = new GameObject("PauseMenu").AddComponent<PauseMenu>();
            _pause.transform.SetParent(transform, false);
            _pause.Initialize(_settings, () => SetPaused(false), Restart, ToMainMenu);
            PauseFlow.Configure(_settings, _loader, _audio);
            Ads.FreeRoamSeconds = 0f;
        }

        void Update()
        {
            var c = _input.Commands;
            if (_input.PausePressed && !Ads.InputBlocked)
            {
                if (_paused) SetPaused(false);                   // Esc closes the developer menu first
                else if (!PauseFlow.Toggle()) SetPaused(true);   // no PauseOverlay in the scene (builder not run): fall back to the developer menu
            }
            if ((c & DriveCommands.ToggleDevMenu) != 0 && !PauseFlow.IsOpen) SetPaused(!_paused);
            if (GamePauseState.Paused) return;                      // Pause screen open: no debug / time keys either
            if ((c & DriveCommands.ToggleTouchUi) != 0) _settings.SetDebugTouchUi(!_settings.DebugTouchUi);
            if ((c & DriveCommands.ToggleDevReadout) != 0) _settings.SetDebugReadout(!_settings.DebugReadout);
            if (_time == null) GameServices.Instance.TryGet(out _time);
            if (_time != null && (c & TimeCommands) != 0) HandleTimeCommands(c);
            if (spawner != null && spawner.Car != null) { _hud.SetCar(spawner.Car); CountFreeRoam(spawner.Car.transform.position); }
            if (_gameplayHud != null) _hud.DevVisible = _paused;   // F11 developer menu open: the old developer HUD is visible
        }

        /// <summary>Seconds really driven in Free Roam (a standing car does not count): the ad on the way to the Main Menu needs three minutes of them.</summary>
        void CountFreeRoam(Vector3 car)
        {
            float dt = Time.deltaTime, step = 0.5f * dt;
            if (dt > 0f && PauseFlow.IsFreeRoam && (car - _lastCar).sqrMagnitude > step * step) Ads.FreeRoamSeconds += dt;
            _lastCar = car;
        }

        const DriveCommands TimeCommands = DriveCommands.TimeFaster | DriveCommands.TimeSlower | DriveCommands.TimePause |
            DriveCommands.TimeDawn | DriveCommands.TimeNoon | DriveCommands.TimeSunset | DriveCommands.TimeNight;

        void HandleTimeCommands(DriveCommands c)
        {
            if ((c & DriveCommands.TimeFaster) != 0) _time.StepSpeed(+1);
            if ((c & DriveCommands.TimeSlower) != 0) _time.StepSpeed(-1);
            if ((c & DriveCommands.TimePause) != 0) _time.SetPaused(!_time.Paused);
            if ((c & DriveCommands.TimeDawn) != 0) _time.Jump(TimeOfDayPreset.Dawn);
            if ((c & DriveCommands.TimeNoon) != 0) _time.Jump(TimeOfDayPreset.Noon);
            if ((c & DriveCommands.TimeSunset) != 0) _time.Jump(TimeOfDayPreset.Sunset);
            if ((c & DriveCommands.TimeNight) != 0) _time.Jump(TimeOfDayPreset.Night);
        }

        void SetPaused(bool paused)
        {
            _paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            _audio?.SetPaused(paused);
            if (paused) _pause.Open(); else _pause.Close();
        }

        void Restart()
        {
            SetPaused(false);
            LoadingFlow.Go(_loader, SceneNames.GameWorld);
        }

        void ToMainMenu()
        {
            SetPaused(false);
            LoadingFlow.Go(_loader, SceneNames.MainMenu);
        }

        void OnDestroy()
        {
            PauseFlow.Reset();   // restores the time scale if the scene is unloaded while the Pause screen is open
            Time.timeScale = 1f;
            _audio?.SetPaused(false);
        }
    }
}
