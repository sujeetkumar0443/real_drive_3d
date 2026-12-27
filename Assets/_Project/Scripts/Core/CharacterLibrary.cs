using System;
using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>One selectable driver look.</summary>
    [Serializable]
    public sealed class CharacterEntry
    {
        public string displayName;
        [Tooltip("Rigged Humanoid model with an Animator (avatar assigned, no controller yet).")] public GameObject prefab;
        [Tooltip("Baked bust portrait (editor tool: Real Drive > Characters > Bake Portraits).")] public Sprite portrait;
    }

    /// <summary>
    /// The 10 male and 10 female driver looks. Built by the editor tool "Real Drive > Characters > Build Character Library" into Resources/CharacterLibrary.asset.
    /// Runtime code only reads it (no editor code here).
    /// </summary>
    public sealed class CharacterLibrary : ScriptableObject
    {
        public const int LooksPerGender = 10;
        public const string ResourceName = "CharacterLibrary";

        public CharacterEntry[] male = new CharacterEntry[LooksPerGender];
        public CharacterEntry[] female = new CharacterEntry[LooksPerGender];

        static CharacterLibrary _cached;
        public static CharacterLibrary Load() { if (_cached == null) _cached = Resources.Load<CharacterLibrary>(ResourceName); return _cached; }

        public CharacterEntry[] Group(Gender g) => g == Gender.Female ? female : male;   // Unset shows the male group

        public int Count(Gender g) { var a = Group(g); return a != null ? a.Length : 0; }

        /// <summary>The entry for a look index (clamped into range); null when the library has no entries.</summary>
        public CharacterEntry Get(Gender g, int index)
        {
            var a = Group(g); if (a == null || a.Length == 0) return null;
            return a[Wrap(index, a.Length)];
        }

        /// <summary>Wraps any index into 0..count-1 (9 + 1 -> 0, 0 - 1 -> 9).</summary>
        public static int Wrap(int index, int count) { if (count <= 0) return 0; int m = index % count; return m < 0 ? m + count : m; }
    }
}
