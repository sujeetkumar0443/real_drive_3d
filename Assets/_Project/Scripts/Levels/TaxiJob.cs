using UnityEngine;

namespace RealDrive.Levels
{
    public enum JobPhase { ToPickup, Boarding, Riding, Finished, Failed }
    public enum FailReason { None, TimeOut, MoodZero }

    /// <summary>What the job needs each frame (filled by the level manager from the player car).</summary>
    public struct JobContext
    {
        public Vector3 position;
        public float speedKmh;
    }

    /// <summary>
    /// The taxi flow of one level: for each trip go to the pickup, stop in its zone (speed under the limit for 1 s), board (1.5 s), ride to the drop-off with the mood active, stop in the drop zone.
    /// The time limit is per trip (it starts when the trip starts, after the previous drop-off). Pure logic, tested with simulated input.
    /// </summary>
    public sealed class TaxiJob
    {
        readonly LevelDefinition _def;
        readonly MoodSettings _s;
        public PassengerMood Mood { get; }
        public JobPhase Phase { get; private set; } = JobPhase.ToPickup;
        public FailReason Failure { get; private set; }
        public int TripIndex { get; private set; }
        public int TripCount => _def.trips.Length;
        public float TotalTime { get; private set; }
        public float TripTime { get; private set; }
        public float TotalLimit { get; private set; }
        public float AverageMood { get; private set; }
        public bool Succeeded => Phase == JobPhase.Finished;
        public bool Ended => Phase == JobPhase.Finished || Phase == JobPhase.Failed;
        /// <summary>Set for one frame when a new phase begins (for sounds / marker refresh).</summary>
        public bool PhaseChanged { get; set; }
        /// <summary>True while boarding is paused because the car left the ring or is moving.</summary>
        public bool BoardingPaused { get; private set; }
        /// <summary>0..1 progress of the boarding bar (0 outside the Boarding phase).</summary>
        public float BoardProgress => Phase == JobPhase.Boarding && _s.boardingSeconds > 0f ? Mathf.Clamp01(1f - _boardLeft / _s.boardingSeconds) : 0f;
        /// <summary>Set for one frame when a trip was completed (the drop-off stop was reached); the owner clears it.</summary>
        public bool TripJustCompleted { get; set; }

        float _stopHeld, _boardLeft, _moodSum, _bonus;
        int _completed;
        bool _failedRiding;

        public TaxiJob(LevelDefinition def, MoodSettings settings)
        {
            _def = def; _s = settings; Mood = new PassengerMood(settings);
            foreach (var t in def.trips) TotalLimit += t.timeLimit;
            if (def.trips.Length == 0) Phase = JobPhase.Finished;
        }

        public TripDefinition Trip => _def.trips[Mathf.Min(TripIndex, _def.trips.Length - 1)];
        public float TripLimit => Trip.timeLimit + _bonus;
        public int CompletedTrips => _completed;
        public float MoodSum => _moodSum;
        /// <summary>The job was lost while a passenger was on board (mood or time); false when it was lost on the way to the pickup.</summary>
        public bool FailedWhileRiding => _failedRiding;
        public float TripTimeLeft => Mathf.Max(0f, TripLimit - TripTime);
        public float StopHeld => _stopHeld;
        public string Objective => Phase == JobPhase.ToPickup ? "Pick up the passenger" : Phase == JobPhase.Boarding ? "Passenger boarding..." : Phase == JobPhase.Riding ? (string.IsNullOrEmpty(Trip.destinationName) ? "Drop at the destination" : "Drop to: " + Trip.destinationName) : "";

        /// <summary>The position the marker/arrow points at (pickup before boarding, drop-off while riding).</summary>
        public bool TryGetTarget(out Vector3 position, out bool isPickup)
        {
            isPickup = Phase == JobPhase.ToPickup || Phase == JobPhase.Boarding;
            position = isPickup ? Trip.pickup : Trip.drop;
            return Phase == JobPhase.ToPickup || Phase == JobPhase.Riding;
        }

        /// <summary>PROMPT_63: the place of the box on the road. The same as <see cref="TryGetTarget"/>, but it stays while the passenger gets in (arrow and route do not use this).</summary>
        public bool TryGetZone(out Vector3 position, out bool isPickup) => TryGetTarget(out position, out isPickup) || Phase == JobPhase.Boarding;

        /// <summary>0..1 of the stop at the drop-off (0 outside the ride): the green ring of the HUD.</summary>
        public float DropProgress => Phase == JobPhase.Riding && _s.stopSeconds > 0f ? Mathf.Clamp01(_stopHeld / _s.stopSeconds) : 0f;

        /// <summary>PROMPT_63: the banner of the HUD: PICK UP: GRACE, GRACE IS GETTING IN, DROP TO: RECYCLING POINT. Without a name the old texts.</summary>
        public static string Banner(JobPhase phase, string passenger, string place)
        {
            bool known = !string.IsNullOrEmpty(passenger);
            switch (phase)
            {
                case JobPhase.ToPickup: return known ? "PICK UP: " + passenger.ToUpperInvariant() : "PICK UP THE PASSENGER";
                case JobPhase.Boarding: return (known ? passenger.ToUpperInvariant() : "PASSENGER") + " IS GETTING IN";
                case JobPhase.Riding: return string.IsNullOrEmpty(place) ? "DRIVE TO THE DROP-OFF" : "DROP TO: " + place.ToUpperInvariant();
                default: return "";
            }
        }

        static float Flat(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }

        /// <param name="offRoad">True when the car is off the road (grass/sidewalk); only matters while riding.</param>
        public void Tick(float dt, in JobContext ctx, bool offRoad, float time)
        {
            if (Ended) return;
            TotalTime += dt; TripTime += dt;

            switch (Phase)
            {
                case JobPhase.ToPickup:
                    if (StoppedIn(dt, ctx, Trip.pickup)) { _boardLeft = _s.boardingSeconds; BoardingPaused = false; Phase = JobPhase.Boarding; PhaseChanged = true; _stopHeld = 0f; }
                    break;
                case JobPhase.Boarding:
                    // Boarding only runs while the car stands still in the ring; if it drives off, boarding pauses and the passenger waits.
                    BoardingPaused = !(Flat(ctx.position, Trip.pickup) <= _s.stopZoneRadius && ctx.speedKmh < _s.stopSpeedKmh);
                    if (!BoardingPaused) _boardLeft -= dt;
                    if (_boardLeft <= 0f) { Mood.Reset(); Phase = JobPhase.Riding; PhaseChanged = true; _stopHeld = 0f; }
                    break;
                case JobPhase.Riding:
                    Mood.Tick(dt, ctx.speedKmh / 3.6f, offRoad, time);
                    if (Mood.Depleted) { Fail(FailReason.MoodZero); return; }
                    if (StoppedIn(dt, ctx, Trip.drop)) { CompleteTrip(); return; }
                    break;
            }
            if (Ended) return;
            if (TripTime >= TripLimit) Fail(FailReason.TimeOut);
        }

        bool StoppedIn(float dt, in JobContext ctx, Vector3 zone)
        {
            bool ok = Flat(ctx.position, zone) <= _s.stopZoneRadius && ctx.speedKmh < _s.stopSpeedKmh;
            _stopHeld = ok ? _stopHeld + dt : 0f;
            return _stopHeld >= _s.stopSeconds;
        }

        void CompleteTrip()
        {
            _moodSum += Mood.Value; _completed++; _stopHeld = 0f;
            AverageMood = _moodSum / _completed;
            TripJustCompleted = true; BoardingPaused = false;
            TripIndex++; TripTime = 0f; PhaseChanged = true;
            Phase = TripIndex >= _def.trips.Length ? JobPhase.Finished : JobPhase.ToPickup;
        }

        void Fail(FailReason r) { _failedRiding = Phase == JobPhase.Riding; Phase = JobPhase.Failed; Failure = r; PhaseChanged = true; }

        /// <summary>Continue after the ad: picks the level up again at the trip it was lost in (earlier deliveries and the clock are kept), adds `bonusSeconds` to this trip's limit and gives the passenger a fresh 100% mood.</summary>
        public void Restore(LevelResume r, float bonusSeconds)
        {
            if (r == null || _def.trips.Length == 0) return;
            TripIndex = Mathf.Clamp(r.tripIndex, 0, _def.trips.Length - 1); TripTime = r.tripTime; TotalTime = r.totalTime; _moodSum = r.moodSum; _completed = r.completedTrips;
            AverageMood = _completed > 0 ? _moodSum / _completed : 0f;
            _bonus = Mathf.Max(0f, bonusSeconds); _stopHeld = 0f; _failedRiding = false; Failure = FailReason.None;
            Mood.Reset();
            Phase = r.riding ? JobPhase.Riding : JobPhase.ToPickup; PhaseChanged = true;
        }

        /// <summary>A snapshot for <see cref="Restore"/>; call it after the job failed (the car's pose comes from the caller).</summary>
        public LevelResume Snapshot(int levelNumber, Vector3 position, float headingDeg) => new LevelResume
        {
            levelNumber = levelNumber, tripIndex = TripIndex, completedTrips = _completed, riding = _failedRiding, tripTime = TripTime, totalTime = TotalTime, moodSum = _moodSum, position = position, headingDeg = headingDeg
        };

        /// <summary>Debug (F6): finishes the current trip at 100% mood.</summary>
        public void ForceCompleteTrip()
        {
            if (Ended) return;
            Mood.Reset(); CompleteTrip();
        }
    }
}
