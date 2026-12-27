using System;
using RealDrive.Core;
using UnityEngine;

namespace RealDrive.CameraSystem
{
    /// <summary>
    /// Multi-mode vehicle camera: chase far, chase close, hood/bumper and cockpit (placeholder).
    /// - Chase modes follow rigidly in distance (no lag at speed), smooth heading and height, and never clip
    ///   through geometry or the ground (ray casts that ignore the followed car).
    /// - Hood/cockpit attach to anchor transforms named "CameraAnchor_Hood" / "CameraAnchor_Cockpit" on the car.
    /// - Switching modes blends position, rotation and FOV smoothly. FOV widens with speed.
    /// - The mode is read from / saved to <see cref="IGameSettings"/>; CycleCamera input advances it.
    /// Runs in LateUpdate so it reads the interpolated rigidbody pose.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class ChaseCamera : MonoBehaviour
    {
        [Serializable]
        public struct ModeSettings
        {
            public bool attached;
            public string anchorName;
            public Vector3 fallbackLocalOffset;
            public float distance, height, lookHeight;
            public float headingSmoothing;
            public float baseFov, maxFov;
            public float nearClip;
        }

        [SerializeField] Transform target;
        [SerializeField] ModeSettings[] modes = DefaultModes();
        [SerializeField] float transitionSeconds = 0.45f;
        [SerializeField] float heightSmoothing = 8f;
        [SerializeField] float fovFullSpeed = 50f;
        [SerializeField, Tooltip("Keep the camera at least this far above the ground.")] float groundClearance = 0.35f;

        Camera _cam;
        Rigidbody _targetBody;
        IGameSettings _settings;
        IInputService _input;
        Transform[] _anchors = new Transform[4];
        readonly RaycastHit[] _hits = new RaycastHit[8];

        CameraMode _mode;
        float _distScale = 1f, _heightScale = 1f;
        float _yaw, _y, _fov;
        float _blend = 1f;
        Vector3 _fromPos;
        Quaternion _fromRot;
        float _fromFov;

        /// <summary>Adapts the chase distance/height to the followed car (reference car: 4.4 m long, 1.35 m high).</summary>
        public void SetFraming(float carLength, float carHeight)
        {
            _distScale = Mathf.Clamp(carLength / 4.4f, 0.85f, 1.35f);
            _heightScale = Mathf.Clamp(carHeight / 1.35f, 0.85f, 1.3f);
        }

        public Transform Target => target;
        public CameraMode Mode => _mode;

        public static ModeSettings[] DefaultModes() => new[]
        {
            new ModeSettings { distance = 7.5f, height = 2.7f, lookHeight = 1.0f, headingSmoothing = 4f, baseFov = 60f, maxFov = 74f, nearClip = 0.3f },
            new ModeSettings { distance = 4.8f, height = 1.7f, lookHeight = 0.9f, headingSmoothing = 6f, baseFov = 62f, maxFov = 78f, nearClip = 0.3f },
            new ModeSettings { attached = true, anchorName = "CameraAnchor_Hood", fallbackLocalOffset = new Vector3(0f, 0.98f, 1.0f), baseFov = 72f, maxFov = 88f, nearClip = 0.1f },
            new ModeSettings { attached = true, anchorName = "CameraAnchor_Cockpit", fallbackLocalOffset = new Vector3(0f, 1.1f, 0.1f), baseFov = 76f, maxFov = 90f, nearClip = 0.05f },
        };

        void Awake()
        {
            _cam = GetComponent<Camera>();
            if (modes == null || modes.Length != CameraModeExtensions.Count) modes = DefaultModes();
            if (GameServices.Instance != null)
            {
                GameServices.Instance.TryGet(out _settings);
                GameServices.Instance.TryGet(out _input);
            }
            if (_settings != null)
            {
                _mode = _settings.CameraMode;
                _settings.Changed += OnSettingsChanged;
            }
        }

        void OnDestroy()
        {
            if (_settings != null) _settings.Changed -= OnSettingsChanged;
        }

        void OnSettingsChanged()
        {
            if (_settings.CameraMode != _mode) SetMode(_settings.CameraMode, false);
        }

        public void SetTarget(Transform t)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            target = t;
            _targetBody = t != null ? t.GetComponentInParent<Rigidbody>() : null;
            for (int i = 0; i < _anchors.Length; i++)
                _anchors[i] = t != null && modes[i].attached ? FindDeep(t, modes[i].anchorName) : null;
            if (t != null) Snap();
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var c in root.GetComponentsInChildren<Transform>(true))
                if (c.name == name) return c;
            return null;
        }

        /// <summary>Jumps straight to the current mode's pose (no blending).</summary>
        public void Snap()
        {
            if (target == null) return;
            _yaw = target.eulerAngles.y;
            _y = target.position.y + modes[(int)_mode].height * _heightScale;
            _fov = modes[(int)_mode].baseFov;
            ComputePose(0f, out Vector3 p, out Quaternion r);
            transform.SetPositionAndRotation(p, r);
            _cam.fieldOfView = _fov;
            _cam.nearClipPlane = modes[(int)_mode].nearClip;
            _blend = 1f;
        }

        /// <summary>Changes mode with a smooth transition. Persists to settings unless told otherwise.</summary>
        public void SetMode(CameraMode mode, bool persist = true)
        {
            if (mode == _mode) return;
            _fromPos = transform.position;
            _fromRot = transform.rotation;
            _fromFov = _cam.fieldOfView;
            _blend = 0f;
            _mode = mode;
            _cam.nearClipPlane = modes[(int)mode].nearClip;
            if (persist && _settings != null) _settings.SetCameraMode(mode);
        }

        void Update()
        {
            if (_input != null && (_input.Commands & DriveCommands.CycleCamera) != 0) SetMode(_mode.Next());
        }

        void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.unscaledDeltaTime; // keeps working while the game is paused
            ComputePose(dt, out Vector3 pos, out Quaternion rot);

            float speed = _targetBody != null ? _targetBody.linearVelocity.magnitude : 0f;
            var m = modes[(int)_mode];
            float desiredFov = Mathf.Lerp(m.baseFov, m.maxFov, Mathf.Clamp01(speed / fovFullSpeed));
            _fov = Mathf.Lerp(_fov, desiredFov, 1f - Mathf.Exp(-3f * dt));

            if (_blend < 1f)
            {
                _blend = Mathf.Min(1f, _blend + dt / Mathf.Max(0.01f, transitionSeconds));
                float s = Mathf.SmoothStep(0f, 1f, _blend);
                pos = Vector3.Lerp(_fromPos, pos, s);
                rot = Quaternion.Slerp(_fromRot, rot, s);
                _cam.fieldOfView = Mathf.Lerp(_fromFov, _fov, s);
            }
            else _cam.fieldOfView = _fov;

            transform.SetPositionAndRotation(pos, rot);
        }

        void ComputePose(float dt, out Vector3 pos, out Quaternion rot)
        {
            var m = modes[(int)_mode];

            // Heading and height are smoothed every frame (even in attached modes) so switching back is seamless.
            var chase = modes[(int)(m.attached ? CameraMode.ChaseFar : _mode)];
            _yaw = Mathf.LerpAngle(_yaw, target.eulerAngles.y, 1f - Mathf.Exp(-chase.headingSmoothing * dt));
            _y = Mathf.Lerp(_y, target.position.y + chase.height * _heightScale, 1f - Mathf.Exp(-heightSmoothing * dt));

            if (m.attached)
            {
                var anchor = _anchors[(int)_mode];
                if (anchor != null) { pos = anchor.position; rot = anchor.rotation; }
                else { pos = target.TransformPoint(m.fallbackLocalOffset); rot = target.rotation; }
                return;
            }

            Vector3 p = target.position;
            Vector3 back = Quaternion.Euler(0f, _yaw, 0f) * Vector3.back * (m.distance * _distScale);
            pos = new Vector3(p.x + back.x, _y, p.z + back.z);
            Vector3 look = p + Vector3.up * (m.lookHeight * _heightScale);
            AvoidClipping(look, ref pos);
            rot = Quaternion.LookRotation(look - pos, Vector3.up);
        }

        void AvoidClipping(Vector3 look, ref Vector3 pos)
        {
            Vector3 dir = pos - look;
            float dist = dir.magnitude;
            if (dist > 0.01f)
            {
                dir /= dist;
                if (CastIgnoringTarget(look, dir, dist + 0.2f, out RaycastHit hit))
                    pos = look + dir * Mathf.Max(0.6f, hit.distance - 0.25f);
            }
            if (CastIgnoringTarget(pos + Vector3.up * 2f, Vector3.down, 4f, out RaycastHit ground))
                pos.y = Mathf.Max(pos.y, ground.point.y + groundClearance);
        }

        bool CastIgnoringTarget(Vector3 origin, Vector3 dir, float distance, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
            best = default;
            float nearest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = _hits[i];
                if (target != null && h.collider.transform.IsChildOf(target)) continue;
                if (h.distance < nearest) { nearest = h.distance; best = h; found = true; }
            }
            return found;
        }
    }
}
