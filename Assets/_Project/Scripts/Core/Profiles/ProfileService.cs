using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Driver gender (decides the character look later). Unset = not chosen yet; old saves have no value and load as Unset (0).</summary>
    public enum Gender { Unset = 0, Male = 1, Female = 2 }

    [Serializable]
    public sealed class ProfileEntry
    {
        /// <summary>1..3. Also the slot number. Profile 1 owns the legacy "progress" save so old saves keep working.</summary>
        public int id;
        public string name;
        /// <summary>Index into the 6 avatar preset colours (the colours live in the UI).</summary>
        public int colorIndex;
        [SerializeField] Gender _gender;
        /// <summary>Read-only for other code (garage, character screens): `profiles.Current.gender`. Changed only through <see cref="ProfileService.SetGender"/>.</summary>
        public Gender gender => _gender;
        internal void SetGender(Gender g) { _gender = g; }
        [SerializeField] int _characterIndex;
        /// <summary>Which of the 10 looks of this gender (0..9). Old saves have no field and load as 0.</summary>
        public int characterIndex => _characterIndex;
        internal void SetCharacterIndex(int i) { _characterIndex = i; }
        [SerializeField] string _countryCode;
        /// <summary>ISO code of the driver's country ("" when unknown; old saves have no field). Copied from the device country when the driver is created.</summary>
        public string countryCode => _countryCode ?? "";
        internal void SetCountryCode(string c) { _countryCode = c ?? ""; }
    }

    /// <summary>Gender plus look index of a driver: what the in-car driver and later screens need.</summary>
    public readonly struct DriverLook
    {
        public readonly Gender gender; public readonly int index;
        public DriverLook(Gender g, int i) { gender = g; index = i; }
    }

    [Serializable]
    public sealed class ProfileData
    {
        public int currentId;   // 0 = none chosen yet
        public List<ProfileEntry> profiles = new List<ProfileEntry>();
    }

    public enum NameError { None, Empty, TooLong, BadCharacter }

    /// <summary>
    /// Three driver profiles. Only the index (id, name, colour) and the current id are stored here, under key "profiles".
    /// Progress and coins stay in <see cref="ProgressKey"/>: profile 1 keeps the old "progress" file, so a save made before
    /// profiles existed becomes profile 1 without any conversion. Settings are shared by all profiles (one settings file).
    /// </summary>
    public sealed class ProfileService
    {
        public const string SaveKey = "profiles";
        public const string LegacyProgressKey = "progress";
        public const int LooksPerGender = 10, MaxProfiles = 3, MaxNameLength = 12, ColorCount = 6;
        public const string MigratedName = "DRIVER";

        readonly ISaveService _save;
        ProfileData _data = new ProfileData();

        /// <summary>Device country: new drivers copy its code into their profile. Set once when the services are built (null = new drivers get no country).</summary>
        public CountryService Country { get; set; }

        public ProfileService(ISaveService save)
        {
            _save = save;
            if (save != null && save.TryLoad(SaveKey, out ProfileData d) && d != null)
            {
                _data = d; if (_data.profiles == null) _data.profiles = new List<ProfileEntry>();
                Sanitize();
            }
            else if (save != null && save.Exists(LegacyProgressKey))
            {
                // Old single-slot save: it becomes profile 1 and stays the current profile (progress file is not touched).
                _data.profiles.Add(new ProfileEntry { id = 1, name = MigratedName, colorIndex = 0 });
                _data.currentId = 1;
                Persist();
            }
        }

        void Sanitize()
        {
            for (int i = _data.profiles.Count - 1; i >= 0; i--)
            {
                var p = _data.profiles[i];
                if (p == null || p.id < 1 || p.id > MaxProfiles || IndexOf(p.id) != i) { _data.profiles.RemoveAt(i); continue; }
                p.colorIndex = Mathf.Clamp(p.colorIndex, 0, ColorCount - 1);
                p.SetCharacterIndex(Mathf.Clamp(p.characterIndex, 0, LooksPerGender - 1));
                if (p.name == null) p.name = "";
                if (p.countryCode.Length > 0 && !CountryData.Contains(p.countryCode)) p.SetCountryCode("");
            }
            if (Get(_data.currentId) == null) _data.currentId = 0;
        }

        int IndexOf(int id) { for (int i = 0; i < _data.profiles.Count; i++) if (_data.profiles[i] != null && _data.profiles[i].id == id) return i; return -1; }

        public int Count => _data.profiles.Count;
        public bool CanCreate => _data.profiles.Count < MaxProfiles;
        public int CurrentId => _data.currentId;
        public bool HasCurrent => Get(_data.currentId) != null;
        public ProfileEntry Current => Get(_data.currentId);
        public IReadOnlyList<ProfileEntry> Profiles => _data.profiles;

        public ProfileEntry Get(int id) { int i = IndexOf(id); return i >= 0 ? _data.profiles[i] : null; }

        /// <summary>The save key that holds this profile's progress and coins.</summary>
        public static string ProgressKey(int id) => id <= 1 ? LegacyProgressKey : LegacyProgressKey + "_" + id;

        /// <summary>The progress key of the current profile (legacy key when none is chosen, so nothing is lost).</summary>
        public string CurrentProgressKey => ProgressKey(HasCurrent ? _data.currentId : 1);

        /// <summary>Letters (A-Z), digits and spaces only, trimmed, 1-12 characters. `clean` is the trimmed name when valid.
        /// ASCII letters only: the UI font has no other glyphs.</summary>
        public static NameError ValidateName(string raw, out string clean)
        {
            clean = "";
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return NameError.Empty;
            foreach (char c in s)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == ' ')) return NameError.BadCharacter;
            if (s.Length > MaxNameLength) return NameError.TooLong;
            clean = s;
            return NameError.None;
        }

        public static bool IsAllowedChar(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == ' ';

        /// <summary>True when a driver on this phone has this name (upper and lower case count as the same).</summary>
        public bool IsNameUsed(string name) { foreach (var p in _data.profiles) if (string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        /// <summary>Keeps only the allowed characters, trimmed and at most 12 long: "" when nothing usable is left. The result is always valid or empty, so a typed name can never block the player.</summary>
        public static string CleanName(string raw)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (raw ?? "").Trim()) if (IsAllowedChar(c)) sb.Append(c);
            string s = sb.ToString().Trim();
            return s.Length > MaxNameLength ? s.Substring(0, MaxNameLength).Trim() : s;
        }

        /// <summary>EDIT on the profile screen: new name and avatar colour. Nothing else of the driver changes (progress, coins, look, country). False for an unknown driver or an invalid name.</summary>
        public bool SetNameAndColor(int id, string name, int colorIndex)
        {
            var p = Get(id); if (p == null || ValidateName(name, out string clean) != NameError.None) return false;
            p.name = clean; p.colorIndex = Mathf.Clamp(colorIndex, 0, ColorCount - 1); Persist();
            return true;
        }

        /// <summary>Creates a profile in the first free slot. Fails (null) when the name is invalid or all 3 slots are used.</summary>
        public ProfileEntry Create(string name, int colorIndex, out NameError error)
        {
            error = ValidateName(name, out string clean);
            if (error != NameError.None) return null;
            if (!CanCreate) return null;
            int id = 1; while (Get(id) != null) id++;
            var e = new ProfileEntry { id = id, name = clean, colorIndex = Mathf.Clamp(colorIndex, 0, ColorCount - 1) };
            if (Country != null && Country.HasCountry) e.SetCountryCode(Country.CountryCode);
            _data.profiles.Add(e);
            _data.profiles.Sort((a, b) => a.id.CompareTo(b.id));
            Persist();
            return e;
        }

        /// <summary>Removes the profile and its progress. If it was the current one, no profile is current afterwards.</summary>
        public bool Delete(int id)
        {
            int i = IndexOf(id); if (i < 0) return false;
            _data.profiles.RemoveAt(i);
            if (_data.currentId == id) _data.currentId = 0;
            _save?.Delete(ProgressKey(id)); _save?.Delete(CoinAdRewards.KeyPrefix + id);
            Persist();
            return true;
        }

        public bool SetGender(int id, Gender gender)
        {
            var p = Get(id); if (p == null) return false;
            p.SetGender(gender); Persist();
            return true;
        }

        /// <summary>Saves gender and look together (CONTINUE on the gender screen). The index is clamped to 0..9.</summary>
        public bool SetLook(int id, Gender gender, int characterIndex)
        {
            var p = Get(id); if (p == null) return false;
            p.SetGender(gender); p.SetCharacterIndex(Mathf.Clamp(characterIndex, 0, LooksPerGender - 1)); Persist();
            return true;
        }

        /// <summary>Gender + look of the current driver (Unset, 0 when none is chosen). Read by later screens and the in-car driver.</summary>
        public DriverLook CurrentLook { get { var c = Current; return c == null ? new DriverLook(Gender.Unset, 0) : new DriverLook(c.gender, c.characterIndex); } }

        /// <summary>Stores the country on a driver. Returns false for an unknown driver or a code that is not in the list.</summary>
        public bool SetCountry(int id, string code)
        {
            var p = Get(id); if (p == null || !CountryData.Contains(code)) return false;
            p.SetCountryCode(CountryData.Normalize(code)); Persist();
            return true;
        }

        public bool Select(int id)
        {
            if (Get(id) == null) return false;
            _data.currentId = id; Persist();
            return true;
        }

        void Persist() { _save?.Save(SaveKey, _data); }
    }
}
