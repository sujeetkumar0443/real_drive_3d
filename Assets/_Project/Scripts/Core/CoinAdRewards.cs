using System;
using System.Globalization;

namespace RealDrive.Core
{
    [Serializable]
    public sealed class CoinAdData
    {
        /// <summary>Local calendar date the counter belongs to, "yyyy-MM-dd" ("" = no ad watched yet).</summary>
        public string date = "";
        /// <summary>Ads paid out on that date.</summary>
        public int used;
    }

    /// <summary>
    /// PROMPT_60: the coins for a watched ad on the Get Coins screen. 250 coins each, at most 5 per calendar day, counted per profile (key "coinads_N"). Knows nothing about ads: <see cref="Grant"/> is called only after a real ad
    /// was watched to the end. Same clock as the Daily Reward; a clock that is turned back never gives new ads.
    /// </summary>
    public sealed class CoinAdRewards
    {
        public const int CoinsPerAd = 250, AdsPerDay = 5;
        public const string KeyPrefix = "coinads_";

        readonly ISaveService _save; readonly string _key; readonly Func<DateTime> _now; readonly Action<int> _addCoins;
        readonly CoinAdData _data = new CoinAdData();

        public CoinAdRewards(ISaveService save, int profileId, Func<DateTime> now = null, Action<int> addCoins = null)
        {
            _save = save; _key = KeyPrefix + profileId; _now = now ?? (() => DailyRewardService.Clock()); _addCoins = addCoins;
            if (save != null && save.TryLoad(_key, out CoinAdData d) && d != null) { _data.date = d.date ?? ""; _data.used = Math.Max(0, d.used); }
        }

        static bool TryDate(string s, out DateTime d) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);

        /// <summary>The saved day still counts: it is today, or the clock was turned back.</summary>
        bool SameDay => TryDate(_data.date, out DateTime d) && _now().Date <= d;
        public int Left => SameDay ? Math.Max(0, AdsPerDay - _data.used) : AdsPerDay;

        /// <summary>One ad was watched to the end: counts it and pays. Returns the coins, 0 when today's ads are used up.</summary>
        public int Grant()
        {
            if (Left <= 0) return 0;
            if (!SameDay) { _data.date = _now().Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); _data.used = 0; }
            _data.used++; _save?.Save(_key, _data); _addCoins?.Invoke(CoinsPerAd);
            return CoinsPerAd;
        }
    }
}