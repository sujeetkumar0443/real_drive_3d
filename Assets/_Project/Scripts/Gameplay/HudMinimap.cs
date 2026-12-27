using System.Collections.Generic;
using RealDrive.Navigation;
using RealDrive.UI;
using RealDrive.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// The live map of the gameplay HUD (PROMPT_64). A camera behind and above the car looks 50 degrees down on the light map model (<see cref="MapBoxModel"/>) and the route, nothing else: the real city is not drawn again.
    /// It renders into one small texture every <see cref="FrameInterval"/>nd frame, without shadows and post-processing; the pins, icons and the compass of <see cref="HudMinimapView"/> are placed with the same pose in the same frame.
    /// The driving direction is always up; the turning is damped, so it never jumps.
    /// </summary>
    public sealed class HudMinimap : MonoBehaviour, IMinimapView
    {
        /// <summary>Twice the size on the 1920 x 1080 canvas, so four samples make one pixel: smooth edges without MSAA (which costs a copy pass more). Every 3rd frame, so there are as many pixels a second as with 532 x 380 every 2nd frame.</summary>
        public const int TextureWidth = 672, TextureHeight = 480, FrameInterval = 3;
        public const string RoadLayer = "MinimapRoad", BuildingLayer = "MinimapBuilding", OnlyLayer = "MinimapOnly";
        public const float TurnSmooth = 0.12f, JumpDistance = 40f, RouteHalf = 4.6f, RouteBlueHalf = 3.7f, RouteCoreHalf = 1.15f, BehindCar = 3f, PlateSeconds = 0.5f;

        [SerializeField] HudMinimapView view;
        [SerializeField] Color backgroundColour = new Color32(86, 128, 68, 255);

        Camera _cam; RenderTexture _rt; Mesh _route; MeshRenderer _routeRenderer; readonly MapMeshData _data = new MapMeshData(); readonly List<Vector3> _line = new List<Vector3>();
        Vector3 _pos, _shownPos; float _yaw, _shownYaw, _yawSpeed, _lastTime, _nextPlate; bool _have, _shown, _visible = true, _ready, _failed;
        int _routeVersion = -1; NavigationService _nav; DestinationCatalog _places; TimeOfDaySystem _tod; string[] _placeNames; static string[] s_districts;
        static readonly int Along = Shader.PropertyToID("_MapAlong"), Night = Shader.PropertyToID("_MapNight");

        public bool Visible => _visible;
        public Camera MinimapCamera => _cam;
        public RenderTexture Texture => _rt;
        public bool Ready => _ready;
        public HudMinimapView View => view;
        public MapBoxModel Model { get; private set; }

        public void Configure(HudMinimapView v) { view = v; }
        public void Bind(HudMinimapView v) { view = v; }

        void Start() { Setup(); }

        /// <summary>Creates the map model, the camera and the texture. Safe to call twice.</summary>
        public void Setup()
        {
            if (_ready || _failed) return;
            int only = LayerMask.NameToLayer(OnlyLayer); Model = MapBoxModel.Load();
            if (only < 0 || Model == null || Model.material == null) { Debug.LogWarning("[HudMinimap] " + (only < 0 ? "Layer " + OnlyLayer + " is missing (run Real Drive > UI > Build Gameplay HUD)." : "The map model of this world is missing (run Real Drive > Map > Build map box model).") + " The map stays empty."); _failed = true; return; }
            var main = Camera.main; if (main != null) main.cullingMask &= ~(1 << only);   // model and route are for the map camera only

            for (int i = 0; i < Model.pieces.Length; i++) Piece("MapPiece" + i, Model.pieces[i], only);
            _route = new Mesh { name = "MapRoute" }; _route.MarkDynamic(); _routeRenderer = Piece("MapRoute", _route, only); _routeRenderer.enabled = false;

            _rt = new RenderTexture(TextureWidth, TextureHeight, 24, RenderTextureFormat.ARGB32) { name = "MinimapRT", useMipMap = false, antiAliasing = 1, filterMode = FilterMode.Bilinear };
            var go = new GameObject("MinimapCamera"); go.transform.SetParent(transform, false);
            _cam = go.AddComponent<Camera>(); _cam.orthographic = false; _cam.fieldOfView = MapBoxMath.Fov; _cam.aspect = MapBoxMath.Width / MapBoxMath.Height; _cam.nearClipPlane = 50f; _cam.farClipPlane = 420f;
            _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = backgroundColour; _cam.cullingMask = 1 << only;
            _cam.targetTexture = _rt; _cam.allowHDR = false; _cam.allowMSAA = false; _cam.useOcclusionCulling = false; _cam.depth = -50f; _cam.enabled = false;   // rendered by hand
            var data = _cam.GetUniversalAdditionalCameraData();
            data.renderShadows = false; data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None; data.requiresDepthTexture = false; data.requiresColorTexture = false; data.volumeLayerMask = 0;

            _places = DestinationCatalog.Load(); _tod = FindAnyObjectByType<TimeOfDaySystem>(); BindPlaces();
            if (view != null) { view.SetTexture(_rt); if (view.map != null) view.map.color = Color.white; }
            _ready = true;
        }

        MeshRenderer Piece(string name, Mesh mesh, int layer)
        {
            var go = new GameObject(name) { layer = layer }; go.transform.SetParent(transform, false); go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = Model.material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; return r;
        }

        void BindPlaces()
        {
            if (_places == null) return; var all = _places.entries; _placeNames = new string[all.Length]; var at = new List<Vector3>(); var kinds = new List<int>();
            for (int i = 0; i < all.Length; i++)
            {
                _placeNames[i] = (all[i].displayName ?? "").ToUpperInvariant(); var kind = MapPlaces.KindOf(all[i].id); if (all[i].kind != DestinationKind.Landmark || kind == MapPlaceKind.None) continue; at.Add(all[i].buildingCenter); kinds.Add((int)kind);
            }
            if (view != null) view.SetPlaces(at.ToArray(), kinds.ToArray());
        }

        // ------------------------------------------------------------------ IMinimapView
        public void SetMap(MinimapData map) { }   // the old baked texture is not used by the live map
        public void Show() { _visible = true; if (view != null) view.gameObject.SetActive(true); }
        public void Hide() { _visible = false; if (view != null) view.gameObject.SetActive(false); }
        public void SetMarker(int index, bool visible, Vector3 world) { if (view != null) view.SetPin(index, visible, world); }
        public void SetGuide(NavigationService nav) { _nav = nav; }

        public void SetRoute(NavRoute route, int version)
        {
            if (_route == null || version == _routeVersion) return; _routeVersion = version; _route.Clear();
            bool any = BuildRoute(route, _data, _line); _routeRenderer.enabled = any; if (!any) return;
            _route.indexFormat = _data.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16; _route.SetVertices(_data.v); _route.SetColors(_data.c); _route.SetUVs(0, _data.uv); _route.SetTriangles(_data.t, 0, true);
        }

        /// <summary>The blue line of the route with a dark edge and a light core, a little above the roads. False: no route.</summary>
        public static bool BuildRoute(NavRoute route, MapMeshData m, List<Vector3> line)
        {
            m.Clear(); line.Clear(); if (route == null || !route.Valid) return false; var p = route.points; bool heights = route.HasHeights;
            for (int i = 0; i < p.Count; i++) { var q = new Vector3(p[i].x, heights ? Mathf.Max(0f, route.heights[i]) : 0f, p[i].y); if (heights && q.y < 0.3f) q.y = 0f; if (line.Count == 0 || (line[line.Count - 1] - q).sqrMagnitude > 0.04f) line.Add(q); }
            if (line.Count < 2) return false; float y = MapBoxGeometry.YRoute, step = MapBoxGeometry.Layer;
            MapBoxGeometry.Strip(m, line, RouteHalf, y, MapBoxGeometry.RouteEdge, 0f); MapBoxGeometry.Strip(m, line, RouteBlueHalf, y + step, MapBoxGeometry.RouteBlue, 0f); MapBoxGeometry.Strip(m, line, RouteCoreHalf, y + 2f * step, MapBoxGeometry.RouteCore, 0f); return true;
        }

        public void UpdateView(Vector3 playerPos, float yawDeg)
        {
            _pos = playerPos; _yaw = yawDeg; _have = true; if (view == null || !_visible) return;
            var turn = MapBoxMath.Guide(_nav, out float metres); if (turn != MapTurn.None) { view.ShowTurn(turn, metres); _nextPlate = 0f; return; }
            if (view.ShownTurn == MapTurn.None && Time.unscaledTime < _nextPlate) return; _nextPlate = Time.unscaledTime + PlateSeconds; view.ShowPlace(PlaceName(playerPos));
        }

        /// <summary>The place the car is at (its building within 130 m or its stop within 80 m), otherwise the district.</summary>
        public string PlaceName(Vector3 p)
        {
            if (_places != null)
            {
                float best = 1f; int at = -1; var all = _places.entries;
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].kind != DestinationKind.Landmark || _placeNames[i].Length == 0) continue; float a = new Vector2(all[i].buildingCenter.x - p.x, all[i].buildingCenter.z - p.z).magnitude / 130f, b = new Vector2(all[i].drop.x - p.x, all[i].drop.z - p.z).magnitude / 80f, d = Mathf.Min(a, b); if (d < best) { best = d; at = i; }
                }
                if (at >= 0) return _placeNames[at];
            }
            if (s_districts == null) { s_districts = new string[(int)District.Count]; for (int i = 0; i < s_districts.Length; i++) s_districts[i] = DistrictMap.Label((District)i).ToUpperInvariant(); }
            return s_districts[Mathf.Clamp((int)DistrictMap.Of(p.x, p.z), 0, s_districts.Length - 1)];
        }

        // ------------------------------------------------------------------ every 2nd frame
        void LateUpdate()
        {
            if (!_ready || !_visible || !_have || Time.frameCount % FrameInterval != 0) return;
            float dt = Mathf.Min(0.1f, Time.time - _lastTime); _lastTime = Time.time;
            if (!_shown || (_pos - _shownPos).sqrMagnitude > JumpDistance * JumpDistance) { _shown = true; _shownYaw = _yaw; _yawSpeed = 0f; } else if (dt > 0f) _shownYaw = Mathf.SmoothDampAngle(_shownYaw, _yaw, ref _yawSpeed, TurnSmooth, Mathf.Infinity, dt);
            _shownPos = _pos; Pose(_pos, _shownYaw); RenderOnce();
        }

        /// <summary>Puts camera, night light, route start and everything on top of the map on one pose.</summary>
        public void Pose(Vector3 car, float yaw)
        {
            car.y = Mathf.Max(0f, car.y); if (car.y < 1.5f) car.y = 0f;   // bumps of the road do not move the map
            var turn = Quaternion.Euler(0f, yaw, 0f); _cam.transform.SetPositionAndRotation(car + turn * new Vector3(0f, MapBoxMath.CameraHeight, -MapBoxMath.CameraBack), turn * Quaternion.Euler(MapBoxMath.Pitch, 0f, 0f));
            Shader.SetGlobalFloat(Along, _nav != null && _nav.HasTarget ? _nav.Along - BehindCar : 0f); Shader.SetGlobalFloat(Night, _tod != null ? _tod.Darkness01 : 0f); if (view != null) view.UpdateView(car, yaw);
        }

        void RenderOnce()
        {
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = _rt };
            if (RenderPipeline.SupportsRenderRequest(_cam, request)) RenderPipeline.SubmitRenderRequest(_cam, request);
            else _cam.Render();
        }

        void OnDestroy() { if (_rt != null) { _rt.Release(); Destroy(_rt); } if (_route != null) Destroy(_route); }
    }
}