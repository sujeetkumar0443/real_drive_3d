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
            "UI font: Barlow Condensed, The Barlow Project Authors, SIL Open Font License 1.1.",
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
            new Section("GAME", "Open City Taxi  -  version " + version),
            new Section("DESIGN AND CODE", StudioName),
            new Section("WALK MOTION", CmuLine + " The database was created with funding from NSF EIA-0196217."),
            new Section("CHARACTERS AND ART", "AI-generated and procedural assets (tool and terms to be confirmed before release)"),
            new Section("MALE CHARACTERS", "\"Characters Sam\" by Quaternius (quaternius.com), CC0 1.0. Converted and varied."),
            new Section("FEMALE CHARACTERS", "Source and licence not yet recorded (development builds only)."),
            new Section("TRAFFIC CARS", "Car models by Daniel Zhabotinsky, CC BY 4.0 (creativecommons.org/licenses/by/4.0), modified for mobile. Licence to be verified on Sketchfab before release."),
            new Section("CITY", CityLine),
            new Section("FONT", "Russo One by Jovanny Lemonad, SIL Open Font License 1.1\nBarlow Condensed by The Barlow Project Authors, SIL Open Font License 1.1"),
            new Section("COUNTRY FLAGS", "Flag images from flag-icons (github.com/lipis/flag-icons), MIT License.\nCopyright (c) 2013 Panayiotis Lipiridis. Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the \"Software\"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE."),
            new Section("ENGINE", "Made with Unity"),
            new Section("MUSIC AND SOUND", "Placeholder audio (to be replaced)\nInterface sounds: Kenney.nl (CC0)"),
        };
    }
}
