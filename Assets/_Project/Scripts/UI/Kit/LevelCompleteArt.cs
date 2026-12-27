using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted art of the Level Complete screen (UiKitPaint, no outside art): gold and dark star, green title banner, dark stat row. Built by "Real Drive > UI > Build Level Complete Screen" into Resources/LevelCompleteArt.asset.</summary>
    public sealed class LevelCompleteArt : ScriptableObject
    {
        public const string ResourceName = "LevelCompleteArt";
        [Tooltip("Earned star: gold with a dark outline and facets.")] public Sprite starOn;
        [Tooltip("Star not earned: dark blue-grey.")] public Sprite starOff;
        [Tooltip("Green slanted LEVEL COMPLETE banner (560x100 reference px).")] public Sprite banner;
        [Tooltip("Red slanted LEVEL FAILED banner (560x100 reference px), painted by the Level Failed builder.")] public Sprite bannerRed;
        [Tooltip("Dark inset row behind one statistic (660x56 reference px).")] public Sprite row;

        static LevelCompleteArt _cached;
        public static LevelCompleteArt Load() { if (_cached == null) _cached = Resources.Load<LevelCompleteArt>(ResourceName); return _cached; }
    }
}
