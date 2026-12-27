using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted frames of the Mode Selection cards (UiKitPaint, no outside art). Built by "Real Drive > UI > Build Mode Selection Screen" into Resources/ModeArt.asset. All 9-sliced and replaceable.</summary>
    public sealed class ModeArt : ScriptableObject
    {
        public const string ResourceName = "ModeArt";
        [Tooltip("Blue glass card frame.")] public Sprite card;
        [Tooltip("Grey frame of a locked card.")] public Sprite cardLocked;
        [Tooltip("Rounded dark-blue inset behind the icon.")] public Sprite inset;
        [Tooltip("Same inset, grey, for a locked card.")] public Sprite insetLocked;
        [Tooltip("Thin border drawn on top of the card picture.")] public Sprite border;
        public Sprite borderLocked;
        [Header("PROMPT_50 art (Documentation/Art50)")]
        public Sprite btnBack;
        public Sprite taxi;
        public Sprite freeRoam;
        public Sprite challenges;
        [Tooltip("The Challenges picture at 45% brightness and 60% saturation.")] public Sprite challengesLocked;

        static ModeArt _cached;
        public static ModeArt Load() { if (_cached == null) _cached = Resources.Load<ModeArt>(ResourceName); return _cached; }
    }
}
