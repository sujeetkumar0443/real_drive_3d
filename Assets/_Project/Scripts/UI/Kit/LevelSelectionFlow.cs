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
        public const float RoadWidth = 60f;
        /// <summary>The badges of a page (PROMPT_73 picture; the heights are pressed together to 86% so that the info panel keeps its distance to the banner).</summary>
        static readonly Vector2[] Nodes = System.Array.ConvertAll(new[] { new Vector2(130f, 400f), new Vector2(268f, 328f), new Vector2(412f, 262f), new Vector2(560f, 226f), new Vector2(712f, 268f), new Vector2(832f, 360f), new Vector2(968f, 426f), new Vector2(1112f, 400f), new Vector2(1244f, 322f), new Vector2(1388f, 252f) },
            p => new Vector2(p.x * 1.25f, 282.5f + (p.y * 1.25f - 282.5f) * 0.86f));

        public static int PageOf(int level) => Mathf.Clamp((level - 1) / PerPage, 0, PageCount - 1);
        public static int LevelAt(int page, int index) => page * PerPage + index + 1;

        /// <summary>Road centre line at badge position t (0 = first badge, PerPage-1 = last): a smooth curve through all badges (Catmull-Rom).</summary>
        public static Vector2 RoadPoint(float t)
        {
            int i = Mathf.Clamp((int)t, 0, PerPage - 2); float k = Mathf.Clamp01(t - i), k2 = k * k, k3 = k2 * k;
            Vector2 a = Nodes[Mathf.Max(i - 1, 0)], b = Nodes[i], c = Nodes[i + 1], d = Nodes[Mathf.Min(i + 2, PerPage - 1)];
            return 0.5f * (2f * b + (c - a) * k + (2f * a - 5f * b + 4f * c - d) * k2 + (3f * b - a - 3f * c + d) * k3);
        }
        public static float RoadX(float t) => RoadPoint(t).x;
        public static float RoadY(float t) => RoadPoint(t).y;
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
