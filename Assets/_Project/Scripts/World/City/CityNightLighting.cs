using UnityEngine;

namespace RealDrive.World
{
    /// <summary>PROMPT_56: the lamp light of World_MegaCity. One baked top-down map of all lamps (R = lamps on the ground, G = lamps on the raised road) is handed to the city shaders, which scale it with _RDNight; the lamp heads
    /// are one mesh of glow billboards. No real lights, one extra draw call, and only at night. Leaving the scene sets the light back to zero.</summary>
    [DefaultExecutionOrder(-60)]
    public sealed class CityNightLighting : MonoBehaviour
    {
        static readonly int MapId = Shader.PropertyToID("_RDLampMap"), RectId = Shader.PropertyToID("_RDLampRect"), ColourId = Shader.PropertyToID("_RDLampColour"), NightId = Shader.PropertyToID("_RDNight");

        [SerializeField] Texture2D lampMap;
        [SerializeField, Tooltip("World x/z of the corner of the map and its size in metres.")] Vector2 mapMin;
        [SerializeField] float mapSize = 2048f;
        [SerializeField] Color lampColour = new Color(1f, 0.80f, 0.52f);
        [SerializeField] float strength = 1.6f;
        [SerializeField] Renderer lampGlow;

        public Texture2D LampMap => lampMap;
        public Vector2 MapMin => mapMin;
        public float MapSize => mapSize;
        public Renderer LampGlow => lampGlow;

        public void Configure(Texture2D map, Vector2 min, float size, Renderer glow) { lampMap = map; mapMin = min; mapSize = size; lampGlow = glow; }

        void OnEnable() { Apply(); }
        void OnDisable() { Shader.SetGlobalVector(ColourId, Vector4.zero); }

        /// <summary>Hands the map to the shaders (also used by the editor stills).</summary>
        public void Apply()
        {
            if (lampMap == null) { Shader.SetGlobalVector(ColourId, Vector4.zero); return; }
            var c = lampColour.linear * strength;
            Shader.SetGlobalTexture(MapId, lampMap); Shader.SetGlobalVector(RectId, new Vector4(mapMin.x, mapMin.y, 1f / mapSize, 1f / mapSize)); Shader.SetGlobalVector(ColourId, new Vector4(c.r, c.g, c.b, 1f));
        }

        void LateUpdate() { RefreshGlow(); }
        public void RefreshGlow() { if (lampGlow == null) return; bool on = Shader.GetGlobalFloat(NightId) > 0.02f; if (lampGlow.enabled != on) lampGlow.enabled = on; }
    }
}
