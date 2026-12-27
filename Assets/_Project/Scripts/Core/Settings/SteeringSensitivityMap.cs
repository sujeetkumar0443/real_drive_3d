using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// Maps the Settings slider (0..1, default 0.6) onto the vehicle input's sensitivity range (<see cref="GameSettingsService.MinSensitivity"/> .. <see cref="GameSettingsService.MaxSensitivity"/>, neutral 1.0).
    /// Two linear pieces so the slider's default 0.6 is exactly the old neutral 1.0 (the driving feel does not change): 0..0.6 -> 0.5..1, 0.6..1 -> 1..2. The F11 developer menu uses the same map.
    /// </summary>
    public static class SteeringSensitivityMap
    {
        public const float DefaultSlider = 0.6f;

        public static float FromSlider(float v01)
        {
            v01 = float.IsNaN(v01) ? DefaultSlider : Mathf.Clamp01(v01);
            return v01 <= DefaultSlider
                ? Mathf.Lerp(GameSettingsService.MinSensitivity, 1f, v01 / DefaultSlider)
                : Mathf.Lerp(1f, GameSettingsService.MaxSensitivity, (v01 - DefaultSlider) / (1f - DefaultSlider));
        }

        public static float ToSlider(float sensitivity)
        {
            sensitivity = float.IsNaN(sensitivity) ? 1f : Mathf.Clamp(sensitivity, GameSettingsService.MinSensitivity, GameSettingsService.MaxSensitivity);
            return sensitivity <= 1f
                ? Mathf.InverseLerp(GameSettingsService.MinSensitivity, 1f, sensitivity) * DefaultSlider
                : DefaultSlider + Mathf.InverseLerp(1f, GameSettingsService.MaxSensitivity, sensitivity) * (1f - DefaultSlider);
        }
    }
}
