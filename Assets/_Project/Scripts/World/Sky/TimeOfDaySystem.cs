using RealDrive.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.World
{
    /// <summary>
    /// Runs the game clock and applies it: sun + moon lights, blended skybox, ambient gradient, fog and reflection
    /// intensity. Cheap by design: lights and the skybox material update every frame (a few property sets),
    /// ambient/fog/reflection update at a fixed interval, no allocations. Registered as ITimeOfDay while alive.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class TimeOfDaySystem : MonoBehaviour, ITimeOfDay
    {
        public const string SaveKey = "timeofday";

        [SerializeField] TimeOfDayProfile profile;
        [SerializeField] Light sun;
        [SerializeField] Light moon;
        [SerializeField] Material skyMaterial;
        [SerializeField, Tooltip("Unused (kept so existing scenes still load). Reflections use the blended skybox.")] Cubemap reflectionCube;
        [SerializeField, Tooltip("Real seconds between reflection/ambient re-bakes.")] float reflectionInterval = 4f;
        [SerializeField, Min(0.5f)] float dayLengthMinutes = 24f;
        [SerializeField, Range(0f, 24f)] float startHours = 9f;
        [SerializeField, Tooltip("Seconds (real time) between ambient/fog/reflection updates.")] float environmentInterval = 0.2f;
        [SerializeField, Tooltip("Seconds between autosaves.")] float saveInterval = 30f;

        static readonly int WeightsId = Shader.PropertyToID("_Weights");
        static readonly int RotationsId = Shader.PropertyToID("_Rotations");
        static readonly int ExposureId = Shader.PropertyToID("_Exposure");

        TimeOfDayClock _clock;
        SkyEnvironment _env;
        Material _skyInstance;
        ISaveService _save;
        float _nextEnvUpdate, _nextSave, _nextReflection;
        bool _registered;
        Vector4 _weights, _rotations;

        public TimeOfDayProfile Profile => profile;
        public SkyEnvironment Environment => _env;
        public TimeOfDayClock Clock => _clock;

        public float Hours => _clock.Hours;
        public bool Paused => _clock.Paused;
        public float SpeedMultiplier => _clock.SpeedMultiplier;
        public float Daylight01 => _env.Daylight01;
        public float Darkness01 => _env.Darkness01;
        public float SunElevationDeg => _env.SunElevationDeg;

        public void Configure(TimeOfDayProfile p, Light sunLight, Light moonLight, Material sky, Cubemap reflection)
        {
            profile = p; sun = sunLight; moon = moonLight; skyMaterial = sky; reflectionCube = reflection;
        }

        void Awake()
        {
            if (profile == null) { Debug.LogError("[TimeOfDay] No profile assigned.", this); enabled = false; return; }
            _clock = new TimeOfDayClock(startHours, dayLengthMinutes);

            var gs = GameServices.Instance;
            if (gs != null)
            {
                gs.TryGet(out _save);
                if (_save != null && _save.TryLoad<TimeOfDaySaveData>(SaveKey, out var data)) _clock.Restore(data);
                // A scene reload may leave the previous (destroyed) instance registered: replace it.
                if (gs.TryGet<ITimeOfDay>(out var old)) gs.Unregister(old);
                gs.Register<ITimeOfDay>(this);
                _registered = true;
            }

            if (skyMaterial != null)
            {
                _skyInstance = new Material(skyMaterial) { name = skyMaterial.name + " (runtime)" };
                RenderSettings.skybox = _skyInstance;
            }
            RenderSettings.sun = sun;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // Reflections come from the live sky: Unity bakes the blended skybox into a small prefiltered cube
            // (128 px) when DynamicGI.UpdateEnvironment() is called, which we do rarely (see reflectionInterval).
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.defaultReflectionResolution = 128;
            _nextSave = Time.unscaledTime + saveInterval;
            Apply(true);
        }

        void OnDestroy()
        {
            SaveNow();
            if (_registered && GameServices.Instance != null) GameServices.Instance.Unregister<ITimeOfDay>(this);
            if (_skyInstance != null) Destroy(_skyInstance);
        }

        void OnApplicationPause(bool paused) { if (paused) SaveNow(); }

        void Update()
        {
            _clock.Advance(Time.deltaTime);
            Apply(false);
            if (_save != null && Time.unscaledTime >= _nextSave) { _nextSave = Time.unscaledTime + saveInterval; SaveNow(); }
        }

        void SaveNow()
        {
            if (_save != null && _clock != null) _save.Save(SaveKey, _clock.ToSave());
        }

        void Apply(bool forceEnvironment)
        {
            _env = TimeOfDayMath.Evaluate(profile, _clock.Hours);
            ref readonly SkyEnvironment e = ref _env;

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.LookRotation(-e.ToSun);
                sun.color = e.SunColor;
                sun.intensity = e.SunIntensity;
                sun.enabled = e.SunIntensity > 0.002f;
            }
            if (moon != null)
            {
                moon.transform.rotation = Quaternion.LookRotation(-e.ToMoon);
                moon.color = e.MoonColor;
                moon.intensity = e.MoonIntensity;
                moon.enabled = e.MoonIntensity > 0.002f;
            }

            if (_skyInstance != null)
            {
                _weights.Set(e.DayWeight, e.SunsetWeight, e.NightWeight, 0f);
                float dayYaw = TimeOfDayMath.SkyYawDeg(e.SunAzimuthDeg, profile.dayBody);
                float sunsetYaw = TimeOfDayMath.SkyYawDeg(e.SunAzimuthDeg, profile.sunsetBody);
                float nightYaw = TimeOfDayMath.SkyYawDeg(e.SunAzimuthDeg + 180f, profile.nightBody);
                // x,y = day cos,sin; z,w = sunset cos,sin; night rotation is sent in _NightRotation below.
                _rotations.Set(Mathf.Cos(dayYaw * Mathf.Deg2Rad), Mathf.Sin(dayYaw * Mathf.Deg2Rad),
                               Mathf.Cos(sunsetYaw * Mathf.Deg2Rad), Mathf.Sin(sunsetYaw * Mathf.Deg2Rad));
                _skyInstance.SetVector(WeightsId, _weights);
                _skyInstance.SetVector(RotationsId, _rotations);
                _skyInstance.SetVector(NightRotationId, new Vector4(Mathf.Cos(nightYaw * Mathf.Deg2Rad), Mathf.Sin(nightYaw * Mathf.Deg2Rad), 0f, 0f));
                _skyInstance.SetFloat(ExposureId, e.Exposure); _skyInstance.SetVector(NightTintId, profile.nightSkyTint);   // a vector: a plain factor, no colour space change
            }

            if (forceEnvironment || Time.unscaledTime >= _nextEnvUpdate)
            {
                _nextEnvUpdate = Time.unscaledTime + environmentInterval;
                RenderSettings.ambientSkyColor = e.AmbientSky;
                RenderSettings.ambientEquatorColor = e.AmbientEquator;
                RenderSettings.ambientGroundColor = e.AmbientGround;
                RenderSettings.fogColor = e.FogColor;
                RenderSettings.fogDensity = e.FogDensity;
                RenderSettings.reflectionIntensity = Mathf.Clamp01(e.Reflection);
            }

            if (forceEnvironment || Time.unscaledTime >= _nextReflection)
            {
                _nextReflection = Time.unscaledTime + reflectionInterval;
                DynamicGI.UpdateEnvironment();
            }
        }

        static readonly int NightTintId = Shader.PropertyToID("_NightTint");
        static readonly int NightRotationId = Shader.PropertyToID("_NightRotation");

        // ---- ITimeOfDay ----
        public void SetHours(float hours) { _clock.SetHours(hours); Apply(true); }
        public void SetPaused(bool paused) => _clock.Paused = paused;
        public void CycleSpeed() => _clock.CycleSpeed();
        public void StepSpeed(int direction) => _clock.StepSpeed(direction);

        public void Jump(TimeOfDayPreset preset)
        {
            switch (preset)
            {
                case TimeOfDayPreset.Dawn: SetHours(6f); break;
                case TimeOfDayPreset.Noon: SetHours(12f); break;
                case TimeOfDayPreset.Sunset: SetHours(18f); break;
                default: SetHours(0f); break;
            }
        }
    }
}
