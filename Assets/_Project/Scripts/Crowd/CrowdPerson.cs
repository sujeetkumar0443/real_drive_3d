using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>What the crowd needs to know about the world each frame (owned by the manager, no allocation).</summary>
    public sealed class CrowdWorld
    {
        public CrowdPathData paths;
        public CrowdRules.SpawnContext zones;       // mission rings + passenger (the same clear zones the spawn uses)
        public bool hasCar; public Vector2 carPos; public float carKmh;
        public Vector2 carForward = Vector2.up;
        public Vector2 CarVelocity => carForward * (carKmh / 3.6f);
        // PROMPT_58: zebra crossings
        public RealDrive.World.PedestrianCrossings crossings; public RealDrive.World.ICrossingTraffic traffic;
        public System.Collections.Generic.List<(int crossing, bool a, float s)>[] endsOf;        // per footpath
    }

    /// <summary>
    /// One pedestrian of the pool. No Update of its own: the manager steps it. Walks along a sidewalk chain (same side of the road at every corner, turns round at a dead end), may stop at a point of interest for 5 to 15 s,
    /// steps away from the road and waits when a fast car is near. No collider, no rigidbody. Cost control: the full mesh within 20 m, the light mesh to 100 m, nothing drawn beyond, shadows within 12 m,
    /// the animator evaluates every second frame beyond 40 m and is switched off when not drawn.
    /// </summary>
    public sealed partial class CrowdPerson : MonoBehaviour
    {
        public enum Mode : byte { Walk, Stop, Aside, Cross }
        static readonly int SpeedId = Animator.StringToHash("Speed"), WalkState = Animator.StringToHash("Walk"), IdleState = Animator.StringToHash("Idle");

        [SerializeField] Animator animator;
        [SerializeField] SkinnedMeshRenderer body;
        [SerializeField] Mesh mesh0, mesh1;
        [SerializeField] int model;
        [SerializeField] float clipSpeed = CrowdRules.ClipWalkSpeed, clipLength = 1.067f;    // walk speed of this body at animator.speed 1 (CrowdBuilder.BakeGait)

        public int Model => model;
        public float ClipSpeed => clipSpeed > 0.1f ? clipSpeed : CrowdRules.ClipWalkSpeed;
        public void ConfigureGait(float speed, float length) { clipSpeed = speed; clipLength = length; }
        public float ClipLength => clipLength;
        public int PoolIndex { get; set; }
        public bool Active { get; private set; }
        public int Lod { get; private set; } = 2;
        public Mode State { get; private set; }
        public Vector2 Position2 { get; private set; }
        public float Lateral => _lat;
        public int Chain => _chain;
        public float Distance => _s;
        public int Direction => _dir;
        public float WalkSpeed => _speed;
        public bool Visitor => _visitor;
        public int Triangles => TrianglesAt(Lod);
        public int TrianglesAt(int lod) { var m = lod == 0 ? mesh0 : lod == 1 ? mesh1 : null; return m != null ? (int)(m.GetIndexCount(0) / 3) : 0; }
        public Animator Animator => animator;
        public SkinnedMeshRenderer Body => body;
        public bool Drawn => Active && body != null && body.enabled;

        int _chain, _dir = 1; float _s, _speed = 1.2f, _lat, _latTarget, _timer, _poiS = -1f; int _poi = -1;
        bool _visitor, _shadows, _paused, _moving, _needPlay; float _phase; float _animAccum; Vector2 _faceDir = Vector2.up, _face; bool _hasFace;
        float _asideRelease;

        public void Configure(Animator a, SkinnedMeshRenderer smr, Mesh m0, Mesh m1, int modelIndex) { animator = a; body = smr; mesh0 = m0; mesh1 = m1; model = modelIndex; }

        public void InitOnce()
        {
            if (animator != null) { animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.CullCompletely; animator.keepAnimatorStateOnDisable = true; }
            if (body != null) { body.updateWhenOffscreen = false; body.quality = SkinQuality.Bone2; body.enabled = false; }
            gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ life

        public void Activate(CrowdPathData paths, int chain, float s, int dir, float speed, float phase, bool visitor, int poi, float poiS, float faceX, float faceZ)
        {
            ResetExtras();
            _chain = chain; _s = s; _dir = dir >= 0 ? 1 : -1; _speed = speed; _visitor = visitor; _poi = poi; _poiS = poiS;
            _lat = _latTarget = LateralFor(_dir); _timer = 0f; State = Mode.Walk; _paused = false; _asideRelease = 0f; _animAccum = 0f; _hasFace = false;
            Active = true; Lod = 2; _shadows = false; _moving = true;
            gameObject.SetActive(true);
            paths.PointAt(chain, s, out Vector2 p, out Vector2 t, out Vector2 o);
            Position2 = p + o * _lat;
            transform.SetPositionAndRotation(new Vector3(Position2.x, paths.HeightAt(_chain, _s), Position2.y), Quaternion.LookRotation(new Vector3(t.x * _dir, 0f, t.y * _dir)));
            _faceDir = new Vector2(t.x * _dir, t.y * _dir);
            if (animator != null)
            {
                animator.speed = speed / ClipSpeed;
                animator.SetFloat(SpeedId, 1f);
                _phase = Mathf.Repeat(phase, 1f); _needPlay = true;
                if (animator.TryGetComponent(out CrowdFootLock footLock)) footLock.ResetLock();
                animator.enabled = false;
            }
            if (body != null) { body.enabled = false; body.sharedMesh = mesh0; body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
        }

        public void Deactivate()
        {
            LeaveStripes(); Active = false; Lod = 2;
            if (body != null) body.enabled = false;
            if (animator != null) animator.enabled = false;
            gameObject.SetActive(false);
        }

        static float LateralFor(int dir) => dir > 0 ? CrowdRules.WalkLateralRoad : CrowdRules.WalkLateralWall;

        /// <summary>QA / stills: stand still and look at a point for `seconds`.</summary>
        public void ForceStop(Vector2 face, float seconds) { State = Mode.Stop; _timer = seconds; _face = face; _hasFace = true; SetMoving(false); }

        public void SetPaused(bool paused)
        {
            if (paused == _paused) return;
            _paused = paused;
            if (animator != null && paused) animator.enabled = false;      // ApplyLod switches it on again
        }

        // ------------------------------------------------------------------ per frame

        public void Step(float dt, CrowdWorld w)
        {
            if (!Active || _paused) return;
            var paths = w.paths; StepExtras(dt);
            if (State == Mode.Cross) { StepCross(dt, w); return; }
            // car close by: step away and wait
            if (w.hasCar)
            {
                float d = Vector2.Distance(Position2, w.carPos);
                bool aside = State == Mode.Aside;
                if (CrowdRules.ShouldStepAside(d, w.carKmh, aside)) { _asideRelease = 0.5f; if (!aside) { State = Mode.Aside; _latTarget = CrowdRules.AsideLateral; } }
                else if (aside) { _asideRelease -= dt; if (_asideRelease <= 0f) { State = _timer > 0f ? Mode.Stop : Mode.Walk; _latTarget = Home; SetMoving(State == Mode.Walk); } }
            }
            switch (State)
            {
                case Mode.Walk: Walk(dt, w); if (State == Mode.Cross) return; break;
                case Mode.Stop:
                    _timer -= dt;
                    if (_timer <= 0f) { State = Mode.Walk; _hasFace = false; SetMoving(true); _poi = -1; _poiS = -1f; }
                    break;
            }
            _lat = Mathf.MoveTowards(_lat, _latTarget, 1.2f * dt);
            paths.PointAt(_chain, _s, out Vector2 p, out Vector2 t, out Vector2 o);
            Position2 = p + o * _lat;
            // stepping aside is walking too: face the way the feet go, then stand
            bool sideways = State == Mode.Aside && Mathf.Abs(_latTarget - _lat) > 0.02f;
            if (State == Mode.Aside) SetMoving(sideways);
            Vector2 want = State == Mode.Walk ? new Vector2(t.x * _dir, t.y * _dir) : sideways ? o * Mathf.Sign(_latTarget - _lat) : (_hasFace ? _face - Position2 : _faceDir);
            if (want.sqrMagnitude > 1e-4f) { want.Normalize(); _faceDir = Vector2.MoveTowards(_faceDir, want, 5f * dt); if (_faceDir.sqrMagnitude < 1e-4f) _faceDir = want; }
            transform.SetPositionAndRotation(new Vector3(Position2.x, paths.HeightAt(_chain, _s), Position2.y), Quaternion.LookRotation(new Vector3(_faceDir.x, 0f, _faceDir.y)));
        }

        void Walk(float dt, CrowdWorld w)
        {
            var paths = w.paths;
            float len = paths.ChainLength(_chain);
            float step = _speed * GaitFactor() * dt * _dir;
            float ns = _s + step;
            bool closed = paths.chainClosed[_chain];
            if (TakeCrossing(w, _s, ns, len, closed)) return;
            if (!closed && (ns <= 0f || ns >= len)) { _dir = -_dir; _latTarget = Home; ns = Mathf.Clamp(ns, 0f, len); }
            // a clear zone (mission ring, waiting passenger) ahead: turn round
            paths.PointAt(_chain, ns, out Vector2 np, out _, out _);
            if (CrowdRules.InClearZone(np, w.zones)) { _dir = -_dir; _latTarget = Home; ns = _s; }
            // point of interest reached
            if (_poi >= 0 && _poiS >= 0f && Crossed(_s, ns, _poiS, len, closed))
            {
                State = Mode.Stop; _timer = 5f + 10f * Hash01(_chain * 131 + _poi * 17 + model); _face = new Vector2(paths.poiFace[_poi].x, paths.poiFace[_poi].y); _hasFace = true;
                ns = _poiS; SetMoving(false);
            }
            _s = closed ? Mathf.Repeat(ns, Mathf.Max(0.01f, len)) : ns;
        }

        /// <summary>The feet travel back at exactly the walking speed (CrowdGait), so the body only has to start and stop with the Idle to Walk blend.</summary>
        float GaitFactor()
        {
            if (Lod >= 2 || animator == null || _needPlay) return 1f;
            var info = animator.GetCurrentAnimatorStateInfo(0);
            if (animator.IsInTransition(0))
            {
                float blend = Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime);
                return animator.GetNextAnimatorStateInfo(0).shortNameHash == WalkState ? blend : 1f - blend;
            }
            return info.shortNameHash == WalkState ? 1f : 0.2f;
        }

        static float Hash01(int k) { unchecked { uint h = (uint)k * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / (float)0x1000000; } }

        static bool Crossed(float a, float b, float target, float len, bool closed)
        {
            if (!closed) return (a <= target && b >= target) || (a >= target && b <= target);
            // closed chain: compare on the circle, the step is far shorter than the chain
            float da = Mathf.DeltaAngle(0f, (a - target) / len * 360f), db = Mathf.DeltaAngle(0f, (b - target) / len * 360f);
            return (da <= 0f && db >= 0f) || (da >= 0f && db <= 0f);
        }

        void SetMoving(bool moving)
        {
            if (_moving == moving) return;
            _moving = moving;
            if (animator != null) animator.SetFloat(SpeedId, moving ? 1f : 0f);
        }

        // ------------------------------------------------------------------ cost control (called by the manager after the step)

        /// <summary>LOD tier, shadows and animator update rate for the distance to the camera. No allocation.</summary>
        public void ApplyLod(int lod, float dist, int frame, float dt)
        {
            if (!Active) return;
            if (lod != Lod)
            {
                Lod = lod;
                if (body != null)
                {
                    body.enabled = lod < 2;
                    if (lod == 0) body.sharedMesh = mesh0; else if (lod == 1) body.sharedMesh = mesh1;
                }
                if (animator != null)
                {
                    if (lod < 2 && _needPlay)
                    {
                        _needPlay = false;
                        animator.enabled = true;
                        animator.Play(State == Mode.Walk ? WalkState : IdleState, 0, _phase);
                        animator.Update(0f);
                    }
                }
            }
            uint gone = (uint)Mathf.RoundToInt(255f * Mathf.Max(1f - _shown, Mathf.Clamp01((dist - CrowdRules.DrawDistance + CrowdRules.FadeBand) / CrowdRules.FadeBand)));
            if (body != null && gone != _user) { _user = gone; body.SetShaderUserValue(gone); }
            // full rate near the camera, every second frame beyond AnimLowRateDistance; always stepped by the real elapsed time
            bool full = lod < 2 && dist <= CrowdRules.AnimLowRateDistance;
            if (animator != null && animator.enabled != (full && !_paused))
            {
                animator.enabled = full && !_paused;
                if (animator.enabled && _animAccum > 0f) { animator.Update(_animAccum); _animAccum = 0f; }
            }
            if (lod < 2 && body != null)
            {
                bool shadow = CrowdRules.CastsShadow(dist, _shadows);
                if (shadow != _shadows) { _shadows = shadow; body.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off; }
            }
            if (lod == 1 && !full && animator != null && !_paused)
            {
                _animAccum += dt;
                if ((frame + PoolIndex) % (dist > 65f ? 3 : 2) == 0) { animator.Update(_animAccum); _animAccum = 0f; }
            }
        }
    }
}
