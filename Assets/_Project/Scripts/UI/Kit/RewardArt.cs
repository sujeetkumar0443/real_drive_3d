using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted day-card frames of the Daily Reward screen (UiKitPaint, no outside art). Built by "Real Drive > UI > Build Daily Reward Screen" into Resources/RewardArt.asset. 9-sliced, replaceable.</summary>
    public sealed class RewardArt : ScriptableObject
    {
        public const string ResourceName = "RewardArt";
        public Sprite dayBlue, dayGold, dayGreen;

        static RewardArt _cached;
        public static RewardArt Load() { if (_cached == null) _cached = Resources.Load<RewardArt>(ResourceName); return _cached; }
    }
}
