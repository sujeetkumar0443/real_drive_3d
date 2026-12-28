using System.Globalization;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The driving screen (prefab "GameplayHud"): coins, timer, passenger card, mission banner, route arrow, minimap, camera / lights / horn pads, steering pads, indicators, digital speedometer and the three pedals.
    /// Pure view: it shows what it is told (<see cref="IMissionHud"/> for the mission, <c>SetCoins / SetSpeed / SetControlScheme ...</c> for the rest) and only rewrites a text, a fill or a rotation when the shown value really changed
    /// (cached strings, no LINQ, no Find in Update). The static pads live on the root canvas; everything that changes every frame (speedometer, route arrow, minimap pins) and the texts sit on nested canvases so they never rebuild the pads.
    /// Input is <see cref="HudControls"/>. Layout numbers: <see cref="HudLayout"/> (1920x1080 reference, six corner clusters scaled together by <see cref="DesignFit"/> on wider phones).
    /// </summary>
    public sealed class GameplayHud : MonoBehaviour, IMissionHud
    {
        public const int SortingOrder = 20;                 // below the Pause overlay (60) and the Settings overlay (70)

        // ---- structure
        public Canvas rootCanvas;
        public RectTransform safe, clusterTL, clusterTC, clusterTR, clusterBL, clusterBC, clusterBR;
        public DesignFit fit;
        // ---- pads
        public HudPad pausePad, cameraPad, lightsPad, hornPad, steerLeftPad, steerRightPad, indicatorLeftPad, indicatorRightPad, handbrakePad, brakePad, acceleratorPad;
        public GameObject steerGroup, wheelGroup, tiltGroup, tiltBarGroup;
        public WheelPad wheelPad;
        public HudPad recalibratePad;
        public RectTransform tiltBar, tiltMarker;
        // ---- top
        public TextMeshProUGUI coinsText, timerText, missionText, moodPercent, distanceText, countdownText, dropText;
        public Image moodFace, moodFill, routeArrow, distanceBorder;
        // PROMPT_63: progress ring and plate in place of arrow and distance
        public GameObject zoneObject; public Image zoneRing, zoneIcon, zoneBorder; public TextMeshProUGUI zoneText;
        [SerializeField] Sprite zonePerson, zoneFlag;
        public const string StayText = "STAY IN THE ZONE", BackText = "COME BACK TO THE ZONE";
        public static readonly Color ZoneYellow = new Color32(255, 204, 16, 255), ZoneGreen = new Color32(52, 236, 104, 255), ZoneRed = new Color32(255, 78, 66, 255);
        public UiGradient moodGradient;
        public const float MoodInset = 2f;
        public Image[] stars = new Image[3];
        public GameObject bannerObject, passengerObject, timerObject, routeObject;
        public GameObject[] missionTexts = new GameObject[0];   // the texts of banner, passenger card and timer (all texts are drawn after all pictures, see GameplayHudFactory)
        // ---- speedometer
        public SpeedArc speedArc; public SpeedDigits speedDigits; public Image speedShade, gearBox;
        public TextMeshProUGUI gearText, unitText;
        // ---- other
        public HudMinimapView minimap;
        public ToastView toast;
        [SerializeField] Sprite faceHappy, faceNeutral, faceAngry;
        public float threeStarMood = 85f, twoStarMood = 60f;   // not used: the stars follow StarRating

        public static readonly Color MoodGreen = new Color(0.35f, 0.85f, 0.2f), MoodYellow = new Color(1f, 0.78f, 0.1f), MoodRed = new Color(0.95f, 0.2f, 0.2f);
        public static readonly Color GearGreen = new Color32(30, 192, 84, 255), GearRed = new Color32(226, 48, 44, 255), StarOff = new Color(0.25f, 0.28f, 0.35f, 1f);
        static readonly Color TimerWhite = Color.white, TimerRed = new Color(1f, 0.25f, 0.2f);

        // ---- state (what is currently shown)
        bool _missionMode, _hasTarget, _timerCritical, _zone; int _zoneLook = -1, _borderLook = -1; float _zoneFill = -1f;
        int _coins = -1, _timerSec = int.MinValue, _moodKey = int.MinValue, _speed = -1, _gear = int.MinValue, _distKey = int.MinValue, _countKey = int.MinValue, _stars = -1;
        float _arrowAngle = 9999f, _targetMph, _arcTarget, _arc, _arcVelocity, _nextSpeed, _dropUntil;
        Vector3 _guide; Transform _car;
        string _objective = "";
        static string[] s_percent;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public bool MissionMode => _missionMode;
        public bool HasTarget => _hasTarget;
        public bool ZoneShown => _zone;
        public bool TimerCritical => _timerCritical;
        public int ShownCoins => _coins;
        public int ShownSpeed => _speed;
        public int ShownStars => _stars;
        public void SetCar(Transform car) { _car = car; }

        // ================================================================ mission (IMissionHud)
        public void Show(string title) { SetMissionMode(true); }
        public void Hide() { SetMissionMode(false); }

        /// <summary>true = a taxi level (banner, passenger card, timer, route arrow); false = Free Roam / no mission: those are hidden, coins, pause, minimap and every control stay.</summary>
        public void SetMissionMode(bool on)
        {
            _missionMode = on;
            Active(bannerObject, on); Active(passengerObject, on); Active(timerObject, on);
            foreach (var g in missionTexts) Active(g, on);
            RefreshRouteVisibility();
        }

        void RefreshRouteVisibility()
        {
            bool route = _missionMode && _hasTarget && !_zone, zone = _missionMode && _zone; Active(routeObject, route); if (distanceText != null) Active(distanceText.gameObject, route);
            Active(zoneObject, zone); if (zoneText != null) Active(zoneText.gameObject, zone);
        }

        public void SetZone(bool show, float progress, bool pickup, bool paused)
        {
            if (show != _zone) { _zone = show; RefreshRouteVisibility(); }
            if (!show) return;
            progress = Mathf.Clamp01(progress); if (zoneRing != null && Mathf.Abs(progress - _zoneFill) > 0.002f) { _zoneFill = progress; zoneRing.fillAmount = progress; }
            int look = (pickup ? 0 : 1) + (paused ? 2 : 0); if (look == _zoneLook) return; _zoneLook = look; var c = pickup ? ZoneYellow : ZoneGreen;
            if (zoneRing != null) zoneRing.color = c; if (zoneIcon != null) zoneIcon.sprite = pickup ? zonePerson : zoneFlag; if (zoneBorder != null) zoneBorder.color = paused ? ZoneRed : c;
            if (zoneText != null) { zoneText.SetText(paused ? BackText : StayText); zoneText.color = paused ? ZoneRed : Color.white; }
        }
        public void SetZoneSprites(Sprite person, Sprite flag) { zonePerson = person; zoneFlag = flag; }

        static readonly Vector3[] s_corners = new Vector3[4];
        /// <summary>PROMPT_63: lower edge of the distance plate on the screen (0 = bottom, 1 = top). The pin over the target stays below it. No allocation.</summary>
        public float PinLimit01()
        {
            if (distanceBorder == null) return 1f; var root = distanceBorder.canvas != null ? distanceBorder.canvas.rootCanvas : rootCanvas; if (root == null) return 1f;
            distanceBorder.rectTransform.GetWorldCorners(s_corners); float y = root.transform.InverseTransformPoint(s_corners[0]).y; var r = ((RectTransform)root.transform).rect; return r.height > 1f ? Mathf.InverseLerp(r.yMin, r.yMax, y) : 1f;
        }
        static void Active(GameObject g, bool on) { if (g != null && g.activeSelf != on) g.SetActive(on); }

        public void SetObjective(string text) { text = text ?? ""; if (_objective == text && text.Length > 0) return; _objective = text; RefreshBanner(); }
        public void SetTrip(int index, int count) { }

        public void SetTimer(float secondsLeft)
        {
            int s = HudMath.TimerSeconds(secondsLeft);
            if (s == _timerSec) return;
            _timerSec = s;
            bool crit = s <= HudMath.CriticalSeconds;
            if (timerText != null) { timerText.SetText(HudMath.TimerText(secondsLeft)); if (crit != _timerCritical) timerText.color = crit ? TimerRed : TimerWhite; }
            if (crit != _timerCritical) { _timerCritical = crit; if (!crit && timerText != null) timerText.rectTransform.localScale = Vector3.one; RefreshBanner(); }
        }

        void RefreshBanner()
        {
            if (missionText == null) return;
            string t = HudMath.BannerText(_objective, _timerCritical);
            // PROMPT_78: "PICK UP:" and "DROP TO:" are gold, as in the approved picture
            if (t.StartsWith("PICK UP: ", System.StringComparison.Ordinal) || t.StartsWith("DROP TO: ", System.StringComparison.Ordinal)) t = "<color=#FFC21A>" + t.Substring(0, 8) + "</color>" + t.Substring(8);
            if (missionText.text != t) missionText.SetText(t);
        }

        public void SetMood(float mood, bool active)
        {
            float shown = active ? mood : 100f;
            // PROMPT_82: the same star rule as Level Complete, from the unrounded mood
            int lit = HudMath.StarsFor(Mathf.Clamp(shown, 0f, 100f), RealDrive.Results.StarRating.ThreeStarMood, RealDrive.Results.StarRating.TwoStarMood);
            if (lit != _stars) { _stars = lit; for (int i = 0; i < stars.Length; i++) if (stars[i] != null) stars[i].color = i < lit ? Color.white : StarOff; }
            int key = Mathf.CeilToInt(Mathf.Clamp(shown, 0f, 100f));
            if (key == _moodKey) return;
            _moodKey = key;
            PaintMood(key);
            if (moodPercent != null) moodPercent.SetText(Percent(key));
            if (moodFace != null) moodFace.sprite = FaceSprite(HudMath.FaceFor(key));
        }

        /// <summary>Length and gradient of the mood bar fill (only called when the shown percent changes).</summary>
        public void PaintMood(int percent)
        {
            if (moodFill == null) return;
            bool any = percent > 0;
            if (moodFill.gameObject.activeSelf != any) moodFill.gameObject.SetActive(any);
            var r = moodFill.rectTransform;
            float full = HudLayout.MoodBar.width - MoodInset * 2f, height = HudLayout.MoodBar.height - MoodInset * 2f;
            r.sizeDelta = new Vector2(Mathf.Max(height, full * percent / 100f), r.sizeDelta.y);   // never narrower than its round ends
            HudMath.MoodGradient(percent, out var top, out var bottom);
            if (moodGradient != null) moodGradient.Set(top, bottom);
        }

        public void ShowDrop(float percent)
        {
            if (dropText == null) return;
            dropText.SetText("-" + Mathf.RoundToInt(percent) + "%");
            dropText.gameObject.SetActive(true); _dropUntil = Time.unscaledTime + 1.1f;
        }

        public void SetCountdown(int n)
        {
            if (n == _countKey) return;
            _countKey = n;
            if (countdownText == null) return;
            bool on = n >= 0;
            if (on) countdownText.SetText(n > 0 ? n.ToString(Inv) : "GO");
            Active(countdownText.gameObject, on);
        }

        public void SetTarget(bool hasTarget, Vector3 worldTarget, float metres, bool pickup, Vector3 guide)
        {
            _hasTarget = hasTarget; _guide = guide;
            RefreshRouteVisibility();
            if (hasTarget && _borderLook != (pickup ? 0 : 1)) { _borderLook = pickup ? 0 : 1; if (distanceBorder != null) distanceBorder.color = pickup ? ZoneYellow : ZoneGreen; }
            if (!hasTarget) { _distKey = int.MinValue; _arrowAngle = 9999f; return; }
            int key = HudMath.DistanceKey(metres);
            if (key != _distKey) { _distKey = key; if (distanceText != null) distanceText.SetText(HudMath.DistanceText(metres)); }
            UpdateArrow();
        }

        void UpdateArrow()
        {
            if (!_hasTarget || routeArrow == null || _car == null) return;
            float a = HudMath.ArrowZRotation(HudMath.RelativeBearing(_car.position, _car.eulerAngles.y, _guide));
            if (Mathf.Abs(Mathf.DeltaAngle(a, _arrowAngle)) < 0.5f) return;
            _arrowAngle = a; routeArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, a);
        }

        // ================================================================ everything else
        public void SetCoins(int coins)
        {
            if (coins == _coins) return;
            _coins = coins;
            if (coinsText != null) coinsText.SetText(coins.ToString("N0", Inv));
        }

        /// <summary>The real speed from the vehicle in m/s and the gear (box green with D, red with R when reversing). The digits follow in <see cref="TickSpeed"/>.</summary>
        public void SetSpeed(float metresPerSecond, int gear)
        {
            _targetMph = HudMath.SpeedMph(metresPerSecond); int g = HudMath.IsReverse(gear) ? -1 : 1; if (g == _gear) return;
            _gear = g; if (gearText != null) gearText.SetText(HudMath.GearLetter(g)); if (gearBox != null) gearBox.color = g < 0 ? GearRed : GearGreen;
        }

        /// <summary>Engine speed: 0 at idle, 1 at the limiter.</summary>
        public void SetEngine(float arc01) { _arcTarget = Mathf.Clamp01(arc01); }

        /// <summary>Whole mph on the digits, changed at most 10 times a second so that they do not flicker.</summary>
        public void TickSpeed(float now)
        {
            int s = Mathf.RoundToInt(_targetMph); if (s == _speed || (_speed >= 0 && now < _nextSpeed)) return; _nextSpeed = now + SpeedoMath.SpeedSeconds; ShowSpeed(s);
        }
        void ShowSpeed(int s) { _speed = s; if (speedDigits != null) speedDigits.Value = s; }

        /// <summary>The arc follows the engine smoothly, also when the gear changes. `now` = clock of the blinking. Allocation free.</summary>
        public void TickArc(float dt, float now)
        {
            if (dt <= 0f || speedArc == null) return; _arc = Mathf.SmoothDamp(_arc, _arcTarget, ref _arcVelocity, SpeedoMath.ArcSmooth, Mathf.Infinity, dt); if (Mathf.Abs(_arc - _arcTarget) < 0.0005f) { _arc = _arcTarget; _arcVelocity = 0f; } speedArc.Set(_arc, SpeedoMath.Blink(now));
        }

        /// <summary>Puts digits and arc on the current values at once (still images, tests).</summary>
        public void SnapSpeed() { ShowSpeed(Mathf.RoundToInt(_targetMph)); _arc = _arcTarget; _arcVelocity = 0f; if (speedArc != null) speedArc.Set(_arc, 0f); }
        public void SetControlScheme(ControlScheme scheme)
        {
            var shown = HudMath.EffectiveScheme(scheme);
            Active(steerGroup, shown == ControlScheme.Buttons); Active(wheelGroup, shown == ControlScheme.Wheel); Active(tiltGroup, shown == ControlScheme.Tilt); Active(tiltBarGroup, shown == ControlScheme.Tilt);
        }
        float _tiltShown = float.NaN;
        /// <summary>The marker of the tilt bar, -1 (left end) to 1 (right end).</summary>
        public void SetTiltIndicator(float steer)
        {
            if (tiltMarker == null || Mathf.Abs(steer - _tiltShown) < 0.005f) return;
            _tiltShown = steer;
            tiltMarker.anchoredPosition = new Vector2(Mathf.Clamp(steer, -1f, 1f) * HudLayout.TiltTravel, 0f);
        }
        /// <summary>The number the countdown shows (0 = GO, negative = none).</summary>
        public int Countdown => _countKey;
        public void SetHeadlights(bool on) { if (lightsPad != null) lightsPad.SetOn(on); }
        public void SetIndicatorGlow(bool leftOn, bool rightOn) { if (indicatorLeftPad != null) indicatorLeftPad.SetGlow(leftOn); if (indicatorRightPad != null) indicatorRightPad.SetGlow(rightOn); }
        public void ShowToast(string text) { if (toast != null) toast.Show(text); }
        public void SetMinimap(bool on) { if (minimap != null) Active(minimap.gameObject, on); }

        // ================================================================ per frame (cheap, allocation free)
        void Update()
        {
            TickSpeed(Time.unscaledTime); TickArc(Time.deltaTime, Time.unscaledTime);
            if (_timerCritical && _missionMode && timerText != null)
            {
                float k = 1f + 0.1f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f));   // scale only
                timerText.rectTransform.localScale = new Vector3(k, k, 1f);
            }
            if (_dropUntil > 0f)
            {
                float left = _dropUntil - Time.unscaledTime;
                if (left <= 0f) { _dropUntil = 0f; if (dropText != null) dropText.gameObject.SetActive(false); }
                else if (dropText != null) { var c = dropText.color; c.a = Mathf.Clamp01(left * 2f); dropText.color = c; }
            }
        }

        void LateUpdate() { if (_hasTarget) UpdateArrow(); }

        // ================================================================ helpers
        Sprite FaceSprite(MoodFace f) => f == MoodFace.Happy ? faceHappy : f == MoodFace.Neutral ? faceNeutral : faceAngry;
        public static Color ColourOf(MoodColour c) => c == MoodColour.Green ? MoodGreen : c == MoodColour.Yellow ? MoodYellow : MoodRed;

        static string Percent(int v)
        {
            if (s_percent == null) { s_percent = new string[101]; for (int i = 0; i <= 100; i++) s_percent[i] = i + "%"; }
            return s_percent[Mathf.Clamp(v, 0, 100)];
        }

        public void SetFaceSprites(Sprite happy, Sprite neutral, Sprite angry) { faceHappy = happy; faceNeutral = neutral; faceAngry = angry; }
    }
}
