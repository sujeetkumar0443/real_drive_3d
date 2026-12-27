using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RealDrive.Core
{
    /// <summary>
    /// Applies Low/Medium/High: 60 FPS target, vSync off, "Mobile" quality level, and per-preset URP values
    /// (render scale, shadow distance, MSAA). The URP asset is cloned at runtime so the project asset on disk
    /// is never modified; the original is restored when the application quits.
    /// </summary>
    public static class QualityApplier
    {
        const string MobileLevelName = "Mobile";
        static UniversalRenderPipelineAsset _original;
        static UniversalRenderPipelineAsset _clone;
        static bool _hooked;

        /// <summary>The URP values a preset stands for (pure, so tests can check the mapping without touching the engine).</summary>
        public readonly struct Values
        {
            public readonly float renderScale, shadowDistance; public readonly int msaa, shadowResolution;
            public Values(float scale, float shadow, int msaa, int res) { renderScale = scale; shadowDistance = shadow; this.msaa = msaa; shadowResolution = res; }
        }

        public static Values Describe(QualityPreset preset)
        {
            switch (preset)
            {
                case QualityPreset.Low: return new Values(0.7f, 25f, 1, 512);
                case QualityPreset.High: return new Values(1.0f, 50f, 2, 2048);
                default: return new Values(0.85f, 35f, 1, 1024);
            }
        }

        public static void Apply(QualityPreset preset)
        {
            Application.targetFrameRate = GameSettingsService.FixedTargetFrameRate;
            QualitySettings.vSyncCount = 0;

            int mobile = System.Array.IndexOf(QualitySettings.names, MobileLevelName);
            if (mobile >= 0 && QualitySettings.GetQualityLevel() != mobile)
                QualitySettings.SetQualityLevel(mobile, true);

            var current = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (current == null) return; // not running URP; nothing more to tune

            if (current != _clone)
            {
                if (_clone != null) Object.Destroy(_clone);
                _original = current;
                _clone = Object.Instantiate(_original);
                _clone.name = _original.name + " (runtime)";
            }

            var v = Describe(preset);
            _clone.shadowCascadeCount = 1;
            _clone.renderScale = v.renderScale; _clone.shadowDistance = v.shadowDistance; _clone.msaaSampleCount = v.msaa; _clone.supportsHDR = false; _clone.mainLightShadowmapResolution = v.shadowResolution;

            QualitySettings.renderPipeline = _clone;
            if (!_hooked) { _hooked = true; Application.quitting += Restore; }
        }

        static void Restore()
        {
            if (_original != null) QualitySettings.renderPipeline = _original;
            _clone = null;
            _original = null;
            _hooked = false;
            Application.quitting -= Restore;
        }
    }
}
