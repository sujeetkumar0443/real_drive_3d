using System;

namespace RealDrive.Core
{
    /// <summary>
    /// PROMPT_62: what a player gets who skips the name or the gender. The name is two friendly words and 3 or 4 digits, at most <see cref="ProfileService.MaxNameLength"/> characters, never the name of another driver on this phone.
    /// Only the words below are used: no real names, no brands or car models, nothing offensive. The default country is <see cref="CountryData.DefaultCode"/>.
    /// </summary>
    public static class DriverDefaults
    {
        public static readonly string[] FirstWords = { "FAST", "COOL", "BOLD", "CALM", "KIND", "BRAVE", "HAPPY", "LUCKY", "QUICK", "JOLLY", "FRESH", "GREAT" };
        public static readonly string[] SecondWords = { "RIDER", "RACER", "PILOT", "STAR", "MOON", "WOLF", "BEAR", "LION" };
        static readonly string[] AvoidedNumbers = { "69", "88", "420", "666", "911" };   // digits with a second meaning
        static readonly Random Shared = new Random();

        public static string RandomName(ProfileService profiles, Random random = null)
        {
            var r = random ?? Shared;
            while (true)   // at most 3 drivers can be in the way of about 100,000 names
            {
                string words = FirstWords[r.Next(FirstWords.Length)] + SecondWords[r.Next(SecondWords.Length)];
                int room = ProfileService.MaxNameLength - words.Length; if (room < 3) continue;
                string digits = (room >= 4 && r.Next(2) == 0 ? r.Next(1000, 10000) : r.Next(100, 1000)).ToString();
                if (Array.Exists(AvoidedNumbers, digits.Contains)) continue;
                string name = words + digits;
                if (profiles == null || !profiles.IsNameUsed(name)) return name;
            }
        }

        public static Gender RandomGender(Random random = null) => (random ?? Shared).Next(2) == 0 ? Gender.Male : Gender.Female;
    }
}