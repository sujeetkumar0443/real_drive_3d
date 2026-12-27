using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted badges of the Level Selection road (UiKitPaint, no outside art). Built by "Real Drive > UI > Build Level Selection Screen" into Resources/LevelArt.asset.</summary>
    public sealed class LevelArt : ScriptableObject
    {
        public const string ResourceName = "LevelArt";
        [Tooltip("Round badge, blue: completed level.")] public Sprite badgeBlue;
        [Tooltip("Round badge, gold: the current level.")] public Sprite badgeGold;
        [Tooltip("Round badge, grey: locked level.")] public Sprite badgeGrey;
        [Tooltip("Cyan ring around the selected badge.")] public Sprite selectRing;
        [Tooltip("Dark empty star slot (an earned star uses the gold icon).")] public Sprite starEmpty;
        [Header("PROMPT_50 art (Documentation/Art50)")]
        public Sprite btnBack;
        public Sprite btnNext;
        [Tooltip("Green PLAY plate without text.")] public Sprite btnPlay;
        public Sprite btnPlayDisabled;
        [Tooltip("9-sliced info panel.")] public Sprite panelInfo;

        static LevelArt _cached;
        public static LevelArt Load() { if (_cached == null) _cached = Resources.Load<LevelArt>(ResourceName); return _cached; }
    }
}
