using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted sprites of the Garage screen (Resources/GarageArt.asset, built by "Real Drive > UI > Build Garage Screen").</summary>
    public sealed class GarageArt : ScriptableObject
    {
        public const string ResourceName = "GarageArt";
        public Sprite back, plus, coinPill, chip, portraitFrame, specPanel, specTab, barTrack, barFill;
        public Sprite buy, buyPressed, select, selectPressed, selected;
        public Sprite cardSelected, cardOwned, cardLocked, cardGlow, padlock;

        public static GarageArt Load() => Resources.Load<GarageArt>(ResourceName);

        public bool Complete =>
            back && plus && coinPill && chip && portraitFrame && specPanel && specTab && barTrack && barFill &&
            buy && buyPressed && select && selectPressed && selected && cardSelected && cardOwned && cardLocked && cardGlow && padlock;
    }
}
