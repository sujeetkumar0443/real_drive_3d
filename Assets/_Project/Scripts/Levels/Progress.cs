using System;
using System.Collections.Generic;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>The outcome of one level attempt (averaged over all passengers).</summary>
    public struct LevelResult
    {
        public bool success;
        public float averageMood;
        public float totalTime;
        public float totalLimit;
    }

    public static class StarRules
    {
        /// <summary>0 = failed, 1 = finished, 2 = mood >= 50, 3 = mood >= 80 and total time within 70% of the limit.</summary>
        public static int Calculate(MoodSettings s, LevelResult r)
        {
            if (!r.success || r.averageMood <= 0f) return 0;
            int stars = 1;
            if (r.averageMood >= s.twoStarMood) stars = 2;
            if (r.averageMood >= s.threeStarMood && r.totalTime <= r.totalLimit * s.threeStarTimeFraction + 0.001f) stars = 3;
            return stars;
        }

        /// <summary>coins = base * stars + floor(mood / 10) * bonus (nothing for a failed level).</summary>
        public static int Coins(LevelDefinition def, int stars, float averageMood)
            => stars <= 0 ? 0 : def.coinsPerStar * stars + Mathf.FloorToInt(averageMood / 10f) * def.moodBonus;
    }

    [Serializable]
    public sealed class LevelRecord
    {
        public string id;
        public int stars;
        public float bestMood;
        public float bestTime;
        public int bestCoins;
    }

    [Serializable]
    public sealed class ProgressData
    {
        public int coins;
        [Tooltip("Level Selection: highest unlocked level number (0 = never set = level 1).")] public int highestUnlocked;
        public List<LevelRecord> levels = new List<LevelRecord>();
        [Tooltip("Garage: cars bought (cars owned by default are not listed).")] public List<string> ownedCars = new List<string>();
        [Tooltip("Garage: the car the game spawns (empty = the default car).")] public string selectedCar = "";
    }

    /// <summary>Stars per level, coins and unlocks. Saved as JSON through ISaveService so it survives restarts.</summary>
    public sealed class ProgressStore
    {
        public const string SaveKey = "progress";
        readonly ISaveService _save;
        readonly string _key;
        ProgressData _data = new ProgressData();

        /// <summary>Progress of one driver profile; `key` comes from <see cref="ProfileService.ProgressKey"/> (default = the legacy single-slot file = profile 1).</summary>
        public ProgressStore(ISaveService save, string key = SaveKey)
        {
            _save = save; _key = string.IsNullOrEmpty(key) ? SaveKey : key;
            if (save != null && save.TryLoad(_key, out ProgressData d) && d != null) { _data = d; if (_data.levels == null) _data.levels = new List<LevelRecord>(); if (_data.ownedCars == null) _data.ownedCars = new List<string>(); if (_data.selectedCar == null) _data.selectedCar = ""; }
        }

        public int Coins => _data.coins;
        public int HighestUnlocked => _data.highestUnlocked;
        /// <summary>Raises (never lowers) the highest unlocked level and saves.</summary>
        public void SetHighestUnlocked(int level) { if (level <= _data.highestUnlocked) return; _data.highestUnlocked = level; Save(); }
        /// <summary>Keeps the best stars (0-3) of a level and saves; returns true when the stored value improved.</summary>
        public bool SetStars(string id, int stars)
        {
            stars = Mathf.Clamp(stars, 0, 3);
            var rec = Find(id);
            if (rec == null) { if (stars <= 0) return false; rec = new LevelRecord { id = id }; _data.levels.Add(rec); }
            if (stars <= rec.stars) return false;
            rec.stars = stars; Save(); return true;
        }
        public int GetStars(string id) { var r = Find(id); return r != null ? r.stars : 0; }
        public float GetBestTime(string id) { var r = Find(id); return r != null ? r.bestTime : 0f; }
        /// <summary>Levels finished with at least one star (the profile "LEVEL n" is this + 1).</summary>
        public int CompletedLevels() { int n = 0; foreach (var r in _data.levels) if (r.stars >= 1) n++; return n; }
        public int TotalStars() { int n = 0; foreach (var r in _data.levels) n += r.stars; return n; }
        LevelRecord Find(string id) { foreach (var r in _data.levels) if (r.id == id) return r; return null; }

        /// <summary>First level, or any level whose required level has at least one star.</summary>
        public bool IsUnlocked(LevelDefinition def) => string.IsNullOrEmpty(def.unlockRequiresLevelId) || GetStars(def.unlockRequiresLevelId) >= 1;

        /// <summary>Not used by the game (only by tests); the game pays through <see cref="PayLevel"/>. Stores a finished attempt. The result's coins (base*stars + mood bonus) are paid in full the first time; a replay pays only the improvement over the best earlier payout (no farming). Returns the coins paid now.</summary>
        public int Record(LevelDefinition def, MoodSettings s, LevelResult result, out int stars, out int fullCoins)
        {
            stars = StarRules.Calculate(s, result);
            fullCoins = StarRules.Coins(def, stars, result.averageMood);
            var rec = Find(def.levelId);
            if (rec == null) { rec = new LevelRecord { id = def.levelId }; _data.levels.Add(rec); }
            int paid = Mathf.Max(0, fullCoins - rec.bestCoins);
            if (stars > rec.stars) rec.stars = stars;
            if (fullCoins > rec.bestCoins) rec.bestCoins = fullCoins;
            if (result.success)
            {
                if (result.averageMood > rec.bestMood) rec.bestMood = result.averageMood;
                if (rec.bestTime <= 0f || result.totalTime < rec.bestTime) rec.bestTime = result.totalTime;
            }
            _data.coins += paid;
            Save();
            return paid;
        }

        public const int ReplayPercent = 50, MinReplayCoins = 10;
        /// <summary>What a successful replay pays at least: 50% of the run's full coins, rounded to the nearest 10 (a half goes up), never less than 10.</summary>
        public static int ReplayCoins(int fullCoins) => Mathf.Max(MinReplayCoins, (Mathf.Max(0, fullCoins) * ReplayPercent + 500) / 1000 * 10);

        /// <summary>
        /// Pays a finished menu level (PROMPT_62) and saves stars, unlock, best result and coins in ONE write, so closing the app can never leave half of it. The first success pays `fullCoins`; a replay pays the improvement over
        /// the best earlier run or <see cref="ReplayCoins"/>, whichever is higher, never both. No star = failed = nothing. Returns the coins paid now.
        /// Saves from before PROMPT_62 know the stars but not the best coins: there the improvement is the additional stars x `coinsPerStar`.
        /// </summary>
        public int PayLevel(string id, int stars, int fullCoins, int unlockLevel, int coinsPerStar)
        {
            stars = Mathf.Clamp(stars, 0, 3); fullCoins = Mathf.Max(0, fullCoins);
            if (stars < 1) return 0;
            var rec = Find(id);
            if (rec == null) { rec = new LevelRecord { id = id }; _data.levels.Add(rec); }
            int paid = fullCoins, best = fullCoins;
            if (rec.stars >= 1)
            {
                int gain = rec.bestCoins > 0 ? fullCoins - rec.bestCoins : (stars - rec.stars) * coinsPerStar;
                paid = Mathf.Max(ReplayCoins(fullCoins), gain);
                best = Mathf.Max(fullCoins, fullCoins - gain);   // the earlier best when this run was worse
            }
            rec.bestCoins = best;
            if (stars > rec.stars) rec.stars = stars;
            if (unlockLevel > _data.highestUnlocked) _data.highestUnlocked = unlockLevel;
            _data.coins += paid;
            Save();
            return paid;
        }

        /// <summary>Adds coins that are not tied to a level (daily reward) and saves.</summary>
        public void AddCoins(int amount) { if (amount <= 0) return; _data.coins += amount; Save(); }

        public bool OwnsCar(string id) => _data.ownedCars.Contains(id);
        public string SelectedCar => _data.selectedCar;
        public void SetSelectedCar(string id) { if (_data.selectedCar == id) return; _data.selectedCar = id ?? ""; Save(); }
        /// <summary>Takes the price and grants the car in one save. False (nothing changes) when the coins are not enough.</summary>
        public bool TryBuyCar(string id, int price)
        {
            if (price < 0 || _data.coins < price || string.IsNullOrEmpty(id) || OwnsCar(id)) return false;
            _data.coins -= price; _data.ownedCars.Add(id); Save();
            return true;
        }

        public void Reset() { _data = new ProgressData(); Save(); }
        public void Save() { _save?.Save(_key, _data); }
    }

    /// <summary>The level chosen in the menu, read by the world scene (null = free roam).</summary>
    public static class LevelSession
    {
        public static LevelDefinition Selected;
        /// <summary>Level number (1-20) chosen on the Level Selection screen; 0 = none (free roam). TODO(gameplay phase): the world scene will load this level's mission content.</summary>
        public static int CurrentLevel;
        /// <summary>Extra seconds granted by WATCH AD TO CONTINUE on the Level Failed screen (0 = none). TODO(gameplay phase): the level timer adds this when the level starts, then resets it to 0.</summary>
        public static int BonusSeconds;
        /// <summary>Where the level was lost (set by the level manager on a failure). WATCH AD TO CONTINUE (BonusSeconds &gt; 0) resumes there; every other start ignores and clears it.</summary>
        public static LevelResume Resume;
    }

    /// <summary>A snapshot of a lost taxi level: the trip, the clock, the passenger moods so far and the car's pose. Used once, by the continue-after-ad start.</summary>
    public sealed class LevelResume
    {
        public int levelNumber, tripIndex, completedTrips;
        public bool riding;
        public float tripTime, totalTime, moodSum;
        public Vector3 position;
        public float headingDeg;
    }
}
