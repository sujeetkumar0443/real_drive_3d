using System;

namespace RealDrive.Core
{
    public interface IGameSettings
    {
        /// <summary>Fixed project target (60 FPS, vSync off). Not user-configurable.</summary>
        int TargetFrameRate { get; }
        QualityPreset Quality { get; }
        float MasterVolume { get; }
        float MusicVolume { get; }
        float SfxVolume { get; }
        /// <summary>Sound-effects switch (pause screen). Off = every sfx bus reads 0.</summary>
        bool SoundOn { get; }
        /// <summary>Music switch (pause screen). Off = the music bus reads 0.</summary>
        bool MusicOn { get; }
        /// <summary>Vibration switch (Settings screen); <see cref="Haptics"/> respects it.</summary>
        bool VibrationOn { get; }
        /// <summary>Steering sensitivity as the Settings slider shows it, 0..1 (default 0.6). Maps onto <see cref="SteeringSensitivity"/>; see <see cref="SteeringSensitivityMap"/>.</summary>
        float SteeringSensitivity01 { get; }
        ControlScheme ControlScheme { get; }
        float SteeringSensitivity { get; }
        CameraMode CameraMode { get; }
        bool HudEnabled { get; }
        bool DebugTouchUi { get; }
        bool DebugReadout { get; }
        bool MinimapEnabled { get; }
        bool RouteRibbonEnabled { get; }
        bool TurnArrowsEnabled { get; }
        bool NavBeepsEnabled { get; }
        event Action Changed;
        void SetQuality(QualityPreset quality);
        void SetMasterVolume(float v);
        void SetMusicVolume(float v);
        void SetSfxVolume(float v);
        void SetSoundOn(bool on);
        void SetMusicOn(bool on);
        void SetVibrationOn(bool on);
        void SetSteeringSensitivity01(float v01);
        void SetControlScheme(ControlScheme scheme);
        void SetSteeringSensitivity(float v);
        void SetCameraMode(CameraMode mode);
        void SetHudEnabled(bool enabled);
        void SetDebugTouchUi(bool enabled);
        void SetDebugReadout(bool enabled);
        void SetMinimapEnabled(bool enabled);
        void SetRouteRibbonEnabled(bool enabled);
        void SetTurnArrowsEnabled(bool enabled);
        void SetNavBeepsEnabled(bool enabled);
    }
}
