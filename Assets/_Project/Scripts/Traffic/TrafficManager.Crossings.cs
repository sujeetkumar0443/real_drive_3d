using System;
using System.Collections.Generic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>PROMPT_58: zebra crossings. Cars stop before the stripes while people are on them, and people only get the word to go when no car would have to brake hard.</summary>
    public sealed partial class TrafficManager : ICrossingTraffic
    {
        [SerializeField] PedestrianCrossings crossings;
        public PedestrianCrossings Crossings => crossings;
        public void SetCrossings(PedestrianCrossings c) { crossings = c; }

        /// <summary>The bumper stops this far before the middle line of the stripes (they are 2.2 m wide).</summary>
        public const float StripeGap = 2.2f;
        const float KindBrake = 2.5f, MostBusy = 12f, Pause = 7f, Companions = 1.5f, CarPatience = 6f, CarTurn = 8f, LostGreen = 24f;
        int[] _people = Array.Empty<int>(); float[] _busySince, _freeSince, _carsUntil; int _peopleTotal;
        List<(int crossing, float s)>[] _cutsOf;       // per lane, null when no stripes
        int[][] _before;                               // per lane with stripes: the lanes that lead into it

        void PrepareCrossings()
        {
            int n = crossings != null ? crossings.crossings.Length : 0; _people = new int[n]; _busySince = new float[n]; _freeSince = new float[n]; _carsUntil = new float[n]; _peopleTotal = 0; for (int i = 0; i < n; i++) _freeSince[i] = -99f;
            _cutsOf = new List<(int, float)>[graph.lanes.Length]; _before = new int[graph.lanes.Length][];
            for (int i = 0; i < n; i++) foreach (var c in crossings.crossings[i].cuts) { if (_cutsOf[c.lane] == null) _cutsOf[c.lane] = new List<(int, float)>(2); _cutsOf[c.lane].Add((i, c.s)); }
            for (int l = 0; l < _cutsOf.Length; l++) { if (_cutsOf[l] == null) continue; var list = new List<int>(); foreach (var o in graph.lanes) if (o.next != null && Array.IndexOf(o.next, l) >= 0) list.Add(o.id); _before[l] = list.ToArray(); }
            CrossingControl.Traffic = this;
        }

        public int PeopleOn(int crossing) => _people[crossing];

        public void AddPeople(int crossing, int change)
        {
            if (crossing < 0 || crossing >= _people.Length) return;
            int was = _people[crossing], now = Mathf.Max(0, was + change); _people[crossing] = now; _peopleTotal += now - was;
            if (was == 0 && now > 0) _busySince[crossing] = Now; else if (was > 0 && now == 0) _freeSince[crossing] = Now;
        }

        public bool MayStep(int crossing)
        {
            if (crossing < 0 || crossing >= _people.Length) return false;
            if (Now < _carsUntil[crossing]) return false;
            var c = crossings.crossings[crossing]; if (c.junction >= 0 && c.junction == _playerSignal && c.phase == _playerPhase) return false;
            if (c.junction >= 0 && c.junction == _queueAt && _playerQueues > PlayerQueue && _playerQueues < LongestHold) return false;      // he has queued here long enough
            // the light is about to turn green for the player: nobody new starts in front of him
            if (c.junction >= 0 && c.phase >= 0 && graph.junctions[c.junction].signalised) { var cy = _cycles[c.junction]; if (cy.ColourFor(c.phase, Now) != SignalColour.Red || cy.ColourFor(c.phase, Now + Mathf.Clamp(c.Length / 1.45f - 1f, 5f, 11f)) != SignalColour.Red) return false; }
            if (_people[crossing] > 0) { float busy = Now - _busySince[crossing]; if (busy < Companions) return true; if (busy > MostBusy) return false; }
            else if (Now - _freeSince[crossing] < (c.phase >= 0 ? 2.5f * Pause : Pause)) return false;                                      // the waiting cars go first
            foreach (var cut in c.cuts)
            {
                if (!CarsClear(cut.lane, cut.s, 0f, false)) return false;
                foreach (int l in _before[cut.lane])
                {
                    var from = graph.lanes[l]; if (!CarsClear(l, from.Length + cut.s, 0f, true, cut.lane)) return false;
                }
            }
            return true;
        }

        /// <summary>No car on this lane is on the stripes or would have to brake harder than in comfort for them (`at` = the stripes, measured along this lane).</summary>
        bool CarsClear(int lane, float at, float margin, bool leadsTo, int target = -1)
        {
            var list = _laneCars[lane];
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i]; if (leadsTo && o.nextLane != target) continue;
                float d = at - o.s - o.frontOffset;                                                       // bumper to the middle of the stripes
                if (d < StripeGap) { if (at - o.s + o.HalfLength > -StripeGap) return false; continue; }      // on the stripes; or already past them
                if (graph.lanes[target >= 0 ? target : lane].isConnector && o.reservedJunction >= 0 && o.reservedJunction == graph.lanes[target >= 0 ? target : lane].junction && o.v > 0.5f) return false;      // already on its way through the junction
                if (d - StripeGap < o.v * 1f + o.v * o.v / (2f * KindBrake) + margin) return false;
            }
            return true;
        }

        /// <summary>Somebody walks where this way through the junction runs over a zebra: stay behind the line.</summary>
        bool PeopleOnWay(int connector)
        {
            if (_peopleTotal == 0) return false; var cuts = _cutsOf[connector]; if (cuts != null) foreach (var c in cuts) if (_people[c.crossing] > 0) return true; return false;
        }

        /// <summary>A car that has waited long enough gets the next turn: nobody new steps on the stripes of its way for a while.</summary>
        void CarsTurn(int connector) { foreach (var c in _cutsOf[connector]) _carsUntil[c.crossing] = Now + CarTurn; }

        /// <summary>Metres from the front bumper to the stop before the next stripes with people on them (this lane and the next); 1e9 = none.</summary>
        float PeopleGap(TrafficCar car, Lane lane, float front)
        {
            if (_peopleTotal == 0) return 1e9f; float best = 1e9f, nose = car.s + front;
            var cuts = _cutsOf[car.lane]; if (cuts != null) foreach (var c in cuts) if (_people[c.crossing] > 0 && c.s - nose > 0.3f) best = Mathf.Min(best, c.s - StripeGap - nose);
            if (car.nextLane >= 0 && (cuts = _cutsOf[car.nextLane]) != null) foreach (var c in cuts) if (_people[c.crossing] > 0 && lane.Length + c.s - nose > 0.3f) best = Mathf.Min(best, lane.Length + c.s - StripeGap - nose);
            return best < 1e8f ? Mathf.Max(0f, best) : best;
        }
    }
}
