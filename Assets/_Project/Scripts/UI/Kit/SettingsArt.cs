using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted art of the Settings screen (UiKitPaint, no outside art). Built by "Real Drive > UI > Build Settings Screen" into Resources/SettingsArt.asset. The blue banner and the indigo buttons come from <see cref="PauseArt"/>.</summary>
    public sealed class SettingsArt : ScriptableObject
    {
        public const string ResourceName = "SettingsArt";
        [Tooltip("Dark inset behind one row (9-sliced).")] public Sprite rowBg;
        [Tooltip("Blue rounded tile behind the white row icon (56x56 reference px).")] public Sprite iconTile;
        [Tooltip("Dark track with a blue border that holds the 3-part selector (9-sliced).")] public Sprite selectorTrack;
        [Tooltip("Selected option: gold glossy segment. Unselected: dark blue (both 9-sliced).")] public Sprite segmentOn, segmentOff;
        [Tooltip("Slider: dark track with a blue border, mint-to-cyan fill (both 9-sliced), white / blue rounded handle.")] public Sprite sliderTrack, sliderFill, sliderHandle;
        [Tooltip("White glyphs for the row icon tiles.")] public Sprite iconSpeaker, iconNote, iconVibration, iconMonitor, iconGamepad, iconArrows;

        static SettingsArt _cached;
        public static SettingsArt Load() { if (_cached == null) _cached = Resources.Load<SettingsArt>(ResourceName); return _cached; }
        public bool Complete => rowBg != null && iconTile != null && selectorTrack != null && segmentOn != null && segmentOff != null && sliderTrack != null && sliderFill != null && sliderHandle != null
                                && iconSpeaker != null && iconNote != null && iconVibration != null && iconMonitor != null && iconGamepad != null && iconArrows != null;
    }
}
