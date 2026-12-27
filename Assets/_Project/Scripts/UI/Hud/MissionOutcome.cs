using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;
using LevelResult = RealDrive.Results.LevelResult;
using FailReason = RealDrive.Results.FailReason;
using JobFail = RealDrive.Levels.FailReason;

namespace RealDrive.UI
{
    /// <summary>
    /// What happens when a taxi mission ends. Success: the whole-level result (all passengers, the real time and average mood, coins by the level's rule) goes to <see cref="LevelResultFlow.ShowComplete(LevelResult, ISceneLoader)"/> ONCE
    /// (the stars come from <see cref="RealDrive.Results.StarRating"/> there) and is saved at once through the profile's <see cref="ProgressStore"/> (best stars, unlock of the next level, coins); the Level Complete screen does not save it a second time.
    /// Failure: the job's reason is mapped to the Results one and <see cref="LevelResultFlow.ShowFailed(LevelResult, FailReason, ISceneLoader)"/> opens Level Failed; a snapshot is kept so WATCH AD TO CONTINUE can resume the trip.
    /// </summary>
    public static class MissionOutcome
    {
        /// <summary>The job's own reasons mapped to the Level Failed reasons: time out = TIME IS UP, mood zero = PASSENGER GOT ANGRY. (CRASHED is not a mission failure yet.)</summary>
        public static FailReason Map(JobFail reason) => reason == JobFail.MoodZero ? FailReason.MoodZero : FailReason.TimeUp;

        /// <summary>Level number 1-20 of a mission asset ("level_07" = 7), 0 when it is not one of the menu levels.</summary>
        public static int NumberOf(LevelDefinition def)
        {
            if (def == null) return 0;
            for (int n = 1; n <= LevelInfoCatalog.Count; n++) if (LevelInfoCatalog.IdFor(n) == def.levelId) return n;
            return 0;
        }

        /// <summary>The whole-level result of a finished job. Coins = the level's rule (coinsPerStar x stars + mood bonus), the first-time amount; saving it turns it into the amount paid (a replay pays less); a failed job earns nothing.</summary>
        public static LevelResult Build(LevelDefinition def, int levelNumber, TaxiJob job, MoodSettings settings)
        {
            var r = new LevelResult
            {
                levelNumber = levelNumber, passengersDelivered = job.CompletedTrips, passengersTotal = job.TripCount,
                timeSeconds = job.TotalTime, moodPercent = job.Succeeded ? job.AverageMood : 0f,
            };
            if (job.Succeeded)
            {
                r.stars = RealDrive.Results.StarRating.For(r);
                r.coinsEarned = StarRules.Coins(def, r.stars, r.moodPercent);
            }
            return r;
        }

        /// <summary>Opens the right result screen. Returns true when a screen was started (the scene loader accepted it).</summary>
        public static bool Finish(LevelDefinition def, int levelNumber, TaxiJob job, MoodSettings settings, ProgressStore store, ISceneLoader loader)
        {
            if (def == null || job == null || !job.Ended) return false;
            var result = Build(def, levelNumber, job, settings);
            if (job.Succeeded)
            {
                bool shown = LevelResultFlow.ShowComplete(result, loader);
                LevelResultFlow.Commit(store);   // saves stars / unlock / coins once; the Level Complete screen finds it already saved
                return shown;
            }
            return LevelResultFlow.ShowFailed(result, Map(job.Failure), loader);
        }
    }
}
