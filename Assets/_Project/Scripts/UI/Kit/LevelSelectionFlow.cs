using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Flow step 9: Mode Selection (TAXI MISSIONS) -> Level Selection -> PLAY -> game. Plus the fixed road layout (reference pixels, 1920x1080, top-left origin).</summary>
    public static class LevelSelectionFlow
    {
        public const string BackTarget = SceneNames.ModeSelection;
        public const string PlayTarget = SceneNames.GameWorld;
        public const string LockedMessage = "COMPLETE THE PREVIOUS LEVEL";

        public const int PerPage = 10, PageCount = LevelInfoCatalog.Count / PerPage;
        public const float RoadX0 = 270f, RoadX1 = 1650f, RoadCenterY = 390f, RoadAmplitude = 120f, RoadWidth = 64f;

        public static int PageOf(int level) => Mathf.Clamp((level - 1) / PerPage, 0, PageCount - 1);
        public static int LevelAt(int page, int index) => page * PerPage + index + 1;

        /// <summary>Road centre line at badge position t (0 = first badge, PerPage-1 = last): a smooth wave, 1.5 periods across the page (low, high, low, high).</summary>
        public static float RoadX(float t) => Mathf.Lerp(RoadX0, RoadX1, t / (PerPage - 1));
        public static float RoadY(float t) => RoadCenterY + RoadAmplitude * Mathf.Cos(Mathf.PI * t / 3f);
        public static Vector2 BadgeCenter(int index) => new Vector2(RoadX(index), RoadY(index));

        public const string ComingSoon = "COMING SOON";
        /// <summary>Levels 1-20 have a mission asset (Data/Levels, listed in the LevelCatalog).</summary>
        public static bool HasMission(int level)
        {
            if (!LevelInfoCatalog.IsValid(level)) return false;
            var catalog = LevelCatalog.Load();
            return catalog != null ? catalog.Find(LevelInfoCatalog.IdFor(level)) != null : level <= LevelInfoCatalog.Count;
        }

        /// <summary>PLAY: remember the level and the mode, load the game through Loading; the game scene starts that level's real mission (<see cref="LevelDefinition"/>). A level without a mission asset does not load: false (the screen shows COMING SOON).</summary>
        public static bool OnPlay(int level, ISceneLoader loader)
        {
            if (!LevelInfoCatalog.IsValid(level) || !HasMission(level)) return false;
            LevelSession.Resume = null;
            GameModeService.Set(GameMode.TaxiMissions);
            LevelSession.Selected = null;
            LevelSession.CurrentLevel = level;
            LevelSession.BonusSeconds = 0;
            return LoadingFlow.Go(loader, PlayTarget);
        }

        public static bool OnBack(ISceneLoader loader) => LoadingFlow.Go(loader, BackTarget);
    }
}
