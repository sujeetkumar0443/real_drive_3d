using System;

namespace RealDrive.Core
{
    [Serializable]
    public sealed class CountrySave { public string code; }

    /// <summary>
    /// The player's country, saved once per device (not per driver) under the save key "country". New drivers copy it into their profile (<see cref="ProfileService.Country"/>).
    /// A stored code that is not in the <see cref="CountryData"/> list counts as "no country".
    /// </summary>
    public sealed class CountryService
    {
        public const string SaveKey = "country";

        readonly ISaveService _save;
        string _code;

        public CountryService(ISaveService save)
        {
            _save = save;
            if (save != null && save.TryLoad(SaveKey, out CountrySave d) && d != null) _code = CountryData.Contains(d.code) ? CountryData.Normalize(d.code) : null;
        }

        public bool HasCountry => _code != null;
        /// <summary>The saved ISO code, or "" when none is saved.</summary>
        public string CountryCode => _code ?? "";

        /// <summary>Saves the country. Returns false (nothing changes) when the code is not in the list.</summary>
        public bool Set(string code)
        {
            if (!CountryData.Contains(code)) return false;
            _code = CountryData.Normalize(code);
            _save?.Save(SaveKey, new CountrySave { code = _code });
            return true;
        }

        public void Clear()
        {
            _code = null;
            _save?.Delete(SaveKey);
        }
    }
}
