using System;
using System.Collections.Generic;

namespace RealDrive.Core
{
    /// <summary>One selectable country: ISO 3166 alpha-2 code and the upper-case English name shown in the UI.</summary>
    public readonly struct Country
    {
        public readonly string code, name;
        public Country(string code, string name) { this.code = code; this.name = name; }
    }

    /// <summary>
    /// The 50 countries of the country selection screen (static list, no asset). <see cref="All"/> is sorted by name in code, so the order is guaranteed whatever order the table below is written in.
    /// Flags come from the <see cref="FlagLibrary"/> by the same code.
    /// </summary>
    public static class CountryData
    {
        public const int Count = 50;
        /// <summary>The country of a player who chooses none (owner's rule, PROMPT_62: always this one; the phone's country, region, language or location is never read).</summary>
        public const string DefaultCode = "US";

        static readonly string[] Table =
        {
            "AR", "ARGENTINA", "AU", "AUSTRALIA", "BD", "BANGLADESH", "BE", "BELGIUM", "BR", "BRAZIL", "CA", "CANADA", "CL", "CHILE", "CN", "CHINA", "CO", "COLOMBIA", "CZ", "CZECHIA",
            "DK", "DENMARK", "EG", "EGYPT", "FI", "FINLAND", "FR", "FRANCE", "DE", "GERMANY", "GR", "GREECE", "HU", "HUNGARY", "IN", "INDIA", "ID", "INDONESIA", "IE", "IRELAND",
            "IT", "ITALY", "JP", "JAPAN", "KE", "KENYA", "KR", "SOUTH KOREA", "MY", "MALAYSIA", "MX", "MEXICO", "NL", "NETHERLANDS", "NZ", "NEW ZEALAND", "NG", "NIGERIA",
            "NO", "NORWAY", "PK", "PAKISTAN", "PE", "PERU", "PH", "PHILIPPINES", "PL", "POLAND", "PT", "PORTUGAL", "QA", "QATAR", "RO", "ROMANIA", "SA", "SAUDI ARABIA",
            "SG", "SINGAPORE", "ZA", "SOUTH AFRICA", "ES", "SPAIN", "LK", "SRI LANKA", "SE", "SWEDEN", "CH", "SWITZERLAND", "TH", "THAILAND", "TR", "TURKEY", "AE", "UAE",
            "GB", "UNITED KINGDOM", "US", "UNITED STATES", "VN", "VIETNAM",
        };

        static readonly Country[] _all = Build();
        static readonly Dictionary<string, int> _index = BuildIndex();

        /// <summary>All countries, alphabetical by name.</summary>
        public static IReadOnlyList<Country> All => _all;

        static Country[] Build()
        {
            var l = new Country[Table.Length / 2];
            for (int i = 0; i < l.Length; i++) l[i] = new Country(Table[i * 2], Table[i * 2 + 1]);
            Array.Sort(l, (a, b) => string.CompareOrdinal(a.name, b.name));
            return l;
        }

        static Dictionary<string, int> BuildIndex()
        {
            var d = new Dictionary<string, int>(_all.Length);
            for (int i = 0; i < _all.Length; i++) d[_all[i].code] = i;
            return d;
        }

        /// <summary>Upper-cases and trims a code; null when it is empty.</summary>
        public static string Normalize(string code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

        /// <summary>Position in <see cref="All"/>, -1 when the code is not in the list.</summary>
        public static int IndexOf(string code) { code = Normalize(code); return code != null && _index.TryGetValue(code, out int i) ? i : -1; }

        public static bool Contains(string code) => IndexOf(code) >= 0;

        public static string NameOf(string code) { int i = IndexOf(code); return i >= 0 ? _all[i].name : ""; }
    }
}
