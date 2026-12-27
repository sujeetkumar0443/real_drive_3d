using System;

namespace RealDrive.Levels
{
    public enum LevelState { Locked, Current, Completed }

    /// <summary>What the Level Selection screen shows for one level (1-20): name, passengers and time limit. Plain data, no scene positions (those live in <see cref="LevelDefinition"/> assets).</summary>
    public readonly struct LevelInfo
    {
        public readonly int number;
        public readonly string name;
        public readonly int passengerCount;
        public readonly int timeLimitSeconds;

        public LevelInfo(int number, string name, int passengerCount, int timeLimitSeconds)
        { this.number = number; this.name = name; this.passengerCount = passengerCount; this.timeLimitSeconds = timeLimitSeconds; }

        /// <summary>Id of the matching mission asset / progress record ("level_01").</summary>
        public string Id => LevelInfoCatalog.IdFor(number);
        /// <summary>m:ss, for example 4:00.</summary>
        public string TimeText => (timeLimitSeconds / 60) + ":" + (timeLimitSeconds % 60).ToString("00");
    }

    /// <summary>
    /// The 20 levels of the menu: name, passenger count and sum of the trip limits, read from the level catalog of the world that is played (PROMPT_55). The table is only the fallback for a missing catalog.
    /// </summary>
    public static class LevelInfoCatalog
    {
        public const int Count = 20;

        static readonly LevelInfo[] All =
        {
            new LevelInfo(1, "MORNING FARE", 1, 100),   new LevelInfo(2, "GRAND ARRIVAL", 1, 90),      new LevelInfo(3, "LUNCH RUSH", 1, 145),
            new LevelInfo(4, "CHECK IN", 1, 130),   new LevelInfo(5, "OFFICE HOURS", 1, 180),    new LevelInfo(6, "MALL RUN", 1, 145),
            new LevelInfo(7, "OVER THE RIVER", 2, 500),  new LevelInfo(8, "SUNSET SHIFT", 2, 435), new LevelInfo(9, "DUSK DOUBLES", 2, 355),
            new LevelInfo(10, "NIGHT TRIO", 3, 845),   new LevelInfo(11, "LATE SHIFT", 3, 640),  new LevelInfo(12, "LAST CALL", 3, 1140),
            new LevelInfo(13, "RIVERSIDE", 3, 1105),    new LevelInfo(14, "DOWNTOWN RUSH", 3, 985), new LevelInfo(15, "HARBOR LOOP", 3, 1120),
            new LevelInfo(16, "NIGHT SHIFT", 3, 1120),  new LevelInfo(17, "HILLSIDE FARE", 3, 1135), new LevelInfo(18, "CITY CIRCUIT", 3, 1075),
            new LevelInfo(19, "MIDNIGHT RUN", 3, 1140), new LevelInfo(20, "GRAND TOUR", 3, 1150),
        };

        public static bool IsValid(int level) => level >= 1 && level <= Count;
        public static LevelInfo Get(int level)
        {
            if (!IsValid(level)) throw new ArgumentOutOfRangeException(nameof(level), "level must be 1-" + Count);
            var catalog = LevelCatalog.Load();
            if (!ReferenceEquals(catalog, _source) || _fromCatalog == null) { _source = catalog; _fromCatalog = From(catalog); }
            return _fromCatalog[level - 1];
        }

        static LevelCatalog _source;
        static LevelInfo[] _fromCatalog;

        /// <summary>The menu entries of one catalog (index 0 = level 1).</summary>
        public static LevelInfo[] From(LevelCatalog catalog)
        {
            var list = (LevelInfo[])All.Clone();
            if (catalog == null) return list;
            for (int i = 0; i < list.Length; i++)
            {
                var def = catalog.Find(IdFor(i + 1)); if (def == null || def.trips == null || def.trips.Length == 0) continue;
                float limit = 0f; foreach (var t in def.trips) limit += t.timeLimit;
                list[i] = new LevelInfo(i + 1, def.title.ToUpperInvariant(), def.trips.Length, (int)Math.Round(limit));
            }
            return list;
        }
        public static string IdFor(int level) => "level_" + level.ToString("00");
    }
}
