using RealDrive.Navigation;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Corner minimap built from a pre-baked road texture (see MinimapBaker) plus UI icons: the map rotates with the car (tap the map for north-up), a route layer, the player arrow,
    /// pickup (yellow) and drop-off (green) markers that turn into edge arrows when outside the view, and a zoom button. Per frame it only moves a few rects (no allocation).
    /// </summary>
    public sealed class MinimapView : MonoBehaviour, IMinimapView
    {
        public const float CloseWindow = 160f, WideWindow = 480f;

        Canvas _canvas;
        RectTransform _viewport, _content;
        RawImage _roads, _route;
        Image _player;
        Image[] _markers = new Image[2];      // 0 pickup, 1 drop-off
        bool[] _markerOn = new bool[2];
        Vector2[] _markerWorld = new Vector2[2];
        Text _zoomLabel;
        MinimapData _map;
        float _viewSize = 195f, _window = CloseWindow;
        bool _northUp;
        int _routeVersion = -1;
        static readonly Color Frame = new Color(0.05f, 0.06f, 0.08f, 0.9f);

        public void Initialize(float sizeUnits = 195f)
        {
            _viewSize = sizeUnits;
            _canvas = UiFactory.CreateCanvas("Minimap", 6, transform);
            var safe = UiFactory.CreateSafeArea(_canvas);
            var frame = UiFactory.CreateImage("Frame", safe, Frame);
            UiFactory.Place(frame.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20, -20), new Vector2(_viewSize + 12, _viewSize + 12));
            var tap = frame.gameObject.AddComponent<Button>(); tap.targetGraphic = frame;
            tap.onClick.AddListener(() => _northUp = !_northUp);

            var vp = UiFactory.CreateRect("Viewport", frame.transform);
            vp.anchorMin = vp.anchorMax = vp.pivot = new Vector2(0.5f, 0.5f); vp.sizeDelta = new Vector2(_viewSize, _viewSize); vp.anchoredPosition = Vector2.zero;
            vp.gameObject.AddComponent<RectMask2D>();
            _viewport = vp;
            _content = UiFactory.CreateRect("Content", vp);
            _content.anchorMin = _content.anchorMax = _content.pivot = new Vector2(0.5f, 0.5f);
            _roads = Raw("Roads", _content); _route = Raw("Route", _content);

            for (int i = 0; i < 2; i++)
            {
                var m = UiFactory.CreateImage("Marker" + i, vp, i == 0 ? UiTheme.MarkerPickup : UiTheme.MarkerDrop);
                m.sprite = UiSprites.Disc; m.raycastTarget = false;
                m.rectTransform.sizeDelta = new Vector2(22, 22);
                _markers[i] = m; m.gameObject.SetActive(false);
            }
            _player = UiFactory.CreateImage("Player", vp, Color.white);
            _player.sprite = UiSprites.Arrow; _player.raycastTarget = false; _player.rectTransform.sizeDelta = new Vector2(26, 26);
            _player.color = new Color(1f, 0.35f, 0.25f, 1f);

            var zoom = UiFactory.CreateButton("Zoom", frame.transform, "+", Vector2.zero, new Vector2(46, 46), ToggleZoom);
            UiFactory.Place(zoom.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-8, 8), new Vector2(46, 46));
            _zoomLabel = zoom.GetComponentInChildren<Text>(); _zoomLabel.fontSize = 32;
            Hide();
        }

        static RawImage Raw(string name, Transform parent)
        {
            var rt = UiFactory.CreateRect(name, parent); UiFactory.Stretch(rt);
            var r = rt.gameObject.AddComponent<RawImage>(); r.raycastTarget = false;
            return r;
        }

        void ToggleZoom() { _window = _window < 300f ? WideWindow : CloseWindow; _zoomLabel.text = _window < 300f ? "+" : "-"; LayoutContent(); }

        public void SetMap(MinimapData map)
        {
            _map = map; _routeVersion = -1;
            _roads.texture = map.roads; _route.texture = map.route;
            LayoutContent();
        }

        void LayoutContent() { if (_map == null) return; float size = 2f * _map.halfSize * (_viewSize / _window); _content.sizeDelta = new Vector2(size, size); }

        public void Show() { if (_canvas != null) _canvas.enabled = true; }
        public void Hide() { if (_canvas != null) _canvas.enabled = false; }
        public bool Visible => _canvas != null && _canvas.enabled;

        /// <summary>World position (x, z) of the pickup (index 0) / drop-off (index 1) marker, or visible=false.</summary>
        public void SetMarker(int index, bool visible, Vector3 world) { _markerOn[index] = visible; _markerWorld[index] = new Vector2(world.x, world.z); if (!visible) _markers[index].gameObject.SetActive(false); }

        /// <summary>Redraws the route layer when the navigation version changed.</summary>
        public void SetRoute(NavRoute route, int version)
        {
            if (_map == null || version == _routeVersion) return;
            _routeVersion = version; _map.DrawRoute(route);
        }

        public void SetGuide(NavigationService nav) { }
        public void UpdateView(Vector3 playerPos, float yawDeg)
        {
            if (_map == null || _canvas == null || !_canvas.enabled) return;
            float k = _viewSize / _window;               // UI units per metre
            float rot = _northUp ? 0f : yawDeg;           // content rotation (CCW) so that the car's heading points up
            float c = Mathf.Cos(rot * Mathf.Deg2Rad), s = Mathf.Sin(rot * Mathf.Deg2Rad);
            Vector2 local = new Vector2(playerPos.x, playerPos.z) * k;
            _content.localRotation = Quaternion.Euler(0f, 0f, rot);
            _content.anchoredPosition = new Vector2(-(local.x * c - local.y * s), -(local.x * s + local.y * c));
            _player.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _northUp ? -yawDeg : 0f);

            float half = _viewSize * 0.5f - 11f;
            for (int i = 0; i < 2; i++)
            {
                if (!_markerOn[i]) continue;
                Vector2 w = _markerWorld[i] * k;
                Vector2 v = new Vector2(w.x * c - w.y * s, w.x * s + w.y * c) + _content.anchoredPosition;   // in viewport coordinates
                var m = _markers[i]; m.gameObject.SetActive(true);
                if (Mathf.Abs(v.x) <= half && Mathf.Abs(v.y) <= half)
                {
                    m.sprite = UiSprites.Disc; m.rectTransform.anchoredPosition = v; m.rectTransform.localRotation = Quaternion.identity;
                }
                else
                {
                    float sc = half / Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y));
                    m.sprite = UiSprites.Arrow; m.rectTransform.anchoredPosition = v * sc;
                    m.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f);
                }
            }
        }
    }
}
