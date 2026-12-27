using System;
using System.Globalization;

namespace RealDrive.Core
{
    [Serializable]
    public sealed class DailyData
    {
        /// <summary>The day (1..7) that the next claim gives. 0 in a fresh save = Day 1.</summary>
        public int streakDay;
        /// <summary>Local calendar date of the last claim, "yyyy-MM-dd" ("" = never).</summary>
        public string lastClaimDate = "";
        /// <summary>True once Day 7 was claimed (the garage screen reads it later; no car model exists yet).</summary>
        public bool freeCarUnlocked;
    }

    /// <summary>What the Daily Reward screen needs. <see cref="day"/> is today's card: the day a claim would give, or the day already claimed today.</summary>
    public readonly struct DailyStatus
    {
        public readonly int day, reward;
        public readonly bool claimable, claimedToday;
        public DailyStatus(int day, int reward, bool claimable, bool claimedToday) { this.day = day; this.reward = reward; this.claimable = claimable; this.claimedToday = claimedToday; }
        public bool FreeCar => day == DailyRewardService.FreeCarDay;
    }

    /// <summary>
    /// 7-day login reward, saved per profile (key "daily_N"). Rules (device local calendar date):
    /// claimable when the last claim was not today; a claim pays that day's reward and advances the streak (Day 7 wraps to Day 1);
    /// a gap of 3 or more days since the last claim (two or more whole days missed) restarts at Day 1, a gap of 2 (one missed day) keeps the streak;
    /// a device date before the last claim is never claimable (no free rewards by turning the clock back). The time source is injectable.
    /// </summary>
    public sealed class DailyRewardService
    {
        public const int Days = 7, FreeCarDay = 7, ResetGapDays = 3;
        public const string KeyPrefix = "daily_";
        public static readonly int[] Rewards = { 100, 200, 300, 500, 750, 1000, 1500 };

        /// <summary>Default clock for the running game.</summary>
        public static Func<DateTime> Clock = () => DateTime.Now;

        readonly ISaveService _save;
        readonly string _key;
        readonly Func<DateTime> _now;
        readonly Action<int> _addCoins;
        DailyData _data = new DailyData();

        /// <param name="addCoins">Pays coins into the profile (the progress store's AddCoins). Null = the reward is only counted.</param>
        public DailyRewardService(ISaveService save, int profileId, Func<DateTime> now = null, Action<int> addCoins = null)
        {
            _save = save; _key = KeyPrefix + profileId; _now = now ?? (() => Clock()); _addCoins = addCoins;
            if (save != null && save.TryLoad(_key, out DailyData d) && d != null) { _data = d; if (_data.lastClaimDate == null) _data.lastClaimDate = ""; }
        }

        public static int RewardFor(int day) => Rewards[Math.Max(1, Math.Min(Days, day)) - 1];

        /// <summary>Service of the current driver (null when no driver is chosen).</summary>
        public static DailyRewardService ForCurrent(ProfileService profiles, ISaveService save, Action<int> addCoins = null) =>
            profiles != null && profiles.HasCurrent ? new DailyRewardService(save, profiles.CurrentId, null, addCoins) : null;

        /// <summary>True when the current driver has a reward to claim today (false without a driver).</summary>
        public static bool IsClaimable(ProfileService profiles, ISaveService save) => ForCurrent(profiles, save)?.Peek().claimable ?? false;

        public bool FreeCarUnlocked => _data.freeCarUnlocked;
        /// <summary>The day the next claim gives (1..7), before the missed-days rule.</summary>
        public int StreakDay => Streak();

        int Streak() => _data.streakDay < 1 || _data.streakDay > Days ? 1 : _data.streakDay;
        static int Prev(int d) => d <= 1 ? Days : d - 1;

        static bool TryDate(string s, out DateTime d) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

        /// <summary>Today's day, its reward and whether it can be claimed. Changes nothing.</summary>
        public DailyStatus Peek()
        {
            DateTime today = _now().Date;
            int streak = Streak();
            if (!TryDate(_data.lastClaimDate, out DateTime last)) return new DailyStatus(streak, RewardFor(streak), true, false);
            int gap = (today - last.Date).Days;
            if (gap < 0) return new DailyStatus(streak, RewardFor(streak), false, false);   // clock turned back
            if (gap == 0) { int d = Prev(streak); return new DailyStatus(d, RewardFor(d), false, true); }
            int day = gap >= ResetGapDays ? 1 : streak;
            return new DailyStatus(day, RewardFor(day), true, false);
        }

        /// <summary>When the next reward can be claimed: local midnight after the last claim (null = never claimed). Always worked out from the saved date, so a restart, a sleeping phone or a clock that was turned back changes nothing.</summary>
        public DateTime? NextClaimTime => TryDate(_data.lastClaimDate, out DateTime last) ? last.Date.AddDays(1) : (DateTime?)null;
        /// <summary>Time left until <see cref="NextClaimTime"/>, zero when a reward is waiting.</summary>
        public TimeSpan TimeToNext { get { var next = NextClaimTime; var left = next.HasValue ? next.Value - _now() : TimeSpan.Zero; return left > TimeSpan.Zero ? left : TimeSpan.Zero; } }
        /// <summary>Number of the calendar day: a new reward is due at most once per period.</summary>
        public int Period => (int)(_now().Date.Ticks / TimeSpan.TicksPerDay);
        /// <summary>"NEXT REWARD IN HH:MM:SS", rounded up to whole seconds (hours go on past 24 when the clock was turned back).</summary>
        public static string CountdownText(TimeSpan left) { long s = Math.Max(0L, (long)Math.Ceiling(left.TotalSeconds)); return $"NEXT REWARD IN {s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}"; }

        /// <summary>Pays today's reward (coins into the profile, Day 7 also the free car) and advances the streak. Returns the coins, 0 when nothing is claimable.</summary>
        public int Claim()
        {
            var st = Peek();
            if (!st.claimable) return 0;
            _addCoins?.Invoke(st.reward);
            if (st.day == FreeCarDay) _data.freeCarUnlocked = true;
            _data.streakDay = st.day >= Days ? 1 : st.day + 1;
            _data.lastClaimDate = _now().Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            _save?.Save(_key, _data);
            return st.reward;
        }

        /// <summary>F7: forget the streak, the last claim and the free car.</summary>
        public void Reset() { _data = new DailyData(); _save?.Delete(_key); }
    }
}
