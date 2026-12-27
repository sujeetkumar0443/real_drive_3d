using RealDrive.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// Visual vehicle effects: skid marks, tyre smoke and collision sparks/dust.
    /// Everything is created once in Awake (pooled mesh chunks, 4 smoke emitters, 2 burst emitters); at runtime
    /// nothing is instantiated or destroyed and Update allocates nothing.
    /// Surface tinting: no surface information exists yet, so a single default smoke colour is used.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleEffects : MonoBehaviour
    {
        [SerializeField] Material skidMaterial;
        [SerializeField] Material particleMaterial;
        [SerializeField] SkidMarkSystem.Settings skidSettings = SkidMarkSystem.Settings.Default;
        [SerializeField] Color skidTint = new Color(0.02f, 0.02f, 0.02f, 0.85f);
        [SerializeField, Tooltip("Slip (0..1+) above which a wheel leaves skid marks.")] float skidSlipThreshold = 0.45f;
        [SerializeField, Tooltip("Slip above which a wheel emits tyre smoke.")] float smokeSlipThreshold = 0.4f;
        [SerializeField] float minSpeedKmh = 3f;
        [SerializeField] float maxSmokeRate = 28f;

        VehicleController _car;
        Rigidbody _rb;
        VehicleImpactSensor _sensor;
        SkidMarkSystem _skids;
        Transform _poolRoot;
        ParticleSystem[] _smoke;
        ParticleSystem.EmissionModule[] _smokeEmission;
        float[] _smokeRate;
        ParticleSystem _sparks, _dust;

        public SkidMarkSystem Skids => _skids;

        public void Configure(Material skid, Material particle)
        {
            skidMaterial = skid; particleMaterial = particle;
        }

        void Awake()
        {
            _car = GetComponent<VehicleController>();
            _rb = GetComponent<Rigidbody>();
            _sensor = GetComponent<VehicleImpactSensor>();

            _poolRoot = new GameObject("SkidMarkPool").transform; // scene root: trails stay where they were drawn
            var pool = new PoolService(_poolRoot);
            var template = SkidMarkSystem.CreateTemplate(skidMaterial, _poolRoot);
            _skids = new SkidMarkSystem(pool, template, 4, skidSettings, skidTint);

            var effectsRoot = new GameObject("Effects").transform;
            effectsRoot.SetParent(transform, false);
            _smoke = new ParticleSystem[4];
            _smokeEmission = new ParticleSystem.EmissionModule[4];
            _smokeRate = new float[4];
            for (int i = 0; i < 4; i++)
            {
                _smoke[i] = CreateSmoke(effectsRoot, i);
                _smokeEmission[i] = _smoke[i].emission;
            }
            _sparks = CreateSparks(effectsRoot);
            _dust = CreateDust(effectsRoot);

            if (_sensor != null) _sensor.Impact += OnImpact;
        }

        void OnDestroy()
        {
            if (_sensor != null) _sensor.Impact -= OnImpact;
            _skids?.Dispose();
            if (_poolRoot != null) Destroy(_poolRoot.gameObject);
        }

        void Update()
        {
            float now = Time.time;
            var wheels = _car.Wheels;
            float speedKmh = _car.Telemetry.SpeedKmh;
            Vector3 vel = _rb.linearVelocity;
            Vector3 dir = vel.sqrMagnitude > 0.25f ? vel.normalized : transform.forward;

            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                float slip = Mathf.Max(Mathf.Abs(w.forwardSlip), Mathf.Abs(w.sidewaysSlip));
                bool moving = w.grounded && speedKmh > minSpeedKmh;

                if (moving && slip > skidSlipThreshold)
                {
                    float intensity = Mathf.Clamp01((slip - skidSlipThreshold) / (1f - skidSlipThreshold) * 0.8f + 0.2f);
                    _skids.AddPoint(i, w.contactPoint, w.contactNormal, dir, intensity, now);
                }
                else _skids.EndTrail(i, now);

                float rate = 0f;
                if (moving && slip > smokeSlipThreshold)
                    rate = Mathf.Clamp01((slip - smokeSlipThreshold) / (1f - smokeSlipThreshold)) * maxSmokeRate + 4f;
                if (Mathf.Abs(rate - _smokeRate[i]) > 0.5f)
                {
                    _smokeRate[i] = rate;
                    _smokeEmission[i].rateOverTime = rate;
                }
                if (rate > 0f) _smoke[i].transform.position = w.contactPoint + w.contactNormal * 0.08f;
            }
            _skids.Tick(now);
        }

        void OnImpact(ImpactInfo info)
        {
            var rot = Quaternion.LookRotation(info.Normal);
            if (info.Strength01 > 0.1f)
            {
                _sparks.transform.SetPositionAndRotation(info.Point, rot);
                _sparks.Emit(Mathf.RoundToInt(Mathf.Lerp(4f, 28f, info.Strength01)));
            }
            _dust.transform.SetPositionAndRotation(info.Point, rot);
            _dust.Emit(Mathf.RoundToInt(Mathf.Lerp(2f, 10f, info.Strength01)));
        }

        // ---- particle systems (created once; settings kept small for mobile) ----

        ParticleSystem CreateBase(Transform parent, string name, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = particleMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        ParticleSystem CreateSmoke(Transform parent, int index)
        {
            var ps = CreateBase(parent, "TyreSmoke_" + index, 40);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startColor = new Color(0.86f, 0.86f, 0.86f, 0.4f);   // default (asphalt-grey) tint
            main.gravityModifier = -0.05f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.1f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
            ps.Play();
            return ps;
        }

        ParticleSystem CreateSparks(Transform parent)
        {
            var ps = CreateBase(parent, "CollisionSparks", 64);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = new Color(1f, 0.8f, 0.3f, 1f);
            main.gravityModifier = 1.2f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.05f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1.5f;
            ps.Play();
            return ps;
        }

        ParticleSystem CreateDust(Transform parent)
        {
            var ps = CreateBase(parent, "CollisionDust", 48);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startColor = new Color(0.62f, 0.57f, 0.5f, 0.45f);
            main.gravityModifier = -0.02f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.2f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            ps.Play();
            return ps;
        }
    }
}
