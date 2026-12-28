using System;
using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>A set of emissive renderers (material swap, no per-object instances) and optional real lights.</summary>
    [Serializable]
    public class LightGroup
    {
        public Renderer[] renderers;
        public Material onMaterial;
        public Material dimMaterial;
        public Material offMaterial;
        public Light[] lights;

        [Tooltip("Drive the renderers' _EmissionColor through a property block instead of swapping materials (model lens atlases).")]
        public bool emissive;
        public Color emissionOn = Color.white, emissionDim = Color.black, emissionOff = Color.black;
        [Tooltip("Also tint the lens (_BaseColor) like CrashDrive's CarLights: red tail lens, warm headlight lens.")]
        public bool tintBase;
        public Color baseOn = Color.white, baseDim = Color.white, baseOff = Color.white;
        [Tooltip("Show the renderers only while the group is on (lamps that have no 'off' look).")]
        public bool toggleRenderers;

        [Tooltip("Zero or more: darken the lens base to this grey while lit, keeping its alpha (own lenses, PROMPT_80).")]
        public float litBase = -1f;

        [NonSerialized] int _last = -1;
        [NonSerialized] System.Collections.Generic.List<Material> _inst;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void MakeInstances()
        {
            _inst = new System.Collections.Generic.List<Material>();
            if (renderers == null) return;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var shared = r.sharedMaterials; var copy = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++) { if (shared[i] == null) continue; copy[i] = new Material(shared[i]) { name = shared[i].name + " (lamp)" }; copy[i].EnableKeyword("_EMISSION"); _inst.Add(copy[i]); }
                r.sharedMaterials = copy;
            }
        }

        /// <summary>level: 0 off, 1 dim (if a dim material exists), 2 on.</summary>
        public void Set(int level)
        {
            if (level == _last) return;
            _last = level;
            if (emissive)
            {
                // material copies (made once) instead of property blocks: property blocks take a renderer out of the SRP batcher
                if (_inst == null) MakeInstances();
                var c = level >= 2 ? emissionOn : (level == 1 ? emissionDim : emissionOff);
                for (int i = 0; i < _inst.Count; i++)
                {
                    var m = _inst[i]; if (m == null) continue;
                    m.SetColor(EmissionId, c);
                    if (tintBase) m.SetColor(BaseColorId, level >= 2 ? baseOn : (level == 1 ? baseDim : baseOff));
                    else if (litBase >= 0f) { float g = level > 0 ? litBase : 1f; m.SetColor(BaseColorId, new Color(g, g, g, m.GetColor(BaseColorId).a)); }
                }
            }
            else if (toggleRenderers)
            {
                if (renderers != null) foreach (var r in renderers) if (r != null) r.enabled = level >= 2;
            }
            else
            {
                Material m = level >= 2 ? onMaterial : (level == 1 && dimMaterial != null ? dimMaterial : offMaterial);
                if (renderers != null && m != null)
                    foreach (var r in renderers) if (r != null && r.sharedMaterial != m) r.sharedMaterial = m;
            }
            if (lights != null)
                foreach (var l in lights) if (l != null) l.enabled = level >= 2;
        }
    }

    /// <summary>Pure decisions for the light groups (unit-tested).</summary>
    public static class VehicleLightLogic
    {
        public static bool BrakeLightsOn(in VehicleTelemetry t)
            => t.Brake > 0.05f || t.Handbrake > 0.1f || (t.BrakeInput > 0.05f && t.Gear != -1);

        public static bool ReverseLightsOn(in VehicleTelemetry t) => t.Gear == -1;

        public static bool BlinkOn(float time, float hz) => Mathf.FloorToInt(time * hz * 2f) % 2 == 0;
    }

    /// <summary>Headlights, brake lights, reverse lights and indicators driven by the controller state.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleLights : MonoBehaviour
    {
        [SerializeField] LightGroup headlights = new LightGroup();
        [SerializeField] LightGroup brakeLights = new LightGroup();
        [SerializeField] LightGroup reverseLights = new LightGroup();
        [SerializeField] LightGroup leftIndicators = new LightGroup();
        [SerializeField] LightGroup rightIndicators = new LightGroup();
        /// <summary>Indicator flash rate shared with the HUD pads: 1 Hz = 0.5 s on, 0.5 s off.</summary>
        public const float IndicatorHz = CarLampLogic.IndicatorHz;

        [SerializeField, Tooltip("The model's own lenses light up (PROMPT_79): no lamp patches from the catalog.")] bool ownLenses;
        public bool OwnLenses => ownLenses;
        public LightGroup ReverseLights => reverseLights;
        public LightGroup LeftIndicators => leftIndicators;
        public LightGroup RightIndicators => rightIndicators;
        public void UseOwnLenses() => ownLenses = true;

        VehicleController _car;
        CarLightLayout _layout;

        /// <summary>The car's lamp layout from the catalog (null = only the model's own lens meshes).</summary>
        public CarLightLayout Layout => _layout;

        public LightGroup Headlights => headlights;
        public LightGroup BrakeLights => brakeLights;

        public void Configure(LightGroup head, LightGroup brake, LightGroup reverse, LightGroup left, LightGroup right)
        {
            headlights = head; brakeLights = brake; reverseLights = reverse; leftIndicators = left; rightIndicators = right;
        }

        /// <summary>The shared colours of LampLook on this car's own lenses.</summary>
        public void ApplyLook()
        {
            void Set(LightGroup g, Color on, Color dim) { g.emissionOn = on; g.emissionDim = dim; g.litBase = LampLook.LitBase; }
            Set(headlights, LampLook.Head, Color.black); Set(brakeLights, LampLook.Brake, LampLook.Tail); Set(reverseLights, LampLook.Reverse, Color.black);
            Set(leftIndicators, LampLook.Indicator, Color.black); Set(rightIndicators, LampLook.Indicator, Color.black);
        }

        void Awake() => _car = GetComponent<VehicleController>();

        void Start()
        {
            if (ownLenses) { ApplyLook(); return; }   // the model's own lenses; _layout stays null
            // the prefabs carry the older pinkish values
            brakeLights.emissionOn = CarLampLogic.LensBrake; brakeLights.emissionDim = CarLampLogic.LensTail;
            var info = GetComponent<PlayerCarInfo>();
            if (info != null) _layout = CarLightCatalog.Find(info.modelId);
        }

        void Update()
        {
            var t = _car.Telemetry;
            headlights.Set(_car.HeadlightsOn ? 2 : 0);

            // Telemetry.Brake is already the real service-brake demand (reverse logic applied).
            brakeLights.Set(VehicleLightLogic.BrakeLightsOn(t) ? 2 : (_car.HeadlightsOn ? 1 : 0));
            // with a layout the reverse lamps are drawn by the lamp batcher; the old placeholder quads stay hidden
            reverseLights.Set(_layout == null && VehicleLightLogic.ReverseLightsOn(t) ? 2 : 0);

            bool blink = VehicleLightLogic.BlinkOn(Time.time, IndicatorHz);
            leftIndicators.Set((_car.Hazards || _car.LeftIndicator) && blink ? 2 : 0);
            rightIndicators.Set((_car.Hazards || _car.RightIndicator) && blink ? 2 : 0);

            if (_layout == null) return;
            var state = CarLampLogic.Make(_car.HeadlightsOn, false, VehicleLightLogic.BrakeLightsOn(t), VehicleLightLogic.ReverseLightsOn(t),
                _car.LeftIndicator, _car.RightIndicator, _car.Hazards, blink);
            CarLampBatcher.Instance.Add(_layout, transform.localToWorldMatrix, state);
        }
    }
}
