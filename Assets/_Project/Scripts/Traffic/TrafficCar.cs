using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>
    /// One pooled traffic car: kinematic body (no WheelCollider) that follows lanes. Holds its own state; TrafficManager steps it.
    /// When the player (or anything else with a Rigidbody) touches it, it brakes, gets a short push and recovers.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TrafficCar : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public TrafficCarModel model;
        public Rigidbody body;

        // lane state
        public int lane = -1, nextLane = -1;
        public float s, v, lateral, curOffset, yaw, speedFactor = 1f, headway = 1.4f;
        public int reservedJunction = -1;
        public float waitTime;                 // time spent standing at the current stop line
        public TrafficCar blocker;             // diagnostics: the car it is standing behind
        public StopReason rootStop;            // diagnostics: what the car at the head of the queue is waiting for
        public float stuckTime, accumDt, lastAccel;
        public bool active, braking, headlightsOn;
        // PROMPT_58: the sphere cast ahead is renewed every second step; between two casts its gap is counted down
        [System.NonSerialized] public int castWait; [System.NonSerialized] public float castGap = 1e9f, playerDistance2; [System.NonSerialized] public bool castPlayer; [System.NonSerialized] public TrafficCar castLead;
        /// <summary>The manager wants this car away: it fades out and is removed when it is gone.</summary>
        [System.NonSerialized] public bool leaving;
        /// <summary>0 = not there, 1 = solid. Dithered in the far meshes (RealDrive/PlaceholderLit).</summary>
        public float Fade { get; private set; } = 1f;
        uint _gone;
        /// <summary>Where the car stands in the simulation (written by the manager), so that nobody has to ask the engine for the transform several times per step.</summary>
        [System.NonSerialized] public Vector3 at;

        public void StartFade(bool solid) { Fade = solid ? 1f : 0f; WriteFade(); }

        /// <summary>One frame of fading towards solid or gone. Out of the picture it needs no time.</summary>
        public void StepFade(float dt, bool visible, bool wanted)
        {
            float to = wanted && !leaving ? 1f : 0f; if (Fade == to) return;
            Fade = visible ? Mathf.MoveTowards(Fade, to, dt / TrafficViewRules.FadeSeconds) : to; WriteFade();
        }

        void WriteFade()
        {
            uint gone = (uint)Mathf.RoundToInt((1f - Fade) * 255f); if (gone == _gone || model == null) return; _gone = gone;
            if (model.lod1 is MeshRenderer a) a.SetShaderUserValue(gone); if (model.lod2 is MeshRenderer b) b.SetShaderUserValue(gone);
        }
        public int brakeLevel = -1;       // -1 unset, 0 off, 1 dim (night tail lights), 2 braking
        bool _detailOn = true;
        public float lastYawRate;
        public int turnSignal;            // -1 left indicator, 0 none, +1 right (set by the manager)
        CarLightLayout _layout; bool _layoutLooked;
        public CarLightLayout Layout
        {
            get
            {
                if (!_layoutLooked && model != null) { _layoutLooked = true; _layout = CarLightCatalog.Find(model.modelId); }
                return _layout;
            }
        }
        public float spawnTime;               // manager clock when it was spawned
        public StopReason stop;               // diagnostics: why it is standing
        public float frontOffset = 2.2f, sideCentre;   // origin -> front bumper (m), lateral centre of the box
        // collision response
        public float hitTimer;
        public Vector3 pushVelocity, pushOffset;
        public Vector3 lastPosition; public Vector3 forward = Vector3.forward;
        MaterialPropertyBlock _mpb;
        float _spin;
        float _steer;

        public int PoolIndex = -1;             // index of this car's model in the manager pool (key of the parked-car meshes)
        public int PaintIndex => _paintIndex;
        public Mesh Lod2Mesh { get; private set; }
        public Matrix4x4 Lod2Local { get; private set; } = Matrix4x4.identity;
        public int FullDraws => model != null && model.lod0Renderers != null && model.lod0Renderers.Length > 0 ? model.lod0Renderers.Length : 15;

        public float HalfLength => model != null ? model.length * 0.5f : 2.2f;
        public float Height => model != null ? model.height : 1.4f;
        public float Speed => v;

        void Awake() { Init(); }

        /// <summary>Idempotent; called by the manager because pooled cars start inactive (Awake has not run yet).</summary>
        public void Init()
        {
            if (_mpb != null) return;
            if (body == null) body = GetComponent<Rigidbody>();
            var box = GetComponent<BoxCollider>();
            if (box != null) { frontOffset = box.center.z + box.size.z * 0.5f; sideCentre = box.center.x; }
            body.isKinematic = true; body.interpolation = RigidbodyInterpolation.Interpolate; body.useGravity = false;
            _mpb = new MaterialPropertyBlock();
            MakeMaterialInstances();
        }

        // PROMPT_35: property blocks make a renderer leave the SRP batcher (one extra SetPass each). The paint and the two lamp renderers of the full model therefore get their own
        // material instances once (colour / emission are set on those), so a LOD0 car stays batchable.
        Material[] _paintMats, _headMats, _brakeMats;
        Material[] Instances(Renderer r)
        {
            if (r == null) return null;
            var shared = r.sharedMaterials; var inst = new Material[shared.Length];
            for (int i = 0; i < shared.Length; i++) { inst[i] = shared[i] != null ? new Material(shared[i]) { name = shared[i].name + " (traffic)" } : null; }
            r.sharedMaterials = inst;
            return inst;
        }

        void MakeMaterialInstances()
        {
            if (model == null || _paintMats != null) return;
            _paintMats = Instances(model.paint); _headMats = Instances(model.headLights); _brakeMats = Instances(model.brakeLights);
            // the saved lens materials lost _EMISSION (black emission colour at save time), so the glow colour set below was ignored
            foreach (var set in new[] { _headMats, _brakeMats }) if (set != null) foreach (var m in set) if (m != null) m.EnableKeyword("_EMISSION");
        }

        public void SetPaint(Color c)
        {
            if (model == null) return;
            MakeMaterialInstances();
            if (_paintMats != null) foreach (var m in _paintMats) if (m != null) m.SetColor(BaseColorId, c);
            // LOD1/LOD2: a shared material per palette colour instead of a property block
            _paintIndex = TrafficPaint.NearestIndex(c);
            ApplyLodPaint();
        }

        int _paintIndex;
        void ApplyLodPaint()
        {
            var lp = model != null ? model.lodPaint : null;
            if (lp == null || lp.Length == 0) return;
            var m = lp[Mathf.Clamp(_paintIndex, 0, lp.Length - 1)];
            if (m == null) return;
            if (model.lod1 != null && model.lod1.sharedMaterial != m) model.lod1.sharedMaterial = m;
            if (model.lod2 != null && model.lod2.sharedMaterial != m) model.lod2.sharedMaterial = m;
        }

        public void SetActive(bool on)
        {
            active = on;
            if (gameObject.activeSelf != on) gameObject.SetActive(on);
            if (!on) { v = 0f; hitTimer = 0f; pushOffset = Vector3.zero; pushVelocity = Vector3.zero; reservedJunction = -1; stuckTime = 0f; turnSignal = 0; }
        }

        /// <summary>Rolls the wheels and steers the front pair; called every frame for cars near the camera (no allocations).</summary>
        public void AnimateWheels(float dt, float yawRateDegPerSec)
        {
            if (model == null) return;
            var ws = model.wheels;
            float steerTarget = Mathf.Clamp(yawRateDegPerSec * model.wheelBase / Mathf.Max(2f, v) * 0.9f, -28f, 28f);
            _steer = Mathf.MoveTowards(_steer, steerTarget, 120f * dt);
            for (int i = 0; i < ws.Length; i++)
            {
                if (ws[i].radius <= 0.01f) continue;
                float roll = v * dt / ws[i].radius * Mathf.Rad2Deg;
                if (i == 0) _spin = Mathf.Repeat(_spin + roll, 360f);
                if (ws[i].spin != null) ws[i].spin.localRotation = Quaternion.Euler(_spin, 0f, 0f);
                if (ws[i].front && ws[i].pivot != null) ws[i].pivot.localRotation = Quaternion.Euler(0f, _steer, 0f);
            }
        }

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        /// <summary>Headlights on/off and tail/brake level (0 off, 1 dim, 2 brake) through the emission colour of the shared lens material.</summary>
        public void SetLights(bool head, int brake)
        {
            if (model == null) return;
            MakeMaterialInstances();
            if (_headMats != null && head != headlightsOn)
            {
                foreach (var m in _headMats)
                {
                    if (m == null) continue;
                    m.SetColor(EmissionId, head ? new Color(1.9f, 1.8f, 1.4f) : Color.black);
                    m.SetColor(BaseColorId, head ? new Color(1f, 0.95f, 0.8f) : new Color(0.8f, 0.84f, 0.88f));   // CarLights: lens tint
                }
            }
            headlightsOn = head;
            if (_brakeMats != null && brake != brakeLevel)
            {
                foreach (var m in _brakeMats)
                {
                    if (m == null) continue;
                    m.SetColor(EmissionId, brake == 2 ? CarLampLogic.LensBrake : brake == 1 ? CarLampLogic.LensTail : Color.black);
                    m.SetColor(BaseColorId, brake == 2 ? new Color(1f, 0.12f, 0.07f) : brake == 1 ? new Color(0.78f, 0.04f, 0.03f) : new Color(0.5f, 0.03f, 0.03f));   // red lens tint like CarLights
                }
            }
            brakeLevel = brake;
        }

        int _lod = -1;
        public int Lod => _lod;
        bool _hasLods, _prepared;
        Renderer[] _casters0;
        bool _wantShadow = true;

        void PrepareLods()
        {
            if (_prepared) return;
            _prepared = true;
            _hasLods = model != null && model.lod1 != null && model.lod2 != null;
            if (!_hasLods) return;
            var mf = model.lod2.GetComponent<MeshFilter>();
            Lod2Mesh = mf != null ? mf.sharedMesh : null;
            Lod2Local = transform.worldToLocalMatrix * model.lod2.transform.localToWorldMatrix;
            if (model.lod0Renderers == null || model.lod0Renderers.Length == 0)
            {
                var all = new System.Collections.Generic.List<Renderer>();
                foreach (var r in GetComponentsInChildren<Renderer>(true)) if (r != model.lod1 && r != model.lod2) all.Add(r);
                model.lod0Renderers = all.ToArray();
            }
            // shadows come from the far mesh (ShadowsOnly), never from the full model or the 3k mesh
            var casters = new System.Collections.Generic.List<Renderer>();
            foreach (var r in model.lod0Renderers) if (r != null && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) { casters.Add(r); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            _casters0 = casters.ToArray();
            model.lod1.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>0 = the full model (under 25 m), 1 = about 3,000 triangles (25 m to TrafficLodRules.Lod1Reach, 70-110 m), 2 = about 1,200 triangles (from there to 150 m), 3 = nothing drawn (beyond 150 m).
        /// Wheels, lights and interior exist only on LOD0. Models without LOD meshes (not rebuilt yet) fall back to the old renderer toggling.</summary>
        public void SetLod(int lod)
        {
            if (model == null || lod == _lod) return;
            PrepareLods();
            _lod = lod;
            if (_hasLods)
            {
                var all = model.lod0Renderers;
                bool full = lod == 0;
                for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].enabled != full) all[i].enabled = full;
                ApplyLodPaint();
                ApplyState();
                _detailOn = full;
                return;
            }
            var ins = model.insideRenderers;
            for (int i = 0; i < ins.Length; i++) if (ins[i] != null) ins[i].enabled = lod == 0;
            var r2 = model.detailRenderers;
            for (int i = 0; i < r2.Length; i++) if (r2[i] != null) r2[i].enabled = lod <= 1;
            _detailOn = lod <= 1;
        }

        /// <summary>Only cars close to the camera cast shadows. The shadow is drawn from the far mesh in ShadowsOnly mode (LOD0 and LOD1 cars), LOD2 and culled cars cast none.</summary>
        public void SetShadows(bool on)
        {
            if (_wantShadow == on && _prepared) return;
            _wantShadow = on;
            PrepareLods();
            if (_hasLods && _lod >= 0) ApplyState();
        }

        /// <summary>Makes sure the LOD data (mesh, local matrix) exists; the manager calls it for every pooled car at start.</summary>
        public void Prepare() { PrepareLods(); }

        /// <summary>True while this car draws into the shadow map.</summary>
        public bool CastsShadow => _hasLods && _lod >= 0 && _lod <= 1 && _wantShadow;

        void ApplyState()
        {
            bool proxy = _wantShadow && _lod >= 0 && _lod <= 1;
            model.lod1.enabled = _lod == 1;
            bool l2 = _lod == 2 || proxy;
            if (model.lod2.enabled != l2) model.lod2.enabled = l2;
            var mode = proxy ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.Off;
            if (model.lod2.shadowCastingMode != mode) model.lod2.shadowCastingMode = mode;
        }

        /// <summary>Old two-level switch kept for callers/tests: on = LOD 1, off = LOD 2.</summary>
        public void SetDetail(bool on) => SetLod(on ? 1 : 2);

        void OnCollisionEnter(Collision c) { React(c, true); }
        void OnCollisionStay(Collision c) { React(c, false); }

        void React(Collision c, bool enter)
        {
            if (!active) return;
            if (c.collider.GetComponentInParent<TrafficCar>() != null) return;
            if (!enter && c.relativeVelocity.sqrMagnitude < 0.5f) return;      // PROMPT_58: two cars that only lean on each other: the pause runs out, or both would stand there for ever
            hitTimer = Mathf.Max(hitTimer, enter ? Random.Range(3f, 5f) : 1.5f);   // stop 3-5 s, then drive on
            if (!enter) return;
            Vector3 away = transform.position - c.collider.bounds.center; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = transform.forward;
            float rel = Mathf.Min(c.relativeVelocity.magnitude, 25f);
            pushVelocity = away.normalized * Mathf.Clamp(rel * 0.3f, 0.8f, 4f);   // short, capped push - never a launch
        }
    }
}
