using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The map box of the HUD (PROMPT_64): the picture of the map camera with its corners cut, and over it, as normal HUD pictures, car arrow, target pins, round place icons, frame, plate and compass.
    /// It gets the pose the picture was made with, so everything lies exactly on the map. Allocation free, except when the text of the plate really changes. The camera side is <c>HudMinimap</c> (Gameplay assembly).
    /// </summary>
    public sealed class HudMinimapView : MonoBehaviour
    {
        public const int MaxPlaces = 4;
        public RawImage map;
        public Image playerArrow, frame, plate, compass, compassNeedle, turnIcon;
        public Image[] pins = new Image[2];          // 0 pickup, 1 drop-off
        public Image[] placeIcons = new Image[MaxPlaces];
        public TextMeshProUGUI turnText, placeText;
        [Tooltip("The texts of the plate; they are drawn on the text canvas.")] public GameObject plateTexts;
        [SerializeField] Sprite turnRight, turnStraight;
        [SerializeField] Sprite[] placeSprites = new Sprite[0];

        readonly bool[] _on = new bool[2]; readonly Vector3[] _world = new Vector3[2]; readonly Vector2[] _tip = new Vector2[2];
        Vector3[] _places = new Vector3[0]; int[] _kinds = new int[0];
        readonly int[] _pick = new int[MaxPlaces]; readonly float[] _pickDistance = new float[MaxPlaces]; readonly Vector2[] _pickAt = new Vector2[MaxPlaces];
        MapTurn _turn = (MapTurn)(-1); int _distKey = int.MinValue; string _place;

        public MapTurn ShownTurn => _turn;
        public string ShownPlace => _place;
        public Vector2 PinTip(int slot) => _tip[slot];
        public int PlacesShown { get; private set; }
        public void SetSprites(Sprite right, Sprite straight, Sprite[] places) { turnRight = right; turnStraight = straight; placeSprites = places; }
        public void SetTexture(Texture t) { if (map != null) map.texture = t; }

        void OnEnable() { if (plateTexts != null) plateTexts.SetActive(true); }
        void OnDisable() { if (plateTexts != null) plateTexts.SetActive(false); }
        static void Active(Component c, bool on) { if (c != null && c.gameObject.activeSelf != on) c.gameObject.SetActive(on); }

        public void SetPin(int slot, bool visible, Vector3 world)
        {
            if (slot < 0 || slot > 1) return;
            _on[slot] = visible; _world[slot] = world; if (!visible) Active(pins[slot], false);
        }

        /// <summary>The places that can get an icon (positions and MapPlaceKind).</summary>
        public void SetPlaces(Vector3[] positions, int[] kinds) { _places = positions; _kinds = kinds; }

        // ------------------------------------------------------------------ plate
        /// <summary>Next turn and the way to it, or straight on and the way to the target.</summary>
        public void ShowTurn(MapTurn turn, float metres)
        {
            if (turn == MapTurn.None) { ShowPlace(_place); return; }
            if (turn != _turn)
            {
                _turn = turn; if (turnIcon != null) { turnIcon.sprite = turn == MapTurn.Straight ? turnStraight : turnRight; turnIcon.rectTransform.localScale = new Vector3(turn == MapTurn.Left ? -1f : 1f, 1f, 1f); }
                Active(turnIcon, true); Active(turnText, true); Active(placeText, false);
            }
            int key = HudMath.DistanceKey(metres); if (key == _distKey) return; _distKey = key; if (turnText != null) turnText.SetText(HudMath.DistanceText(metres));
        }

        /// <summary>No route: the name of the place or district the car is at.</summary>
        public void ShowPlace(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "FREE ROAM";
            if (_turn != MapTurn.None) { _turn = MapTurn.None; Active(turnIcon, false); Active(turnText, false); Active(placeText, true); }
            if (_place == name) return; _place = name; if (placeText != null) placeText.SetText(name);
        }

        // ------------------------------------------------------------------ everything that lies on the map
        public void UpdateView(Vector3 car, float yaw)
        {
            if (compassNeedle != null) compassNeedle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, MapBoxMath.NeedleZ(yaw));
            for (int i = 0; i < 2; i++)
            {
                if (pins[i] == null || !_on[i]) continue;
                _tip[i] = MapBoxMath.Pin(car, yaw, _world[i], out _); Active(pins[i], true); pins[i].rectTransform.anchoredPosition = _tip[i];
            }
            UpdatePlaces(car, yaw);
        }

        void UpdatePlaces(Vector3 car, float yaw)
        {
            int n = 0;
            for (int i = 0; i < _places.Length; i++)
            {
                float dx = _places[i].x - car.x, dz = _places[i].z - car.z, d = dx * dx + dz * dz; if (d > 260f * 260f || !MapBoxMath.Project(car, yaw, _places[i], out var p) || !Free(p)) continue;
                bool hidden = false; for (int k = 0; k < n && !hidden; k++) hidden = _pickDistance[k] <= d && (p - _pickAt[k]).sqrMagnitude < 30f * 30f; if (hidden) continue;
                int at = n; while (at > 0 && _pickDistance[at - 1] > d) at--; if (at >= MaxPlaces) continue; if (n < MaxPlaces) n++;
                for (int k = n - 1; k > at; k--) { _pick[k] = _pick[k - 1]; _pickDistance[k] = _pickDistance[k - 1]; _pickAt[k] = _pickAt[k - 1]; } _pick[at] = i; _pickDistance[at] = d; _pickAt[at] = p;
            }
            PlacesShown = n;
            for (int k = 0; k < MaxPlaces; k++)
            {
                var icon = placeIcons[k]; if (icon == null) continue; Active(icon, k < n); if (k >= n) continue;
                int kind = _kinds[_pick[k]]; if (kind >= 0 && kind < placeSprites.Length && icon.sprite != placeSprites[kind]) icon.sprite = placeSprites[kind]; icon.rectTransform.anchoredPosition = _pickAt[k];
            }
        }

        /// <summary>An icon may be here: on the picture, not over the car, a pin, the plate or the compass.</summary>
        bool Free(Vector2 p)
        {
            if (Mathf.Abs(p.x) > 148f || p.y > 100f || p.y < -98f || Mathf.Abs(p.x) + Mathf.Abs(p.y) > 228f) return false;
            if (Mathf.Abs(p.x) < 52f && p.y > -56f && p.y < 38f) return false; if (Mathf.Abs(p.x) < 120f && p.y < -76f) return false; if (p.x > 112f && p.y > 64f) return false;
            for (int i = 0; i < 2; i++) if (_on[i] && Mathf.Abs(p.x - _tip[i].x) < 32f && p.y > _tip[i].y - 22f && p.y < _tip[i].y + 58f) return false; return true;
        }
    }
}