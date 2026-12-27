using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Switches the player's headlights on once when it gets dark (and off once when it is bright again), and on for every car that is put on the road in the dark (drive start, level start, retry).
    /// Edge-triggered, so the driver can still toggle them with L or the HUD button afterwards.
    /// </summary>
    public sealed class NightHeadlightAssist : MonoBehaviour
    {
        [SerializeField] PlayerCarSpawner spawner;
        [SerializeField, Range(0f, 1f)] float onAbove = 0.55f, offBelow = 0.2f;

        ITimeOfDay _time;
        VehicleController _car;
        bool _dark;

        public void Configure(PlayerCarSpawner s, ITimeOfDay time) { Unbind(); spawner = s; _time = time; }

        void OnDestroy() { Unbind(); }
        void Unbind() { if (spawner != null) spawner.CarChanged -= OnCarChanged; _bound = false; _car = null; }
        bool _bound;

        void Update() { Tick(); }

        /// <summary>One look at the clock and the car (public for the tests).</summary>
        public void Tick()
        {
            if (spawner == null) { spawner = FindAnyObjectByType<PlayerCarSpawner>(); _bound = false; }
            if (spawner == null) return;
            if (!_bound) { spawner.CarChanged += OnCarChanged; _bound = true; }
            if (_time == null && !(GameServices.Instance != null && GameServices.Instance.TryGet(out _time))) return;
            Step(spawner.Car);
        }

        /// <summary>The decision itself: the state changes with the light, and a car that was not there before gets the present state.</summary>
        public void Step(VehicleController car)
        {
            if (car == null || _time == null) return;
            bool fresh = car != _car; _car = car;
            float d = _time.Darkness01; bool was = _dark;
            if (!_dark && d > onAbove) _dark = true; else if (_dark && d < offBelow) _dark = false;
            if (_dark != was) car.SetHeadlights(_dark); else if (fresh && _dark) car.SetHeadlights(true);
        }

        // at once, before a caller sets its own state (the developer's car change keeps the switch of the old car)
        void OnCarChanged(VehicleController car) { if (_time != null) Step(car); }
    }
}
