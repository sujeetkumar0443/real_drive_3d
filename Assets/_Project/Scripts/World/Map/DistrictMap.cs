using UnityEngine;

namespace RealDrive.World
{
    /// <summary>The kinds of city district (PROMPT_34). Suburb and Farm are the edge of the map.</summary>
    public enum District { Downtown = 0, Commercial, Residential, Industrial, Port, Suburb, Farm, Count }

    /// <summary>
    /// Deterministic "which district is this?" function for any ground point (x, z). Pure maths: it only reads the position, the river / coast
    /// geometry of <see cref="MapTerrain"/> and a value noise, so the layout generator, the landmarks, the tests and the stills all agree.
    /// <list type="bullet">
    /// <item>Downtown: the middle 340 m x 340 m. Commercial: the rest of the street grid out to 340 m (square distance).</item>
    /// <item>Port: a strip along both banks of the river (outside downtown and the grid) and the west coast strip.</item>
    /// <item>Industrial: the east (x &gt; 330 m, south of z = 160 m) and the whole south edge east of x = 180 m.</item>
    /// <item>Residential: the rest inside 590 m. Suburb: 590 m and beyond; Farm: the patches of the suburb ring where a low-frequency noise is high.</item>
    /// </list>
    /// </summary>
    public static class DistrictMap
    {
        public const float DowntownHalf = 170f, CommercialHalf = 340f, SuburbStart = 590f, PortBankMargin = 80f, CoastPortStart = -640f;

        public static District Of(float x, float z) => Of(new Vector2(x, z));

        public static District Of(Vector2 p)
        {
            if (WorldRules.Active != null) return WorldRules.Active.DistrictAt(p);
            float c = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
            if (c < DowntownHalf) return District.Downtown;

            // port: both river banks (not inside the grid) and the coast strip
            if (c > 250f)
            {
                float r = MapTerrain.RiverDistance(p, out float k, out _);
                if (k >= 0.3f && r < MapTerrain.RiverBankOuter * k + PortBankMargin) return District.Port;
                if (p.x < CoastPortStart && Mathf.Abs(p.y) < 560f) return District.Port;
            }
            if (c < CommercialHalf) return District.Commercial;

            if (c < SuburbStart)
            {
                if (p.x > 330f && p.y < 160f) return District.Industrial;
                if (p.y < -470f && p.x > 180f) return District.Industrial;
                return District.Residential;
            }
            // outer ring: the south-east stays industrial, the rest is suburb with farm patches
            if (p.y < -470f && p.x > 180f) return District.Industrial;
            if (p.x > 330f && p.y < 160f) return District.Industrial;
            float n = MapTerrain.Noise(p.x / 210f + 3.1f, p.y / 210f - 1.7f, 91);
            return n > 0.60f ? District.Farm : District.Suburb;
        }

        public static string Label(District d)
        {
            switch (d)
            {
                case District.Downtown: return "Downtown";
                case District.Commercial: return "Commercial";
                case District.Residential: return "Residential";
                case District.Industrial: return "Industrial";
                case District.Port: return "Port";
                case District.Suburb: return "Suburb";
                default: return "Farm";
            }
        }
    }
}
