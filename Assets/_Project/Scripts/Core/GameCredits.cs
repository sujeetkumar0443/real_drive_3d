namespace RealDrive.Core
{
    /// <summary>The credit lines the game shows (and the store listing repeats). Keep in step with Documentation/AssetCredits.md.</summary>
    public static class GameCredits
    {
        public const string CmuLine = "Walk and run animations: CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu), subjects 07 and 09. Free for commercial use.";

        /// <summary>PROMPT_55: the owner's purchased city pack.</summary>
        public const string CityLine = "Mega Open World City Pack by Enviable Game Studios, Unity Asset Store (Standard Unity Asset Store EULA).";

        public static readonly string[] Lines =
        {
            CmuLine,
            "Characters (male): Quaternius, CC0.",
            CityLine,
            "UI font: Russo One, Jovanny Lemonad, SIL Open Font License 1.1.",
        };

        public static string Text => string.Join("\n", Lines);

        /// <summary>Filled in by the owner; do not invent a name.</summary>
        public const string StudioName = "[Studio name goes here]";

        /// <summary>One block of the Credits screen.</summary>
        public readonly struct Section
        {
            public readonly string heading, body;
            public Section(string heading, string body) { this.heading = heading; this.body = body; }
        }

        /// <summary>The Credits screen, top to bottom. Every third-party item of AssetCredits.md appears here.</summary>
        public static Section[] Sections(string version) => new[]
        {
            new Section("GAME", "Real Drive 3D  -  version " + version),
            new Section("DESIGN AND CODE", StudioName),
            new Section("WALK MOTION", CmuLine + " The database was created with funding from NSF EIA-0196217."),
            new Section("CHARACTERS AND ART", "AI-generated and procedural assets (tool and terms to be confirmed before release)"),
            new Section("MALE CHARACTERS", "\"Characters Sam\" by Quaternius (quaternius.com), CC0 1.0. Converted and varied."),
            new Section("FEMALE CHARACTERS", "Source and licence not yet recorded (development builds only)."),
            new Section("TRAFFIC CARS", "Car models by Daniel Zhabotinsky, CC BY 4.0 (creativecommons.org/licenses/by/4.0), modified for mobile. Licence to be verified on Sketchfab before release."),
            new Section("CITY", CityLine),
            new Section("FONT", "Russo One by Jovanny Lemonad, SIL Open Font License 1.1"),
            new Section("COUNTRY FLAGS", "Noto Color Emoji flags by Google: images Apache License 2.0, font SIL Open Font License 1.1"),
            new Section("ENGINE", "Made with Unity"),
            new Section("MUSIC AND SOUND", "Placeholder audio (to be replaced)\nInterface sounds: Kenney.nl (CC0)"),
        };
    }
}
