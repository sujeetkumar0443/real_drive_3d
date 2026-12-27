using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// Night lighting of the street: sets the global shader value _RDNight (window / lamp-head emission) from the time of day and
    /// keeps a small pool of real downward spot lights on the lamps nearest to the camera. A light fades out before its slot moves to another lamp (no popping);
    /// lamps far away only glow (emissive lens, glow billboard and light pool).
    /// </summary>
    public sealed class StreetLightingController : MonoBehaviour
    {
        static readonly int NightId = Shader.PropertyToID("_RDNight");

        [SerializeField] TimeOfDaySystem timeOfDay;
        [SerializeField] MapRoot map;
        [SerializeField, Range(0, 12)] int maxRealLights = 6;
        [SerializeField] float range = 22f;
        [SerializeField] float intensity = 30f;
        [SerializeField] Color lightColour = new Color(1f, 0.82f, 0.55f);
        [SerializeField, Range(0f, 1f)] float onAbove = 0.3f;
        [SerializeField, Tooltip("Optional; defaults to Camera.main.")] Transform observer;

        Light[] _pool;
        public const float FadeBand = 10f, SpotAngle = 150f, InnerSpotAngle = 90f;
        float _night;
        readonly float[] _bestDist = new float[16];
        readonly int[] _bestIdx = new int[16];

        public float Night01 => _night;
        public int ActiveRealLights { get; private set; }

        public void Configure(TimeOfDaySystem tod, MapRoot root, int maxLights, float lightRange) { timeOfDay = tod; map = root; maxRealLights = maxLights; range = lightRange; }

        void Awake()
        {
            if (timeOfDay == null) timeOfDay = FindAnyObjectByType<TimeOfDaySystem>();
            if (map == null) map = FindAnyObjectByType<MapRoot>();
            _pool = new Light[Mathf.Clamp(maxRealLights, 0, _bestDist.Length - 1)];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject("StreetLight_" + i) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = SpotAngle; l.innerSpotAngle = InnerSpotAngle; go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); l.shadows = LightShadows.None; l.range = range; l.color = lightColour; l.intensity = 0f;
                l.renderMode = LightRenderMode.ForcePixel;
                l.enabled = false;
                _pool[i] = l;
            }
            Shader.SetGlobalFloat(NightId, 0f);
        }

        void OnDestroy() { Shader.SetGlobalFloat(NightId, 0f); }

        void Update() { Tick(Time.deltaTime, false); }

        /// <summary>Public so the editor screenshot tool can drive it without play mode.</summary>
        public void Tick(float dt, bool snap)
        {
            float target = timeOfDay != null ? timeOfDay.Darkness01 : 0f;
            _night = snap ? target : Mathf.MoveTowards(_night, target, dt * 1.5f);
            Shader.SetGlobalFloat(NightId, _night);
            if (_pool == null || map == null) return;
            bool on = _night > onAbove;
            if (!on)
            {
                if (ActiveRealLights > 0) { foreach (var l in _pool) if (l != null) l.enabled = false; ActiveRealLights = 0; }
                return;
            }
            Vector3 p;
            if (observer != null) p = observer.position;
            else { var cam = Camera.main; p = cam != null ? cam.transform.position : Vector3.zero; }
            AssignNearest(p);
        }

        /// <summary>Weight of a lit lamp: 1, falling to 0 as its distance reaches the distance of the nearest lamp without a light.</summary>
        public static float FadeWeight(float distance, float firstUnlitDistance) => Mathf.SmoothStep(0f, 1f, (firstUnlitDistance - distance) / FadeBand);

        void AssignNearest(Vector3 p)
        {
            int n = _pool.Length;
            if (n == 0) return;
            var lamps = map.LampHeads;
            for (int i = 0; i <= n; i++) { _bestDist[i] = float.MaxValue; _bestIdx[i] = -1; }
            for (int i = 0; i < lamps.Length; i++)
            {
                float dx = lamps[i].x - p.x, dz = lamps[i].z - p.z;
                float d = dx * dx + dz * dz;
                if (d >= _bestDist[n]) continue;
                int k = n;
                while (k > 0 && _bestDist[k - 1] > d) { _bestDist[k] = _bestDist[k - 1]; _bestIdx[k] = _bestIdx[k - 1]; k--; }
                _bestDist[k] = d; _bestIdx[k] = i;
            }
            float strength = intensity * Mathf.InverseLerp(onAbove, 1f, _night);
            float unlit = _bestIdx[n] < 0 ? float.MaxValue : Mathf.Sqrt(_bestDist[n]);
            int active = 0;
            for (int i = 0; i < n; i++)
            {
                var l = _pool[i];
                if (_bestIdx[i] < 0) { l.enabled = false; continue; }
                l.transform.position = lamps[_bestIdx[i]];
                l.intensity = strength * FadeWeight(Mathf.Sqrt(_bestDist[i]), unlit);
                l.enabled = true; active++;
            }
            ActiveRealLights = active;
        }
    }
}
