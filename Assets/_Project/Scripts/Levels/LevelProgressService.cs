using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>
    /// Level Selection view of one profile's progress (stars 0-3 per level 1-20, highest unlocked level). It reads and writes the profile's <see cref="ProgressStore"/>,
    /// so it is saved per profile, F7 "reset progress" clears it, and stars earned in the real game (records "level_NN") show up here too.
    /// </summary>
    public sealed class LevelProgressService
    {
        public const int MaxStarsPerLevel = 3;
        public const int MaxStars = LevelInfoCatalog.Count * MaxStarsPerLevel;   // 60

        readonly ProgressStore _store;
        public LevelProgressService(ProgressStore store) { _store = store ?? new ProgressStore(null); }

        /// <summary>Highest playable level: starts at 1 and is raised by <see cref="SetResult"/>; a starred level also unlocks the next one (covers stars from the real game).</summary>
        public int HighestUnlocked
        {
            get
            {
                int h = Mathf.Max(1, _store.HighestUnlocked);
                for (int n = LevelInfoCatalog.Count; n >= 1; n--)
                    if (_store.GetStars(LevelInfoCatalog.IdFor(n)) >= 1) { h = Mathf.Max(h, n + 1); break; }
                return Mathf.Min(h, LevelInfoCatalog.Count);
            }
        }

        public int StarsFor(int level) => LevelInfoCatalog.IsValid(level) ? Mathf.Clamp(_store.GetStars(LevelInfoCatalog.IdFor(level)), 0, MaxStarsPerLevel) : 0;

        /// <summary>Keeps the best stars of the level; 1 or more stars unlock the next level. Invalid levels are ignored.</summary>
        public void SetResult(int level, int stars)
        {
            if (!LevelInfoCatalog.IsValid(level)) return;
            stars = Mathf.Clamp(stars, 0, MaxStarsPerLevel);
            _store.SetStars(LevelInfoCatalog.IdFor(level), stars);
            if (stars >= 1 && level < LevelInfoCatalog.Count) _store.SetHighestUnlocked(level + 1);
        }

        public int TotalStars { get { int n = 0; for (int i = 1; i <= LevelInfoCatalog.Count; i++) n += StarsFor(i); return n; } }

        /// <summary>Locked: above the highest unlocked level. Current: the highest unlocked one. Completed: everything below it.</summary>
        public LevelState StateOf(int level)
        {
            int h = HighestUnlocked;
            return level > h ? LevelState.Locked : level == h ? LevelState.Current : LevelState.Completed;
        }

        public void Reset() => _store.Reset();
    }
}
