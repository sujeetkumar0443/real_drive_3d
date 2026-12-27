using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>A car footprint on the ground: centre, forward (unit), half width and half length.</summary>
    public struct Footprint
    {
        public Vector2 c, f; public float hw, hl;

        public static Footprint Of(Vector2 pos, float yawDeg, float side, float ahead, float width, float length)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            var f = new Vector2(Mathf.Sin(r), Mathf.Cos(r)); var right = new Vector2(f.y, -f.x);
            return new Footprint { c = pos + right * side + f * ahead, f = f, hw = width * 0.5f, hl = length * 0.5f };
        }

        /// <summary>Separating-axis penetration depth of two footprints in metres (0 when they do not touch).</summary>
        public static float Penetration(in Footprint a, in Footprint b)
        {
            float best = float.MaxValue;
            Vector2 d = b.c - a.c;
            for (int k = 0; k < 4; k++)
            {
                Vector2 axis = k == 0 ? a.f : k == 1 ? new Vector2(a.f.y, -a.f.x) : k == 2 ? b.f : new Vector2(b.f.y, -b.f.x);
                float ra = a.hl * Mathf.Abs(Vector2.Dot(a.f, axis)) + a.hw * Mathf.Abs(a.f.y * axis.x - a.f.x * axis.y);
                float rb = b.hl * Mathf.Abs(Vector2.Dot(b.f, axis)) + b.hw * Mathf.Abs(b.f.y * axis.x - b.f.x * axis.y);
                float o = ra + rb - Mathf.Abs(Vector2.Dot(d, axis));
                if (o <= 0f) return 0f;
                best = Mathf.Min(best, o);
            }
            return best;
        }
    }

    /// <summary>
    /// PROMPT_39: measures a stepped traffic run (moving share, stop reasons, long stops, junction queues and throughput, overlaps, crooked and off-lane cars).
    /// Used by the batch diagnostic and by the EditMode tests; it only reads the manager.
    /// </summary>
    public sealed class TrafficProbe
    {
        public const float MovingSpeed = 1f, OverlapDepth = 0.5f, CrookedDeg = 25f, OffLane = 1.5f, LongStop = 20f;

        sealed class Track { public float since = -1f, seen, noRed; public readonly float[] why = new float[(int)StopReason.Count]; public int junction = -1, lane = -1; public bool reported; }
        public struct Stop { public float seconds, unexplained; public StopReason why; public int junction, lane, car; public Vector2 at; }

        readonly TrafficManager _tm;
        readonly Footprint[] _parked;
        readonly Dictionary<TrafficCar, Track> _tracks = new Dictionary<TrafficCar, Track>();
        readonly Dictionary<long, float> _pairs = new Dictionary<long, float>();
        readonly HashSet<long> _now = new HashSet<long>();
        readonly float[] _windowMoving = new float[2];
        readonly HashSet<int> _crooked = new HashSet<int>(), _off = new HashSet<int>();
        readonly float[] _queueSum; readonly int[] _queueMax;
        readonly List<Footprint> _boxes = new List<Footprint>(64);
        float _time, _window;

        public readonly double[] StoppedByReason = new double[(int)StopReason.Count];
        public readonly List<Stop> Stops = new List<Stop>();          // every finished (or still running at the end) stop longer than LongStop
        public readonly List<string> Events = new List<string>();      // first 60 overlap / crooked / off-lane events with place and lane
        public float LongestStop, LongestNotRed; public Stop Longest;
        public double MovingCarSeconds, CarSeconds;
        public float MinSampleShare = 1f, MinWindowShare = 1f;
        public int Samples, OverlapMovingMoving, OverlapMovingParked, CrookedEvents, OffLaneEvents;
        public float MaxStandingOnConnector; public int StandingOnConnectorEvents;

        public float AverageShare => CarSeconds > 0 ? (float)(MovingCarSeconds / CarSeconds) : 0f;

        public TrafficProbe(TrafficManager tm, Footprint[] parked)
        {
            _tm = tm; _parked = parked ?? new Footprint[0];
            _queueSum = new float[tm.Graph.junctions.Length]; _queueMax = new int[tm.Graph.junctions.Length];
        }

        public static Footprint Of(TrafficCar c)
        {
            var box = c.GetComponent<BoxCollider>();
            Vector3 p = c.transform.position;
            float w = box != null ? box.size.x : 1.8f, l = box != null ? box.size.z : 4.4f;
            return Footprint.Of(new Vector2(p.x, p.z), c.yaw, box != null ? box.center.x : 0f, box != null ? box.center.z : 0f, w, l);
        }

        public static float LaneYawError(Lane lane, float s, float yaw)
        {
            Vector2 d = lane.DirectionAt(s);
            return Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg));
        }

        void Note(string what, TrafficCar c)
        {
            if (Events.Count >= 60) return;
            var p = c.transform.position;
            var lane = c.lane >= 0 ? _tm.Graph.lanes[c.lane] : null;
            Events.Add($"t={_time:0.0}s {what} at ({p.x:0},{p.z:0}) car {c.PoolIndex} '{(c.model != null ? c.model.modelId : "?")}' paint {c.PaintIndex} lane {c.lane}{(lane != null && lane.isConnector ? " (connector of junction " + lane.junction + ")" : "")} s={c.s:0.0} v={c.v:0.0} yaw {c.yaw:0}");
        }

        /// <summary>Call every `dt` seconds of simulated time.</summary>
        public void Sample(float dt)
        {
            _time += dt; Samples++;
            var lanes = _tm.Graph.lanes;
            int n = _tm.ActiveCount, moving = 0;
            var queue = new Dictionary<int, int>();
            _boxes.Clear();
            for (int i = 0; i < n; i++) _boxes.Add(Of(_tm.ActiveAt(i)));
            for (int i = 0; i < n; i++)
            {
                var c = _tm.ActiveAt(i);
                var lane = lanes[c.lane];
                if (!_tracks.TryGetValue(c, out var t)) _tracks[c] = t = new Track();
                if (t.seen > 0f && _time - t.seen > dt * 1.5f) Finish(c, t);       // it was removed and came back
                t.seen = _time;
                bool isMoving = c.v > MovingSpeed;
                CarSeconds += dt;
                if (isMoving) { moving++; MovingCarSeconds += dt; Finish(c, t); }
                else
                {
                    StoppedByReason[(int)c.stop] += dt;
                    if (t.since < 0f) t.since = _time - dt;
                    t.why[(int)c.stop] += dt; t.lane = c.lane;
                    if (c.rootStop != StopReason.Red && c.rootStop != StopReason.Yellow) t.noRed += dt;
                    if (lane.junction >= 0) t.junction = lane.junction;
                    if (lane.isConnector && c.v < 0.2f)
                    {
                        float dur = _time - t.since;
                        MaxStandingOnConnector = Mathf.Max(MaxStandingOnConnector, dur);
                        if (dur > 5f && !t.reported) { t.reported = true; StandingOnConnectorEvents++; Note("STANDS on a turn for 5 s (" + c.stop + (c.blocker != null ? $" behind car {c.blocker.PoolIndex} on lane {c.blocker.lane} s={c.blocker.s:0.0} junction {c.reservedJunction}" : "") + ")", c); }
                    }
                    if (!lane.isConnector && lane.junction >= 0 && lane.Length - c.s < 60f) { queue.TryGetValue(lane.junction, out int q); queue[lane.junction] = q + 1; }
                }
                if (!lane.isConnector)
                {
                    int key = c.PoolIndex;
                    if (LaneYawError(lane, c.s, c.yaw) > CrookedDeg) { if (_crooked.Add(key)) { CrookedEvents++; Note("CROOKED " + LaneYawError(lane, c.s, c.yaw).ToString("0") + " deg", c); } }
                    else _crooked.Remove(key);
                    var p = c.transform.position;
                    float off = Vector2.Distance(new Vector2(p.x, p.z), lane.PointAt(c.s));
                    if (off > OffLane) { if (_off.Add(key)) { OffLaneEvents++; Note("OFF LANE " + off.ToString("0.0") + " m", c); } }
                    else _off.Remove(key);
                }
            }
            foreach (var kv in queue) { _queueSum[kv.Key] += kv.Value * dt; _queueMax[kv.Key] = Mathf.Max(_queueMax[kv.Key], kv.Value); }

            _now.Clear();
            for (int i = 0; i < n; i++)
            {
                var a = _tm.ActiveAt(i);
                for (int j = i + 1; j < n; j++)
                {
                    var b = _tm.ActiveAt(j);
                    if ((_boxes[i].c - _boxes[j].c).sqrMagnitude > 49f || Mathf.Abs(a.at.y - b.at.y) > 2.5f) continue;      // (a car on the flyover is not in the one below)
                    float pen = Footprint.Penetration(_boxes[i], _boxes[j]);
                    if (pen <= OverlapDepth) continue;
                    long key = (long)Mathf.Min(a.PoolIndex, b.PoolIndex) * 100000 + Mathf.Max(a.PoolIndex, b.PoolIndex);
                    _now.Add(key);
                    if (!_pairs.ContainsKey(key)) { OverlapMovingMoving++; Note($"OVERLAP {pen:0.0} m with car {b.PoolIndex} on lane {b.lane} v={b.v:0.0}", a); _pairs[key] = _time; }
                }
                for (int p = 0; p < _parked.Length; p++)
                {
                    if ((_boxes[i].c - _parked[p].c).sqrMagnitude > 49f) continue;
                    float pen = Footprint.Penetration(_boxes[i], _parked[p]);
                    if (pen <= OverlapDepth) continue;
                    long key = 10000000000L + (long)a.PoolIndex * 100000 + p;
                    _now.Add(key);
                    if (!_pairs.ContainsKey(key)) { OverlapMovingParked++; Note($"OVERLAP {pen:0.0} m with PARKED car {p}", a); _pairs[key] = _time; }
                }
            }
            var gone = new List<long>();
            foreach (var k in _pairs.Keys) if (!_now.Contains(k)) gone.Add(k);
            foreach (var k in gone) _pairs.Remove(k);

            if (n > 0)
            {
                float share = moving / (float)n;
                MinSampleShare = Mathf.Min(MinSampleShare, share);
                _windowMoving[0] += moving * dt; _windowMoving[1] += n * dt;
            }
            _window += dt;
            if (_window >= 60f - dt * 0.5f)
            {
                if (_windowMoving[1] > 0f) MinWindowShare = Mathf.Min(MinWindowShare, _windowMoving[0] / _windowMoving[1]);
                _window = 0f; _windowMoving[0] = _windowMoving[1] = 0f;
            }
        }

        void Finish(TrafficCar c, Track t)
        {
            if (t.since >= 0f)
            {
                float dur = t.seen - t.since;
                int best = 0; for (int i = 1; i < t.why.Length; i++) if (t.why[i] > t.why[best]) best = i;
                var stop = new Stop { seconds = dur, why = (StopReason)best, junction = t.junction, lane = t.lane, car = c.PoolIndex, unexplained = t.noRed };
                LongestNotRed = Mathf.Max(LongestNotRed, t.noRed);
                if (t.lane >= 0) stop.at = _tm.Graph.lanes[t.lane].PointAt(_tm.Graph.lanes[t.lane].Length);
                if (dur > LongestStop) { LongestStop = dur; Longest = stop; }
                if (dur > LongStop) Stops.Add(stop);
            }
            t.since = -1f; t.noRed = 0f; t.junction = -1; t.reported = false;
            System.Array.Clear(t.why, 0, t.why.Length);
        }

        /// <summary>Closes the stops that are still running.</summary>
        public void End() { foreach (var kv in _tracks) Finish(kv.Key, kv.Value); }

        public void Report(StringBuilder sb, float minutes)
        {
            sb.AppendLine($"moving share: average {AverageShare:P1}, worst 60 s window {MinWindowShare:P1}, worst single sample {MinSampleShare:P1}");
            double stopped = 0; foreach (var v in StoppedByReason) stopped += v;
            sb.Append("stopped car-seconds by reason: ");
            for (int i = 0; i < StoppedByReason.Length; i++) if (StoppedByReason[i] > 0) sb.Append($"{(StopReason)i} {StoppedByReason[i] / System.Math.Max(1e-6, stopped):P1}; ");
            sb.AppendLine($"(total {stopped:0} of {CarSeconds:0} car-seconds)");
            sb.AppendLine($"longest stop: {LongestStop:0.0} s ({Longest.why}, junction {Longest.junction}, lane {Longest.lane}); stops longer than {LongStop:0} s: {Stops.Count}; longest time one car stood for anything but a red light: {LongestNotRed:0.0} s");
            var byKey = new Dictionary<string, int>();
            foreach (var s in Stops) { string k = $"{s.why} junction {s.junction}"; byKey.TryGetValue(k, out int v); byKey[k] = v + 1; }
            var keys = new List<KeyValuePair<string, int>>(byKey); keys.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < keys.Count && i < 8; i++) sb.AppendLine($"    {keys[i].Value} x {keys[i].Key}");
            var ids = new List<int>(); for (int j = 0; j < _queueSum.Length; j++) if (_queueSum[j] > 0f) ids.Add(j);
            ids.Sort((a, b) => _queueSum[b].CompareTo(_queueSum[a]));
            sb.AppendLine("busiest junctions (stopped queue within 60 m: average / max; cars through per minute):");
            for (int i = 0; i < ids.Count && i < 6; i++)
            {
                int j = ids[i]; var info = _tm.Graph.junctions[j];
                sb.AppendLine($"    junction {j} ({info.position.x:0},{info.position.y:0}) degree {info.degree}{(info.signalised ? " signalised" : "")}: queue {_queueSum[j] / _time:0.0} / {_queueMax[j]}, {_tm.JunctionPasses[j] / minutes:0.0} cars/min");
            }
            sb.AppendLine($"removed by stuck recovery: {_tm.StuckRemoved}");
            sb.AppendLine($"overlap episodes > {OverlapDepth} m: moving-moving {OverlapMovingMoving}, moving-parked {OverlapMovingParked}; crooked (> {CrookedDeg} deg on a lane) {CrookedEvents}; off lane (> {OffLane} m) {OffLaneEvents}; standing on a turn > 5 s {StandingOnConnectorEvents} (longest {MaxStandingOnConnector:0} s)");
        }
    }
}
