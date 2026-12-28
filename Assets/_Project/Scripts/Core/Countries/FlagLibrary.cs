using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// One flag Sprite per country code (flat flags from flag-icons, MIT, Assets/_Project/Art/Flags). Built by "Real Drive > UI > Build Country Screen" into Resources/FlagLibrary.asset
    /// (same pattern as <see cref="IconLibrary"/>); screens call <see cref="Get"/>, never a path string.
    /// </summary>
    public sealed class FlagLibrary : ScriptableObject
    {
        public const string ResourceName = "FlagLibrary";

        [Serializable] public struct Entry { public string code; public Sprite sprite; }

        public List<Entry> flags = new List<Entry>();

        static FlagLibrary _cached;
        Dictionary<string, Sprite> _map;

        public static FlagLibrary Load() { if (_cached == null) _cached = Resources.Load<FlagLibrary>(ResourceName); return _cached; }
        public static Sprite Get(string code) { var l = Load(); return l != null ? l.Sprite(code) : null; }

        public Sprite Sprite(string code)
        {
            code = CountryData.Normalize(code); if (code == null) return null;
            if (_map == null || _map.Count != flags.Count)
            {
                _map = new Dictionary<string, Sprite>(flags.Count);
                foreach (var e in flags) if (!string.IsNullOrEmpty(e.code)) _map[e.code] = e.sprite;
            }
            return _map.TryGetValue(code, out var s) ? s : null;
        }

        public void Set(string code, Sprite s)
        {
            int i = flags.FindIndex(e => e.code == code);
            var entry = new Entry { code = code, sprite = s };
            if (i >= 0) flags[i] = entry; else flags.Add(entry);
            _map = null;
        }
    }
}
