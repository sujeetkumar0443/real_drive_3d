using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>Ordered list of all levels (asset in Resources so the menu and the world scene find it).</summary>
    [CreateAssetMenu(fileName = "LevelCatalog", menuName = "Real Drive/Level Catalog")]
    public sealed class LevelCatalog : ScriptableObject
    {
        public const string ResourceName = "LevelCatalog";
        public LevelDefinition[] levels = new LevelDefinition[0];

        public static LevelCatalog Load() => Resources.Load<LevelCatalog>(RealDrive.Core.SceneNames.WorldAsset(ResourceName));

        public LevelDefinition Find(string id) { foreach (var l in levels) if (l != null && l.levelId == id) return l; return null; }
        public int IndexOf(LevelDefinition def) { for (int i = 0; i < levels.Length; i++) if (levels[i] == def) return i; return -1; }
        public LevelDefinition NextAfter(LevelDefinition def) { int i = IndexOf(def); return i >= 0 && i + 1 < levels.Length ? levels[i + 1] : null; }
    }
}
