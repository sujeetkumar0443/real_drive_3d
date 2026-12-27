using RealDrive.Levels;
using TMPro;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Passengers
{
    /// <summary>
    /// One passenger character (a Lite model with the PassengerAnimator): waits on the sidewalk with a name tag, waves, walks to the door, sits on the rear seat (parented to the car, body only, no physics),
    /// gets out on the kerb side, walks a few metres to the building and is removed. Movement is code driven (root motion off). No per-frame allocation.
    /// Cost rules: at most two actors exist (the waiting / riding one and one walking away), the skinned mesh is only on within 60 m, shadows off beyond 30 m, animator culling "cull completely".
    /// </summary>
    public sealed class PassengerActor : MonoBehaviour
    {
        public const float WaveDistance = 40f, ShowDistance = 60f, ShadowDistance = 30f, TagFadeStart = 45f;
        public const float WalkSpeed = 2.0f, ExitWalkMetres = 6f;
        public const float DoorOpenSeconds = 0.4f, DoorShutSeconds = 0.3f, DoorPassable = 0.8f, FadeSeconds = 0.4f, WaveSeconds = 2.6f;
        const float StepInSeconds = 0.35f, HeadTurnDeg = 28f;

        static readonly int SpeedId = Animator.StringToHash("Speed"), SeatedId = Animator.StringToHash("Seated"), WaveId = Animator.StringToHash("Wave"), SitState = Animator.StringToHash("SitIdle");

        [SerializeField] Transform model;
        [SerializeField] Animator animator;
        [SerializeField] Transform tag_;
        [SerializeField] TextMeshPro nameText;
        [SerializeField] WorldPlate card;
        [SerializeField] float tagHeight = 2.05f;

        readonly PassengerFlow _flow = new PassengerFlow();
        SkinnedMeshRenderer[] _renderers;
        Transform _seatRoot, _car;
        float _exitWalked, _nextWave, _waveLeft, _lookYaw, _stepIn;
        bool _exitDone, _shown = true, _shadows = true, _seated;
        string _name = "";
        // PROMPT_45: door, way off and fade
        CarDoors _doors; float _doorSide = 1f, _door, _doorTarget, _doorWait; bool _inDoorway;
        Vector3 _wayA, _wayB, _exitDir; int _way;
        Vector3 _stepFrom;
        Material[] _fadeMats; MaterialPropertyBlock _block;
        static readonly int FadeId = Shader.PropertyToID("_Fade");
        Camera _cam;

        public PassengerFlow Flow => _flow;
        public PassengerState State => _flow.State;
        public string PassengerName => _name;
        public int Slot { get; private set; }
        public TMP_FontAsset TagFont => nameText != null ? nameText.font : null;
        public bool Seated => _seated;
        public bool ExitDone => _exitDone;
        public bool ModelVisible => _shown;
        public Transform Model => model;
        public Animator Animator => animator;

        /// <summary>Resources.Load of the prefab of a slot (null when the passengers have not been built).</summary>
        public static PassengerActor Spawn(int slot, Vector3 position, float headingDeg, Transform parent)
        {
            var prefab = Resources.Load<GameObject>("Passengers/" + PassengerNames.PrefabName(slot));
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, position, Quaternion.identity, parent);
            go.name = "Passenger_" + PassengerNames.Name(slot);
            var a = go.GetComponent<PassengerActor>();
            if (a == null) { Kill(go); return null; }
            a.Init(slot, headingDeg);
            return a;
        }

        void Init(int slot, float headingDeg)
        {
            Slot = slot; _name = PassengerNames.Name(slot);
            _renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.CullCompletely;
            // face the road (the pickup lane is on the left of the passenger who stands on the kerb side)
            transform.rotation = Quaternion.LookRotation(-PassengerGeometry.Right(headingDeg), Vector3.up);
            if (card != null) card.Set(_name.ToUpperInvariant(), "WAITING FOR TAXI", false);
            _nextWave = 0f;
        }

        /// <summary>0 = shut, 1 = open (the still tool reads this).</summary>
        public float DoorOpen => _door;

        // ------------------------------------------------------------------ per frame

        /// <summary>The job phase of this passenger's trip, the car and its fitted seat; call once per frame.</summary>
        public void Tick(float dt, JobPhase phase, bool tripCompleted, float boardProgress, bool boardingPaused, Transform car, in CarSeatFit seat, Vector3 buildingTarget)
        {
            var before = _flow.State;
            _flow.Step(dt, phase, tripCompleted, _exitDone);
            var now = _flow.State;
            if (now != before) OnEnter(now, car, seat, buildingTarget);
            if (_cam == null) _cam = Camera.main;
            Vector3 camPos = _cam != null ? _cam.transform.position : transform.position;
            float dist = Flat(camPos, model.position);
            if (_waveLeft > 0f) _waveLeft = Mathf.Max(0f, _waveLeft - dt);
            TickDoor(dt);

            switch (now)
            {
                case PassengerState.Waiting: TickWaiting(dt, car, dist); break;
                case PassengerState.Boarding: TickBoarding(dt, car, seat, boardProgress, boardingPaused); break;
                case PassengerState.Riding: if (!_seated) AttachSeated(car, seat); _doorTarget = 0f; break;
                case PassengerState.Exiting: TickExiting(dt); break;
                case PassengerState.Done: break;
            }
            ApplyVisibility(now, dist);
            UpdateTag(now, dist);
        }

        void TickDoor(float dt)
        {
            if (_doors == null || (_door <= 0f && _doorTarget <= 0f)) return;
            float was = _door;
            _door = Mathf.MoveTowards(_door, _doorTarget, dt / (_doorTarget > _door ? DoorOpenSeconds : DoorShutSeconds));
            if (was <= 0f && _door > 0f) Sfx.Play(SfxId.DoorOpen, 0.8f);
            else if (was > 0f && _door <= 0f) Sfx.Play(SfxId.DoorClose, 0.8f);
            _doors.SetOpen(_doorSide, _door);
        }

        static float Flat(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }

        void OnEnter(PassengerState s, Transform car, in CarSeatFit seat, Vector3 buildingTarget)
        {
            switch (s)
            {
                case PassengerState.Boarding: _stepIn = 0f; _waveLeft = 0f; break;
                case PassengerState.Waiting: animator.SetFloat(SpeedId, 0f); _doorTarget = 0f; _stepIn = 0f; break;
                case PassengerState.Riding: break;
                case PassengerState.Exiting: BeginExit(car, seat, buildingTarget); break;
            }
        }

        void TickWaiting(float dt, Transform car, float dist)
        {
            if (car == null) return;
            Vector3 p = model.position;
            float d = Flat(car.position, p);
            if (d < WaveDistance)
            {
                var dir = car.position - p; dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    // the body turns most of the way, the head does the rest
                    var want = Quaternion.LookRotation(dir);
                    float short_ = Mathf.Max(0f, Quaternion.Angle(transform.rotation, want) - HeadTurnDeg);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, want, Mathf.Min(120f * dt, short_));
                    _lookYaw = Mathf.Clamp(Vector3.SignedAngle(transform.forward, dir, Vector3.up), -HeadTurnDeg, HeadTurnDeg);
                }
                if (Time.time >= _nextWave && _shown) { animator.SetTrigger(WaveId); _nextWave = Time.time + 6f; _waveLeft = WaveSeconds; }
            }
        }

        void TickBoarding(float dt, Transform car, in CarSeatFit seat, float progress, bool paused)
        {
            if (car == null) return;
            var doors = car.GetComponent<CarDoors>();
            Vector3 door = car.TransformPoint(doors != null ? doors.Stand(seat.side) : seat.doorLocal); door.y = transform.position.y;
            Vector3 to = door - transform.position; to.y = 0f; float d = to.magnitude;
            if (d > (doors != null ? 0.12f : 0.3f) && _stepIn <= 0f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 360f * dt);
                var np = transform.position + to / d * Mathf.Min(d, WalkSpeed * dt);
                np.y = GroundY(np);
                transform.position = np;
                animator.SetFloat(SpeedId, 1f);
                return;
            }
            Vector3 face = car.TransformDirection(new Vector3(-seat.side, 0f, 0f)); // look at the car
            if (doors == null)
            {
                animator.SetFloat(SpeedId, 0f);
                if (face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), 360f * dt);
                if (progress >= 0.8f) AttachSeated(car, seat);
                return;
            }
            // the door swings open, the passenger steps into the opening and sits; the door shuts behind (TickDoor)
            _doors = doors; _doorSide = seat.side;
            Vector3 inside = car.TransformPoint(doors.Inside(seat.side)); inside.y = transform.position.y;
            if (_stepIn <= 0f)
            {
                _doorTarget = 1f;
                Vector3 look = inside - transform.position; look.y = 0f;
                if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 360f * dt);
                animator.SetFloat(SpeedId, 0f);
                if (_door < DoorPassable) return;
                _stepFrom = transform.position;
            }
            _stepIn += dt / StepInSeconds;
            animator.SetFloat(SpeedId, 1f);
            transform.position = Vector3.Lerp(_stepFrom, inside, _stepIn);
            if (_stepIn >= 1f) { AttachSeated(car, seat); _doorTarget = 0f; _stepIn = 0f; }
        }

        /// <summary>The model becomes a child of a seat marker under the car: hips on the marker, uniform fit, leaning back.</summary>
        public void AttachSeated(Transform car, in CarSeatFit seat)
        {
            if (car == null || _seated) return;
            if (_seatRoot == null) { var go = new GameObject("PassengerSeat"); _seatRoot = go.transform; }
            _car = car;
            _seatRoot.SetParent(car, false);
            _seatRoot.localPosition = seat.seatLocal + new Vector3(0f, CarSeatFit.HipsUp * seat.fit, 0f);   // the marker sits at the hips
            _seatRoot.localRotation = Quaternion.Euler(-seat.leanDeg, 0f, 0f);
            model.SetParent(_seatRoot, false);
            model.localPosition = new Vector3(0f, -CarSeatFit.HipsRoot * seat.fit, 0f);
            model.localRotation = Quaternion.identity; model.localScale = Vector3.one * seat.fit;
            // PROMPT_64: sitting from the first frame, also when nobody looks. With "cull completely" a person who was out of the picture kept the standing pose on the seat, and the head was above the roof
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.SetFloat(SpeedId, 0f); animator.SetBool(SeatedId, true); animator.Play(SitState, 0, 0f); animator.Update(0f);
            SetLowerLegs(0.001f);   // the legs end at the knees (the door and floor hide them): no feet through the sill of a low car
            _seated = true;
        }

        /// <summary>The seated look without a car (the seat fitter measures it).</summary>
        public void SeatedLegs() => SetLowerLegs(0.001f);

        void SetLowerLegs(float scale)
        {
            if (animator == null || !animator.isHuman) return;
            var l = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg); var r = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (l != null) l.localScale = Vector3.one * scale;
            if (r != null) r.localScale = Vector3.one * scale;
        }

        void BeginExit(Transform car, in CarSeatFit seat, Vector3 buildingTarget)
        {
            // out of the seat on the side that faces the building (kerb side), standing on the ground
            Vector3 carPos = car != null ? car.position : model.position;
            float side = seat.side;
            if (car != null && buildingTarget.sqrMagnitude > 0.01f) { Vector3 toB = buildingTarget - carPos; toB.y = 0f; side = Vector3.Dot(toB, car.right) >= 0f ? 1f : -1f; }
            var doors = car != null ? car.GetComponent<CarDoors>() : null;
            Vector3 door = car != null ? car.TransformPoint(doors != null ? doors.Inside(side) : new Vector3(side * Mathf.Abs(seat.doorLocal.x), seat.doorLocal.y, seat.doorLocal.z)) : model.position;
            door = Ground(car != null && doors != null ? car.TransformPoint(doors.Stand(side)) : door, car != null ? car.position.y : door.y);
            float ground = door.y;
            model.SetParent(transform, false); model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity; model.localScale = Vector3.one;
            if (_seatRoot != null) { Kill(_seatRoot.gameObject); _seatRoot = null; }
            _seated = false; animator.SetBool(SeatedId, false); animator.cullingMode = AnimatorCullingMode.CullCompletely; SetLowerLegs(1f);
            _way = 2; _doorWait = 0f; _inDoorway = false;
            if (doors != null)
            {
                _doors = doors; _doorSide = side; _door = 0f; _doorTarget = 1f; _doorWait = DoorOpenSeconds * DoorPassable; _inDoorway = true; _way = 0;
                _wayA = door; _wayB = car.TransformPoint(doors.Clear(side)); _wayB.y = ground;
                door = car.TransformPoint(doors.Inside(side)); door.y = ground;
            }
            transform.position = door;
            Vector3 from = doors != null ? _wayB : door;
            Vector3 dir = buildingTarget.sqrMagnitude > 0.01f ? buildingTarget - from : (car != null ? car.right * side : transform.forward);
            dir.y = 0f; if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            _exitDir = dir.normalized;
            Vector3 first = doors != null ? _wayA - door : _exitDir; first.y = 0f;
            transform.rotation = Quaternion.LookRotation(first.sqrMagnitude > 1e-4f ? first : _exitDir);
            _exitWalked = 0f; _exitDone = false; _waveLeft = 0f;
        }

        void TickExiting(float dt)
        {
            if (_exitDone) return;
            if (_doorWait > 0f)
            {
                _doorWait -= dt; _inDoorway = _doorWait > 0f;
                animator.SetFloat(SpeedId, 0f);
                return;
            }
            _inDoorway = false;
            float step = WalkSpeed * dt;
            _exitWalked += step;
            Vector3 np = transform.position, heading = _exitDir;
            if (_way < 2)
            {
                // out of the opening, clear of the door, then away
                Vector3 goal = _way == 0 ? _wayA : _wayB;
                Vector3 to = goal - np; to.y = 0f;
                if (to.magnitude <= step) { np = goal; if (++_way == 2) _doorTarget = 0f; }
                else { heading = to.normalized; np += heading * step; }
            }
            else np += _exitDir * step;
            np.y = GroundY(np);
            transform.position = np;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading), 420f * dt);
            animator.SetFloat(SpeedId, 1f);
            float left = (ExitWalkMetres - _exitWalked) / (WalkSpeed * FadeSeconds);
            if (left < 1f) SetFade(Mathf.Clamp01(left));
            if (_exitWalked >= ExitWalkMetres) { _exitDone = true; SetVisible(false); }
        }

        /// <summary>Screen-door fade: the material is swapped once for its dithering twin, then only a property block changes (no extra draw call, nothing allocated per frame).</summary>
        public void SetFade(float alpha)
        {
            if (_renderers == null) return;
            if (_fadeMats == null)
            {
                var shader = Resources.Load<Shader>("Shaders/CharacterDitherFade");
                if (shader == null) return;
                _fadeMats = new Material[_renderers.Length]; _block = new MaterialPropertyBlock();
                for (int i = 0; i < _renderers.Length; i++)
                {
                    var from = _renderers[i].sharedMaterial;
                    _fadeMats[i] = new Material(shader) { name = from.name + " (fade)" };
                    if (from.HasProperty("_BaseMap")) _fadeMats[i].SetTexture("_BaseMap", from.GetTexture("_BaseMap"));
                    if (from.HasProperty("_BaseColor")) _fadeMats[i].SetColor("_BaseColor", from.GetColor("_BaseColor"));
                    _renderers[i].sharedMaterial = _fadeMats[i];
                    _renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            _block.SetFloat(FadeId, alpha);
            for (int i = 0; i < _renderers.Length; i++) _renderers[i].SetPropertyBlock(_block);
        }

        void OnDestroy()
        {
            if (_fadeMats != null) foreach (var m in _fadeMats) if (m != null) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
        }

        /// <summary>Height of the ground under a point (one ray from just above the current height, so the kerb is followed); keeps the old height when nothing is hit.</summary>
        float GroundY(Vector3 p)
        {
            if (Physics.Raycast(new Vector3(p.x, transform.position.y + 0.6f, p.z), Vector3.down, out RaycastHit hit, 2f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
            return transform.position.y;
        }

        static void Kill(GameObject go) { if (Application.isPlaying) Destroy(go); else DestroyImmediate(go); }

        static Vector3 Ground(Vector3 p, float fallbackY)
        {
            if (Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 15f, ~0, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            else p.y = fallbackY;
            return p;
        }

        /// <summary>Puts the actor on the ground at its spawn point (one ray).</summary>
        public void PlaceOnGround() { transform.position = Ground(transform.position + Vector3.up * 3f, transform.position.y); }

        void LateUpdate() { PostAnimate(); }

        /// <summary>After the animator: keeps the lower legs hidden while seated (also called by the still tool, which runs no frames).</summary>
        public void PostAnimate()
        {
            if (_seated) SetLowerLegs(0.001f);
            if (_waveLeft <= 0f || animator == null || !animator.isHuman) return;
            if (Application.isPlaying && (_renderers == null || _renderers.Length == 0 || !_renderers[0].isVisible)) return;     // a culled animator does not rewrite the head
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            float ease = Mathf.SmoothStep(0f, 1f, Mathf.Min((WaveSeconds - _waveLeft) / 0.5f, _waveLeft / 0.5f));
            head.rotation = Quaternion.AngleAxis(_lookYaw * ease, Vector3.up) * head.rotation;
        }

        // ------------------------------------------------------------------ cost control and tag

        void ApplyVisibility(PassengerState s, float dist)
        {
            bool show = s == PassengerState.Riding || s == PassengerState.Boarding || s == PassengerState.Exiting ? !_exitDone : dist < ShowDistance;
            SetVisible(show && !_inDoorway);
            bool shadows = dist < ShadowDistance && _fadeMats == null;
            if (shadows != _shadows && _renderers != null)
            {
                _shadows = shadows;
                var mode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                for (int i = 0; i < _renderers.Length; i++) _renderers[i].shadowCastingMode = mode;
            }
        }

        void SetVisible(bool v)
        {
            if (v == _shown || _renderers == null) return;
            _shown = v;
            for (int i = 0; i < _renderers.Length; i++) _renderers[i].enabled = v;
        }

        void UpdateTag(PassengerState s, float dist)
        {
            if (tag_ == null || card == null) return;
            bool on = s == PassengerState.Waiting && dist < ShowDistance;   // PROMPT_63: the card belongs to the waiting passenger; while getting in, the HUD ring shows the progress
            if (tag_.gameObject.activeSelf != on) tag_.gameObject.SetActive(on);
            if (!on) return;
            card.Face(model.position + Vector3.up * tagHeight, _cam, Mathf.Clamp01((ShowDistance - dist) / (ShowDistance - TagFadeStart)));
        }

        /// <summary>Removes the actor at once (level failed, restart, level end).</summary>
        public void Remove()
        {
            if (_doors != null && _door > 0f) _doors.SetOpen(_doorSide, 0f);
            if (_seatRoot != null) Kill(_seatRoot.gameObject);
            Kill(gameObject);
        }
    }
}
