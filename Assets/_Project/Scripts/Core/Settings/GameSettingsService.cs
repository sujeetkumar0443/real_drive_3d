using System;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Holds user settings, persists them on every change and applies graphics settings.</summary>
    public sealed class GameSettingsService : IGameSettings
    {
        public const string SaveKey = "settings";
        public const int FixedTargetFrameRate = 60;
        public const float MinSensitivity = 0.5f;
        public const float MaxSensitivity = 2f;

        readonly ISaveService _save;
        readonly bool _applyToEngine;
        GameSettingsData _data;

        public int TargetFrameRate => FixedTargetFrameRate;
        public QualityPreset Quality => _data.quality;
        public float MasterVolume => _data.masterVolume;
        public float MusicVolume => _data.musicVolume;
        public float SfxVolume => _data.sfxVolume;
        public bool SoundOn => _data.soundOn;
        public bool MusicOn => _data.musicOn;
        public bool VibrationOn => _data.vibrationOn;
        public float SteeringSensitivity01 => SteeringSensitivityMap.ToSlider(_data.steeringSensitivity);
        public ControlScheme ControlScheme => _data.controlScheme;
        public float SteeringSensitivity => _data.steeringSensitivity;
        public CameraMode CameraMode => _data.cameraMode;
        public bool HudEnabled => _data.hudEnabled;
        public bool DebugTouchUi => _data.debugTouchUi;
        public bool DebugReadout => _data.debugReadout;
        public bool MinimapEnabled => _data.minimap;
        public bool RouteRibbonEnabled => _data.routeRibbon;
        public bool TurnArrowsEnabled => _data.turnArrows3d;
        public bool NavBeepsEnabled => _data.navBeeps;
        public event Action Changed;

        /// <param name="applyToEngine">False in unit tests so engine quality state is not touched.</param>
        public GameSettingsService(ISaveService save, bool applyToEngine = true)
        {
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _applyToEngine = applyToEngine;
            if (!_save.TryLoad(SaveKey, out _data) || _data == null) _data = new GameSettingsData();
            Sanitize(_data);
            if (_applyToEngine) QualityApplier.Apply(_data.quality);
        }

        public void SetQuality(QualityPreset quality)
        {
            if (!Enum.IsDefined(typeof(QualityPreset), quality)) quality = QualityPreset.Medium;
            _data.quality = quality;
            if (_applyToEngine) QualityApplier.Apply(quality);
            Commit();
        }

        public void SetMasterVolume(float v) { _data.masterVolume = Mathf.Clamp01(v); Commit(); }
        public void SetMusicVolume(float v) { _data.musicVolume = Mathf.Clamp01(v); Commit(); }
        public void SetSfxVolume(float v) { _data.sfxVolume = Mathf.Clamp01(v); Commit(); }
        public void SetSoundOn(bool on) { if (_data.soundOn == on) return; _data.soundOn = on; Commit(); }
        public void SetMusicOn(bool on) { if (_data.musicOn == on) return; _data.musicOn = on; Commit(); }
        public void SetVibrationOn(bool on) { if (_data.vibrationOn == on) return; _data.vibrationOn = on; Commit(); }
        public void SetSteeringSensitivity01(float v01) { _data.steeringSensitivity = SteeringSensitivityMap.FromSlider(v01); Commit(); }

        public void SetControlScheme(ControlScheme scheme)
        {
            _data.controlScheme = Enum.IsDefined(typeof(ControlScheme), scheme) ? scheme : ControlScheme.Buttons;
            Commit();
        }

        public void SetSteeringSensitivity(float v) { _data.steeringSensitivity = Mathf.Clamp(v, MinSensitivity, MaxSensitivity); Commit(); }

        public void SetCameraMode(CameraMode mode)
        {
            _data.cameraMode = Enum.IsDefined(typeof(CameraMode), mode) ? mode : CameraMode.ChaseFar;
            Commit();
        }

        public void SetHudEnabled(bool enabled) { _data.hudEnabled = enabled; Commit(); }
        public void SetDebugTouchUi(bool enabled) { _data.debugTouchUi = enabled; Commit(); }
        public void SetDebugReadout(bool enabled) { _data.debugReadout = enabled; Commit(); }
        public void SetMinimapEnabled(bool enabled) { _data.minimap = enabled; Commit(); }
        public void SetRouteRibbonEnabled(bool enabled) { _data.routeRibbon = enabled; Commit(); }
        public void SetTurnArrowsEnabled(bool enabled) { _data.turnArrows3d = enabled; Commit(); }
        public void SetNavBeepsEnabled(bool enabled) { _data.navBeeps = enabled; Commit(); }

        void Commit()
        {
            _save.Save(SaveKey, _data);
            Changed?.Invoke();
        }

        static void Sanitize(GameSettingsData d)
        {
            if (!Enum.IsDefined(typeof(QualityPreset), d.quality)) d.quality = QualityPreset.Medium;
            d.masterVolume = Mathf.Clamp01(d.masterVolume);
            d.musicVolume = Mathf.Clamp01(d.musicVolume);
            d.sfxVolume = Mathf.Clamp01(d.sfxVolume);
            if (!Enum.IsDefined(typeof(ControlScheme), d.controlScheme)) d.controlScheme = ControlScheme.Buttons;
            if (!Enum.IsDefined(typeof(CameraMode), d.cameraMode)) d.cameraMode = CameraMode.ChaseFar;
            d.steeringSensitivity = float.IsNaN(d.steeringSensitivity) ? 1f : Mathf.Clamp(d.steeringSensitivity, MinSensitivity, MaxSensitivity);
        }
    }
}
