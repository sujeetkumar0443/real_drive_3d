using System;
using RealDrive.Levels;
using UnityEngine;

namespace RealDrive.Results
{
    /// <summary>
    /// What the Level Complete screen shows about one finished level attempt. (Not the same type as <see cref="RealDrive.Levels.LevelResult"/>, which is the older mission-averages struct used by the mission star rules; this one is the
    /// whole-level summary the result screens read.) <see cref="stars"/> is filled by <see cref="StarRating"/>: callers should not invent it.
    /// </summary>
    [Serializable]
    public struct LevelResult
    {
        public int levelNumber;
        public int passengersDelivered, passengersTotal;
        public float timeSeconds;
        [Tooltip("Average passenger mood 0-100.")] public float moodPercent;
        [Tooltip("What the run is worth the first time; after LevelResultSession.Commit what was really paid (a replay pays less).")] public int coinsEarned;
        public int stars;

        public bool AllDelivered => passengersTotal > 0 && passengersDelivered >= passengersTotal;
    }

    /// <summary>Why a level was lost (Level Failed screen headline).</summary>
    public enum FailReason { TimeUp, MoodZero, Crashed }

    /// <summary>
    /// The one place that turns a result into 0-3 stars. 3 = everything delivered AND mood at least 85% AND time within 70% of the limit; 2 = everything delivered AND (mood at least 60% OR time within the limit);
    /// 1 = everything delivered; 0 = failed (the Level Failed screen, later). The time limit comes from <see cref="LevelInfo"/> (<see cref="LevelInfoCatalog"/>).
    /// </summary>
    public static class StarRating
    {
        public const float ThreeStarMood = 85f, ThreeStarTimeFraction = 0.7f, TwoStarMood = 60f, TwoStarTimeFraction = 1f;

        public static int Calculate(int delivered, int total, float moodPercent, float timeSeconds, float timeLimitSeconds)
        {
            if (total <= 0 || delivered < total) return 0;
            bool hasLimit = timeLimitSeconds > 0f;
            if (moodPercent >= ThreeStarMood && hasLimit && timeSeconds <= timeLimitSeconds * ThreeStarTimeFraction + 0.0001f) return 3;
            if (moodPercent >= TwoStarMood || (hasLimit && timeSeconds <= timeLimitSeconds * TwoStarTimeFraction + 0.0001f)) return 2;
            return 1;
        }

        /// <summary>Stars of a result, using the time limit of its level (an unknown level counts as "no limit": at best 2 stars through the mood rule).</summary>
        public static int For(LevelResult r)
        {
            float limit = LevelInfoCatalog.IsValid(r.levelNumber) ? LevelInfoCatalog.Get(r.levelNumber).timeLimitSeconds : 0f;
            return Calculate(r.passengersDelivered, r.passengersTotal, r.moodPercent, r.timeSeconds, limit);
        }
    }

    /// <summary>
    /// The result that is passed from the game to the Level Complete scene (a scene load cannot carry arguments), plus two "once" flags: the result is saved once and the double reward can be used once per result.
    /// </summary>
    public static class LevelResultSession
    {
        public static LevelResult Result { get; private set; }
        public static bool Has { get; private set; }
        /// <summary>Stars and coins of this result were already written to the profile.</summary>
        public static bool Saved { get; private set; }
        /// <summary>The rewarded-ad double was already paid for this result.</summary>
        public static bool RewardUsed { get; private set; }
        /// <summary>The result is a lost level (Level Failed screen): only its coins are saved, never stars or unlocks.</summary>
        public static bool Failed { get; private set; }
        public static FailReason Reason { get; private set; }
        /// <summary>WATCH AD TO CONTINUE was already used for this failure (one use per failure).</summary>
        public static bool ContinueUsed { get; private set; }

        public static void Set(LevelResult r) { Result = r; Has = true; Saved = false; RewardUsed = false; Failed = false; Reason = FailReason.TimeUp; ContinueUsed = false; }
        public static void SetFailed(LevelResult r, FailReason reason) { r.stars = 0; Set(r); Failed = true; Reason = reason; }
        public static void Clear() { Result = default; Has = false; Saved = false; RewardUsed = false; Failed = false; Reason = FailReason.TimeUp; ContinueUsed = false; }
        /// <summary>Marks WATCH AD TO CONTINUE as used. False when it was already used (or there is no failed result).</summary>
        public static bool UseContinue() { if (!Has || !Failed || ContinueUsed) return false; ContinueUsed = true; return true; }

        /// <summary>Writes the result to the profile ONCE: best stars (a star unlocks the next level; not for a failed result) and the coins. A replay pays by <see cref="ProgressStore.PayLevel"/>, and the coins of <see cref="Result"/> become the amount that was paid: the screen and the double use it. Returns false when there is no result or it was already saved.</summary>
        public static bool Commit(ProgressStore store)
        {
            if (!Has || Saved || store == null) return false;
            Saved = true;
            if (Failed) { store.AddCoins(Result.coinsEarned); return true; }   // a lost level never changes stars or unlocks (the game gives it 0 coins)
            var r = Result; string id = LevelInfoCatalog.IdFor(r.levelNumber);
            var catalog = LevelCatalog.Load(); var def = catalog != null ? catalog.Find(id) : null;
            r.coinsEarned = store.PayLevel(id, r.stars, r.coinsEarned, Mathf.Min(r.levelNumber + 1, LevelInfoCatalog.Count), def != null ? def.coinsPerStar : 0);
            Result = r;
            return true;
        }

        /// <summary>The rewarded double: pays <see cref="LevelResult.coinsEarned"/> a second time, only once per result. Returns the coins added (0 = refused).</summary>
        public static int GrantDouble(ProgressStore store)
        {
            if (!Has || RewardUsed || Result.coinsEarned <= 0) return 0;
            RewardUsed = true;
            if (store != null) store.AddCoins(Result.coinsEarned);
            return Result.coinsEarned;
        }
    }
}
