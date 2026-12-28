using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>PROMPT_80: how the player cars' own lenses look when lit. One place for all 33 cars. Colours multiply a grey map of each lens, so hue is exactly this.</summary>
    public static class LampLook
    {
        public static readonly Color Head = new Color(1.7f, 1.52f, 1.15f), Brake = new Color(2.6f, 0.04f, 0.02f), Tail = new Color(0.34f, 0.006f, 0.004f),
            Reverse = new Color(1.5f, 1.5f, 1.55f), Indicator = new Color(1.6f, 0.5f, 0f);
        /// <summary>Lens base colour while lit: darkened so daylight on a silver or red lens does not wash out or shift the lamp colour. Off = 1 (the original lens).</summary>
        public const float LitBase = 0.18f;
    }
}
