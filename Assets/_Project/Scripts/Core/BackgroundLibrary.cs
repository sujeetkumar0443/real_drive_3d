using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>The named full-screen background pictures.</summary>
    public enum BackgroundId { SharedRoad, MenuHero, LevelSelect, Garage, LevelComplete, LevelFailed }

    /// <summary>
    /// The six screen background sprites (AI-generated images supplied by the project owner). Built by "Real Drive > UI > Build Backgrounds" into Resources/BackgroundLibrary.asset.
    /// Runtime code only reads it (no editor code here): <see cref="Get"/>.
    /// </summary>
    public sealed class BackgroundLibrary : ScriptableObject
    {
        public const string ResourceName = "BackgroundLibrary";

        public Sprite sharedRoad, menuHero, levelSelect, garage, levelComplete, levelFailed;
        [Tooltip("Soft dark-edge texture (alpha only) stretched over every background by UIBackground.")] public Sprite vignette;

        static BackgroundLibrary _cached;
        public static BackgroundLibrary Load() { if (_cached == null) _cached = Resources.Load<BackgroundLibrary>(ResourceName); return _cached; }

        /// <summary>The sprite of a slot; null when the library asset or that slot is missing.</summary>
        public static Sprite Get(BackgroundId id) { var l = Load(); return l != null ? l.Sprite(id) : null; }

        public Sprite Sprite(BackgroundId id)
        {
            switch (id)
            {
                case BackgroundId.SharedRoad: return sharedRoad;
                case BackgroundId.MenuHero: return menuHero;
                case BackgroundId.LevelSelect: return levelSelect;
                case BackgroundId.Garage: return garage;
                case BackgroundId.LevelComplete: return levelComplete;
                case BackgroundId.LevelFailed: return levelFailed;
                default: return null;
            }
        }
    }
}
