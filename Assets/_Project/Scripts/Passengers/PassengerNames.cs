namespace RealDrive.Passengers
{
    /// <summary>Who waits at a pickup: the same level and trip always give the same person (slot 0-9 = male look, 10-19 = female look), different levels give different people.</summary>
    public static class PassengerNames
    {
        public const int Slots = 20;
        // Plain first names only (no famous people).
        public static readonly string[] Male = { "Tom", "Ben", "Carlos", "Daniel", "Ethan", "Frank", "Hugo", "Ivan", "Jack", "Leo" };
        public static readonly string[] Female = { "Anna", "Bella", "Clara", "Diana", "Elena", "Fiona", "Grace", "Hana", "Irene", "Julia" };

        public static int Slot(int levelNumber, int tripIndex) { int s = (levelNumber * 7 + tripIndex * 11) % Slots; return s < 0 ? s + Slots : s; }
        public static bool IsFemale(int slot) => slot >= 10;
        public static int LookIndex(int slot) => slot % 10;
        public static string Name(int slot) => IsFemale(slot) ? Female[slot % 10] : Male[slot % 10];
        /// <summary>Resources path of the prefab of a slot: Passengers/Pax_M01 ... Pax_F10.</summary>
        public static string PrefabName(int slot) => (IsFemale(slot) ? "Pax_F" : "Pax_M") + (slot % 10 + 1).ToString("00");
    }
}
