using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Painted art of the Pause screen (UiKitPaint, no outside art): blue PAUSED banner, indigo SETTINGS button, blue / grey square toggle faces, music-note icon and the "off" slash. Built by "Real Drive > UI > Build Pause Screen" into Resources/PauseArt.asset.</summary>
    public sealed class PauseArt : ScriptableObject
    {
        public const string ResourceName = "PauseArt";
        [Tooltip("Blue slanted PAUSED banner (400x100 reference px).")] public Sprite banner;
        [Tooltip("Indigo SETTINGS button: normal / pressed / disabled.")] public Sprite indigo, indigoPressed, indigoDisabled;
        [Tooltip("Blue square toggle face (sound / music on): normal / pressed.")] public Sprite toggleOn, toggleOnPressed;
        [Tooltip("Grey square toggle face (off): normal / pressed.")] public Sprite toggleOff, toggleOffPressed;
        [Tooltip("White beamed eighth notes with a dark outline.")] public Sprite musicNote;
        [Tooltip("Diagonal line drawn over the icon of a toggle that is off.")] public Sprite slash;

        static PauseArt _cached;
        public static PauseArt Load() { if (_cached == null) _cached = Resources.Load<PauseArt>(ResourceName); return _cached; }
        public bool Complete => banner != null && indigo != null && indigoPressed != null && toggleOn != null && toggleOff != null && musicNote != null && slash != null;
    }
}
