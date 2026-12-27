using RealDrive.Levels;
using RealDrive.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Passengers
{
    /// <summary>
    /// Runs the passengers of one level next to the <see cref="TaxiJob"/>: spawns the waiting passenger of the current trip at its pickup (on the sidewalk), feeds it the job phase, lets it walk away at the drop-off,
    /// shows the small DROPPED OFF toast and cleans everything up on failure / restart. At most two actors exist: the current one and one walking away.
    /// </summary>
    public sealed class PassengerDirector : MonoBehaviour
    {
        public const int FirstLevel = 1, LastLevel = 20;
        public const float ToastSeconds = 1.8f;

        LevelDefinition _def; int _level; TaxiJob _job;
        PassengerActor _current, _leaving;
        int _currentTrip = -1;
        DestinationCatalog _catalog; RoadNetworkData _net;
        CarSeatFit _seat; Transform _seatCar; float _seatSide = float.NaN;
        // toast
        GameObject _toastRoot; CanvasGroup _toastGroup; TextMeshProUGUI _toastText; float _toastLeft; TMP_FontAsset _font;

        public bool HasActor => _current != null || _leaving != null;
        public int ActorCount => (_current != null ? 1 : 0) + (_leaving != null ? 1 : 0);
        public PassengerActor Current => _current;
        public PassengerActor Leaving => _leaving;
        /// <summary>True while a passenger is still walking away after the drop-off (the result screen waits for it, at most <see cref="PassengerFlow.ExitTimeout"/> seconds).</summary>
        public bool ExitInProgress => _leaving != null && !_leaving.ExitDone && _leaving.State == PassengerState.Exiting;
        public bool Available { get; private set; }

        public static bool UsesPassengers(int level) => level >= FirstLevel && level <= LastLevel;

        /// <summary>Starts (or restarts) a level. Returns false when the level has no passenger flow or the passenger prefabs are missing (the caller keeps its placeholder).</summary>
        public bool Begin(LevelDefinition def, int levelNumber, TaxiJob job, RoadNetworkData net, DestinationCatalog catalog)
        {
            Clear();
            _def = def; _level = levelNumber; _job = job; _net = net; _catalog = catalog; _currentTrip = -1;
            Available = def != null && UsesPassengers(levelNumber) && Resources.Load<GameObject>("Passengers/" + PassengerNames.PrefabName(PassengerNames.Slot(levelNumber, 0))) != null;
            return Available;
        }

        /// <summary>Removes every actor and the toast (level failed, restart, new level, destroy).</summary>
        public void Clear()
        {
            if (_current != null) _current.Remove();
            if (_leaving != null) _leaving.Remove();
            _current = _leaving = null; _currentTrip = -1; _seatCar = null; _seatSide = float.NaN;
            if (_toastRoot != null) _toastRoot.SetActive(false);
            _toastLeft = 0f;
        }

        void OnDestroy() { Clear(); if (_toastRoot != null) Destroy(_toastRoot); }

        // ------------------------------------------------------------------ spawn

        /// <summary>The standing point of a trip's passenger: the middle of the sidewalk on the kerb side of the pickup lane.</summary>
        public Vector3 SpawnPoint(in TripDefinition t)
        {
            int seg = -1;
            if (_catalog != null && !string.IsNullOrEmpty(t.pickupId) && _catalog.TryFind(t.pickupId, out var e)) seg = e.roadSegment;
            return PassengerGeometry.SidewalkPoint(t.pickup, t.pickupHeading, PassengerGeometry.KerbOffset(_net, seg));
        }

        Vector3 BuildingTarget(in TripDefinition t)
        {
            if (_catalog != null && !string.IsNullOrEmpty(t.destinationId) && _catalog.TryFind(t.destinationId, out var e)) return e.buildingCenter;
            return Vector3.zero;
        }

        PassengerActor SpawnFor(int trip)
        {
            var t = _def.trips[trip];
            int slot = PassengerNames.Slot(_level, trip);
            var a = PassengerActor.Spawn(slot, SpawnPoint(t), t.pickupHeading, transform);
            if (a != null) { a.PlaceOnGround(); if (a.TagFont != null) _font = a.TagFont; }
            return a;
        }

        // ------------------------------------------------------------------ per frame

        public void Tick(float dt, Transform car)
        {
            if (_job == null || !Available) return;
            if (_toastLeft > 0f) TickToast(dt);

            if (_job.Phase == JobPhase.Failed) { if (HasActor) { Clear(); } return; }
            bool completed = _job.TripJustCompleted;
            int tripOfCurrent = _currentTrip;

            // the passenger of the trip that just ended walks away; the job already moved on to the next trip
            if (completed)
            {
                _job.TripJustCompleted = false;
                if (_current != null && car != null) StartLeaving(car);
            }

            // spawn the passenger of the current trip (waiting at the pickup, or already on board when a lost trip was resumed)
            if (_current == null && !_job.Ended && _job.TripIndex < _def.trips.Length && _job.TripIndex != _currentTrip)
            {
                _current = SpawnFor(_job.TripIndex); _currentTrip = _job.TripIndex;
                if (_current != null && _job.Phase == JobPhase.Riding && car != null) { FitSeat(car, _def.trips[_job.TripIndex]); _current.Tick(0f, JobPhase.Riding, false, 1f, false, car, _seat, Vector3.zero); }
            }

            if (_current != null && car != null)
            {
                var trip = _def.trips[Mathf.Min(_currentTrip, _def.trips.Length - 1)];
                var phase = _job.Phase;
                if (phase == JobPhase.Boarding || phase == JobPhase.Riding) FitSeat(car, trip);
                _current.Tick(dt, phase, false, _job.BoardProgress, _job.BoardingPaused, car, _seat, Vector3.zero);
            }
            if (_leaving != null)
            {
                _leaving.Tick(dt, JobPhase.Riding, false, 1f, false, car, _seat, Vector3.zero);
                if (_leaving.State == PassengerState.Done) { _leaving.Remove(); _leaving = null; }
            }
            _ = tripOfCurrent;
        }

        void StartLeaving(Transform car)
        {
            if (_leaving != null) { _leaving.Remove(); _leaving = null; }   // never more than two
            var trip = _def.trips[Mathf.Clamp(_currentTrip, 0, _def.trips.Length - 1)];
            FitSeat(car, trip);
            _leaving = _current; _current = null;
            _leaving.Tick(0f, JobPhase.Riding, true, 1f, false, car, _seat, BuildingTarget(trip));   // Riding -> Exiting
            ShowToast("DROPPED OFF!");
        }

        /// <summary>The seat is fitted once per car (and kerb side) from the body bounds.</summary>
        void FitSeat(Transform car, in TripDefinition t)
        {
            float side = 1f;
            if (_current != null) { Vector3 d = _current.transform.position - car.position; side = Vector3.Dot(d, car.right) >= 0f ? 1f : -1f; if (_current.Seated) side = _seatSide; }
            if (float.IsNaN(side)) side = 1f;
            if (_seatCar == car && Mathf.Approximately(_seatSide, side)) return;
            _seat = CarSeatFit.For(car, side); _seatCar = car; _seatSide = side;
        }

        // ------------------------------------------------------------------ toast

        void ShowToast(string text)
        {
            if (_toastRoot == null) BuildToast();
            if (_toastRoot == null) return;
            _toastText.text = text; _toastLeft = ToastSeconds; _toastGroup.alpha = 1f; _toastRoot.SetActive(true);
        }

        void TickToast(float dt)
        {
            _toastLeft -= dt;
            if (_toastLeft <= 0f) { _toastRoot.SetActive(false); _toastLeft = 0f; return; }
            _toastGroup.alpha = Mathf.Clamp01(_toastLeft / 0.5f);
        }

        void BuildToast()
        {
            _toastRoot = new GameObject("PassengerToast");
            _toastRoot.transform.SetParent(transform, false);
            var canvas = _toastRoot.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 40;
            var scaler = _toastRoot.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            _toastGroup = _toastRoot.AddComponent<CanvasGroup>(); _toastGroup.interactable = false; _toastGroup.blocksRaycasts = false;
            var pill = new GameObject("Pill"); pill.transform.SetParent(_toastRoot.transform, false);
            var img = pill.AddComponent<Image>(); img.color = new Color(0.1f, 0.5f, 0.25f, 0.9f); img.raycastTarget = false;
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.78f); rt.sizeDelta = new Vector2(380f, 64f);
            var tgo = new GameObject("Text"); tgo.transform.SetParent(pill.transform, false);
            _toastText = tgo.AddComponent<TextMeshProUGUI>(); _toastText.alignment = TextAlignmentOptions.Center; _toastText.fontSize = 32f; _toastText.color = Color.white; _toastText.raycastTarget = false;
            if (_font != null) _toastText.font = _font;
            var trt = _toastText.rectTransform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
        }
    }
}
