using System;

namespace RealDrive.Core
{
    /// <summary>Serialized user settings (JSON via SaveService).</summary>
    [Serializable]
    public class GameSettingsData
    {
        public int version = 1;
        public QualityPreset quality = QualityPreset.Medium;
        public float masterVolume = 1f;
        public float musicVolume = 0.8f;
        public float sfxVolume = 1f;
        /// <summary>Pause-screen toggles: sound effects (engine, UI, beeps) and music on/off. Independent of the volumes.</summary>
        public bool soundOn = true;
        public bool musicOn = true;
        /// <summary>Settings screen: vibration (Haptics.Vibrate) on / off.</summary>
        public bool vibrationOn = true;
        public ControlScheme controlScheme = ControlScheme.Buttons;
        public float steeringSensitivity = 1f;
        public CameraMode cameraMode = CameraMode.ChaseFar;
        public bool hudEnabled = true;
        /// <summary>Debug: show the touch UI outside mobile devices (Editor / development builds).</summary>
        public bool debugTouchUi;
        /// <summary>Debug: show the developer text readout.</summary>
        public bool debugReadout;
        // navigation aids (taxi levels)
        public bool minimap = true;
        public bool routeRibbon = true;
        public bool turnArrows3d = true;
        public bool navBeeps = true;
    }
}
