using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>The painted frames of the country screen (our own procedural art from UiKitPaint, no outside images). Built by "Real Drive > UI > Build Country Screen" into Resources/CountryArt.asset. Every sprite is replaceable.</summary>
    public sealed class CountryArt : ScriptableObject
    {
        public const string ResourceName = "CountryArt";

        [Tooltip("Dark-blue glass frame of the right panel (9-sliced).")] public Sprite panel;
        [Tooltip("Ring (transparent centre) around a flag: dark outline + light-blue border.")] public Sprite flagFrame;
        [Tooltip("Same ring for the selected tile: bright cyan border.")] public Sprite flagFrameSelected;
        [Tooltip("White gloss over the top half of a flag, rounded to the ring.")] public Sprite flagGloss;
        [Tooltip("Vertical scrollbar track and handle (9-sliced).")] public Sprite scrollTrack, scrollHandle;

        static CountryArt _cached;
        public static CountryArt Load() { if (_cached == null) _cached = Resources.Load<CountryArt>(ResourceName); return _cached; }
    }
}
