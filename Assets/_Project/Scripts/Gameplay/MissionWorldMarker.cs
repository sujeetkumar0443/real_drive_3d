using RealDrive.Passengers;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>One target for <see cref="MissionWorldMarker.Show"/>.</summary>
    public struct TaxiTarget
    {
        public Vector3 position;        // the existing target point = centre of the box
        public float heading, width;    // driving direction of the lane (yaw), width of the box
        public bool pickup;
        public string sign;             // drop-off: name on the sign (empty = no sign)
        public Vector3 footpath;        // drop-off: where the sign stands
    }

    /// <summary>
    /// PROMPT_63: the taxi target in the 3D world: ONE car-sized box on the lane (yellow = pick-up, green = drop-off) with light walls, corner posts, a beam and the pin above it; at the drop-off also the sign on the footpath.
    /// One object, one shared mesh, one material (<see cref="TaxiMarkerArt"/>), reused for every target; per frame only a few material numbers are written, nothing is allocated.
    /// The stop rules are not here: the box shows the best place, the zone of <see cref="RealDrive.Levels.TaxiJob"/> is still the 8 m circle around its centre.
    /// </summary>
    public sealed class MissionWorldMarker : MonoBehaviour
    {
        public const float AppearSeconds = 0.6f, FlashSeconds = 0.45f, PinFadeSeconds = 0.25f, SignPost = 2.1f, SpotRadius = 1.05f, SignSpotRadius = 0.85f, BobMetres = 0.12f;
        static readonly int SizeId = Shader.PropertyToID("_Size"), LeftId = Shader.PropertyToID("_HeightL"), RightId = Shader.PropertyToID("_HeightR"), FlashId = Shader.PropertyToID("_Flash"), PinId = Shader.PropertyToID("_Pin"), SpotId = Shader.PropertyToID("_Spot"), PostId = Shader.PropertyToID("_Post"), SignFadeId = Shader.PropertyToID("_SignFade");

        MeshRenderer _box; Material _material; WorldPlate _sign; Camera _cam; GameplayHud _hud;
        Vector3 _centre, _signFoot, _spot; float _heading, _width; Vector3 _left, _right; bool _active, _pickup, _hasSign, _hasSpot, _boarding;
        float _appear, _flash, _near = 1f, _nearNow = 1f, _darkness; Vector4 _pinNow;

        public bool Active => _active;
        public bool Pickup => _pickup;
        public bool PinVisible => _active && TaxiMarkerArt.Visible.y > 0.01f;
        public bool SignVisible => _sign != null && _sign.gameObject.activeSelf;
        /// <summary>PROMPT_64: 1 = the place sign with its post and light circle is shown, 0 = faded out (the car stands in the box, where the screen edge would cut it).</summary>
        public float SignFade => _hasSign ? _appear * _nearNow : 0f;
        public bool SpotVisible => _active && _hasSpot;
        public float Heading => _heading;
        public Vector2 Size => new Vector2(_width, TaxiBox.Length);
        public Vector3 Centre => _centre;
        /// <summary>Ground at the back, middle and front, relative to the centre.</summary>
        public Vector3 GroundLeft => _left; public Vector3 GroundRight => _right;
        public float FlashNow => _flash;
        public WorldPlate Sign => _sign;
        /// <summary>The pin on the screen in the last frame: bottom and top as shares of the screen height.</summary>
        public Vector2 PinOnScreen { get; private set; }

        public static MissionWorldMarker Create(Transform parent, GameplayHud hud = null)
        {
            var go = new GameObject("MissionWorldMarker"); if (parent != null) go.transform.SetParent(parent, false);
            var m = go.AddComponent<MissionWorldMarker>(); m._hud = hud; m._material = TaxiMarkerArt.Material;
            var box = new GameObject("TaxiBox"); box.transform.SetParent(go.transform, false); box.AddComponent<MeshFilter>().sharedMesh = TaxiMarkerArt.Mesh; var r = m._box = box.AddComponent<MeshRenderer>(); r.sharedMaterial = m._material; r.sortingOrder = TaxiMarkerArt.BoxOrder;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            var theme = Resources.Load<UITheme>("UITheme"); var sign = new GameObject("DropOffSign"); sign.transform.SetParent(go.transform, false); m._sign = WorldPlate.Build(sign, theme != null ? theme.font : null); sign.SetActive(false);
            r.enabled = false; return m;
        }

        /// <summary>Puts the box on a target and starts showing it. The same target again changes nothing (the box stays while the passenger gets in).</summary>
        public void Show(in TaxiTarget t)
        {
            if (_active && _pickup == t.pickup && (new Vector2(t.position.x, t.position.z) - new Vector2(_centre.x, _centre.z)).sqrMagnitude < 0.01f) return;
            _pickup = t.pickup; _heading = t.heading; _width = Mathf.Clamp(t.width, TaxiBox.MinWidth, TaxiBox.FullWidth); _centre = t.position; _centre.y = TaxiBox.GroundAt(t.position, t.position.y);
            TaxiBox.Heights(_centre, _heading, _width, out _left, out _right); TaxiMarkerArt.SetTarget(_pickup); _box.transform.SetPositionAndRotation(_centre + Vector3.up * TaxiBox.Lift, Quaternion.Euler(0f, _heading, 0f));
            _material.SetVector(SizeId, new Vector4(_width, TaxiBox.Length, TaxiBox.Corner, TaxiBox.Margin)); _material.SetVector(LeftId, _left); _material.SetVector(RightId, _right);
            _hasSign = !_pickup && !string.IsNullOrEmpty(t.sign); _hasSpot = false; _boarding = false; if (_hasSign) { _signFoot = t.footpath; _signFoot.y = TaxiBox.GroundAt(t.footpath, _centre.y); _sign.Set(t.sign.ToUpperInvariant(), "DROP OFF HERE", true); }
            _material.SetVector(PostId, _hasSign ? new Vector4(_signFoot.x, _signFoot.y, _signFoot.z, SignPost) : Vector4.zero); SetSpot(_hasSign, _signFoot, SignSpotRadius);
            _active = true; _appear = 0f; _flash = 0f; _near = _nearNow = 1f; _box.enabled = true; Refresh(0f);
        }

        public void Hide()
        {
            _active = false; _hasSpot = _hasSign = false; if (_box != null) _box.enabled = false; if (_sign != null && _sign.gameObject.activeSelf) _sign.gameObject.SetActive(false);
        }

        /// <summary>The yellow circle under the waiting passenger (off when they start to walk). At the drop-off the circle belongs to the sign.</summary>
        public void SetPassenger(bool waiting, Vector3 feet) { if (_active && _pickup && (waiting != _hasSpot || waiting && (feet - _spot).sqrMagnitude > 0.0001f)) SetSpot(waiting, feet, SpotRadius); }

        void SetSpot(bool on, Vector3 at, float radius) { _hasSpot = on; _spot = at; if (_material != null) _material.SetVector(SpotId, on ? new Vector4(at.x, at.y + 0.04f, at.z, radius) : Vector4.zero); }

        /// <summary>Once per frame from the level: where the car is, whether the stop is running (the pin is gone then), how dark it is (0 = day, 1 = night).</summary>
        public void SetState(Vector3 car, bool stopping, float darkness) { float dx = car.x - _centre.x, dz = car.z - _centre.z; _boarding = stopping; _near = stopping ? 0f : TaxiBox.PinFade(Mathf.Sqrt(dx * dx + dz * dz)); _darkness = darkness; }

        /// <summary>The car reached the zone: the border flashes white once.</summary>
        public void Flash() { _flash = 1f; }

        void LateUpdate() { if (_active) Refresh(Time.deltaTime); }

        /// <summary>One frame: fades, pin, sign (also called by the tests, which run no frames).</summary>
        public void Refresh(float dt)
        {
            if (!_active || _material == null) return; if (_cam == null) _cam = Camera.main;
            _appear = Mathf.MoveTowards(_appear, 1f, dt / AppearSeconds); _flash = Mathf.MoveTowards(_flash, 0f, dt / FlashSeconds); _nearNow = Mathf.MoveTowards(_nearNow, _near, dt / PinFadeSeconds);
            float distance = _cam != null ? Vector3.Distance(_cam.transform.position, _centre) : 0f, box = _appear * TaxiBox.BoxFade(distance), pin = _appear * _nearNow * TaxiBox.PinFarFade(distance); if (_cam == null || !PlacePin()) pin = 0f;
            if (_hasSign) { var post = new Vector4(_signFoot.x, _signFoot.y, _signFoot.z, SignPost); var spot = new Vector4(_signFoot.x, _signFoot.y + 0.04f, _signFoot.z, SignSpotRadius); if (_nearNow <= 0.004f) { post = spot = Vector4.zero; } _material.SetVector(PostId, post); _material.SetVector(SpotId, spot); }
            _material.SetFloat(FlashId, _flash); _material.SetFloat(SignFadeId, _hasSign ? _nearNow : 1f); _material.SetVector(PinId, _pinNow); TaxiMarkerArt.SetVisible(box, pin, Mathf.Lerp(1f, 0.45f, _darkness));
            bool sign = _hasSign && (_nearNow > 0.004f || _near > 0f); if (sign != _sign.gameObject.activeSelf) _sign.gameObject.SetActive(sign);
            if (sign) { float d = _cam != null ? Vector3.Distance(_cam.transform.position, _signFoot) : 0f; _sign.Face(_signFoot + Vector3.up * SignPost, _cam, _appear * _nearNow * Mathf.InverseLerp(85f, 65f, d)); }
        }

        /// <summary>The pin above the box, in the plane of the target: its size and height are chosen on the screen, so it never reaches the distance plate.</summary>
        bool PlacePin()
        {
            var c = _cam.transform; Vector3 forward = c.forward, up = c.up, right = c.right, eye = c.position, ground = _centre - eye; float depth = Vector3.Dot(ground, forward); if (depth < 1f) return false;
            float half = depth * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad), lift = Vector3.Dot(Vector3.up, up); float At(float metres) => 0.5f + 0.5f * (Vector3.Dot(ground, up) + metres * lift) / half;
            float bob = BobMetres * (1f + Mathf.Sin(Time.time * 2.4f)), limit = _hud != null ? _hud.PinLimit01() : 1f; if (!TaxiBox.PinFit(At(0.4f + bob), At(Mathf.Lerp(2.2f, 6.5f, Mathf.InverseLerp(25f, 120f, depth)) + bob), TaxiBox.PinShare(depth), limit, out float bottom, out float height)) return false;
            Vector3 foot = eye + forward * depth + right * Vector3.Dot(ground, right) + up * ((bottom - 0.5f) * 2f * half); _pinNow = new Vector4(foot.x, foot.y, foot.z, height * 2f * half); PinOnScreen = new Vector2(bottom, bottom + height); return true;
        }
    }
}