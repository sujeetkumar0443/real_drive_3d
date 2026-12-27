using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using UnityEngine;
using LevelResult = RealDrive.Results.LevelResult;
using FailReason = RealDrive.Results.FailReason;   // the mission job has its own FailReason in RealDrive.Levels

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 10: game (level end, success) -> LEVEL COMPLETE. <see cref="ShowComplete(LevelResult)"/> is the single entry point: it fixes the stars with <see cref="StarRating"/>, puts the result into
    /// <see cref="LevelResultSession"/> and loads the LevelComplete scene. The screen saves the result once (<see cref="Commit"/>). HOME -> Main Menu, RETRY -> the same level, NEXT -> the next level
    /// (after the last level: Level Selection). Failed levels (0 stars) are not shown here: the Level Failed screen comes later.
    /// </summary>
    public static class LevelResultFlow
    {
        public const string HomeTarget = SceneNames.MainMenu, GameTarget = SceneNames.GameWorld, SelectionTarget = SceneNames.LevelSelection, CompleteScene = SceneNames.LevelComplete, FailedScene = SceneNames.LevelFailed;
        public const int ContinueBonusSeconds = 60;
        public const int LastLevel = LevelInfoCatalog.Count;
        public const int SampleCoinsPerStar = 150;

        /// <summary>Opens Level Complete for a finished level through the game's scene loader. False for a failed result, an invalid level or when the loader refused.</summary>
        public static bool ShowComplete(LevelResult result)
        {
            ISceneLoader loader = null;
            var gs = GameServices.Instance;
            if (gs != null) gs.TryGet(out loader);
            return ShowComplete(result, loader);
        }

        public static bool ShowComplete(LevelResult result, ISceneLoader loader)
        {
            if (!LevelInfoCatalog.IsValid(result.levelNumber)) return false;
            result.stars = StarRating.For(result);
            if (result.stars < 1) return false;
            LevelResultSession.Set(result);
            Time.timeScale = 1f;   // the game may have been paused when it ended
            return loader != null && loader.Load(CompleteScene);
        }

        /// <summary>Raised when the rewarded ad of WATCH AD TO CONTINUE paid out: (level, bonus seconds). The gameplay phase will resume the level with the extra time; for now the level is simply started again.</summary>
        public static event System.Action<int, int> ContinueGranted;

        /// <summary>Opens Level Failed for a lost level through the game's scene loader. False for an invalid level or when the loader refused.</summary>
        public static bool ShowFailed(LevelResult result, FailReason reason)
        {
            ISceneLoader loader = null;
            var gs = GameServices.Instance;
            if (gs != null) gs.TryGet(out loader);
            return ShowFailed(result, reason, loader);
        }

        public static bool ShowFailed(LevelResult result, FailReason reason, ISceneLoader loader)
        {
            if (!LevelInfoCatalog.IsValid(result.levelNumber)) return false;
            LevelResultSession.SetFailed(result, reason);   // stars are forced to 0
            Time.timeScale = 1f;
            return loader != null && loader.Load(FailedScene);
        }

        /// <summary>A lost level for the F9 key and the stills: 1 of n delivered, 4:00 on the clock, 41% mood, 80 coins (the numbers of the demo picture).</summary>
        public static LevelResult SampleFailedResult(int level)
        {
            level = Mathf.Clamp(level, 1, LastLevel);
            var info = LevelInfoCatalog.Get(level);
            return new LevelResult { levelNumber = level, passengersDelivered = Mathf.Min(1, info.passengerCount), passengersTotal = info.passengerCount, timeSeconds = 240f, moodPercent = 41f, coinsEarned = 80, stars = 0 };
        }

        /// <summary>The headline of the Level Failed screen.</summary>
        public static string HeadlineFor(FailReason reason) => reason == FailReason.MoodZero ? "PASSENGER GOT ANGRY!" : reason == FailReason.Crashed ? "TOO MANY CRASHES!" : "TIME IS UP!";

        public static string SubLine(LevelResult r) => "YOU DELIVERED " + r.passengersDelivered + " OF " + r.passengersTotal + " PASSENGERS. TRY AGAIN!";

        /// <summary>WATCH AD TO CONTINUE paid out: ONCE per failure it stores the bonus seconds in <see cref="LevelSession.BonusSeconds"/>, raises <see cref="ContinueGranted"/> and loads the game. The level manager sees the bonus
        /// and the <see cref="LevelSession.Resume"/> snapshot, puts the car back where the level was lost and continues that trip with the extra time. False when it was already used.</summary>
        public static bool ContinueRequested(int level, int bonusSeconds, ISceneLoader loader)
        {
            if (!LevelInfoCatalog.IsValid(level) || !LevelResultSession.UseContinue()) return false;
            GameModeService.Set(GameMode.TaxiMissions);
            LevelSession.Selected = null;
            LevelSession.CurrentLevel = level;
            LevelSession.BonusSeconds = bonusSeconds;
            ContinueGranted?.Invoke(level, bonusSeconds);
            LoadingFlow.Go(loader, GameTarget);
            return true;
        }

        /// <summary>A believable finished result for a level (all delivered, 92% mood, 65% of the time limit = 3 stars, 150 coins per star): the F8 debug key and the stills.</summary>
        public static LevelResult SampleResult(int level)
        {
            level = Mathf.Clamp(level, 1, LastLevel);
            var info = LevelInfoCatalog.Get(level);
            var r = new LevelResult { levelNumber = level, passengersDelivered = info.passengerCount, passengersTotal = info.passengerCount, timeSeconds = Mathf.Round(info.timeLimitSeconds * 0.65f), moodPercent = 92f };
            r.stars = StarRating.For(r);
            r.coinsEarned = r.stars * SampleCoinsPerStar;
            return r;
        }

        /// <summary>Saves the shown result (best stars, unlock, coins) once. Returns false when it was already saved.</summary>
        public static bool Commit(ProgressStore store) => LevelResultSession.Commit(store);

        /// <summary>The rewarded double. Returns the coins added; 0 when it was already used for this result.</summary>
        public static int GrantDouble(ProgressStore store) => LevelResultSession.GrantDouble(store);

        public static string NextTarget(int level) => level >= LastLevel ? SelectionTarget : GameTarget;

        public static bool OnHome(ISceneLoader loader)
        {
            LevelResultSession.Clear();
            return LoadingFlow.Go(loader, HomeTarget);
        }

        /// <summary>RETRY: the same level again (taxi missions, like PLAY on Level Selection).</summary>
        public static bool OnRetry(int level, ISceneLoader loader)
        {
            if (!LevelInfoCatalog.IsValid(level)) return false;
            return StartLevel(level, loader);
        }

        /// <summary>NEXT: level + 1; after the last level it goes back to Level Selection.</summary>
        public static bool OnNext(int level, ISceneLoader loader)
        {
            if (!LevelInfoCatalog.IsValid(level)) return false;
            if (level >= LastLevel) { LevelResultSession.Clear(); return LoadingFlow.Go(loader, SelectionTarget); }
            return StartLevel(level + 1, loader);
        }

        static bool StartLevel(int level, ISceneLoader loader)
        {
            LevelResultSession.Clear();
            GameModeService.Set(GameMode.TaxiMissions);
            LevelSession.Selected = null;
            LevelSession.CurrentLevel = level;
            LevelSession.BonusSeconds = 0;
            LevelSession.Resume = null;
            return LoadingFlow.Go(loader, GameTarget);
        }
    }
}
