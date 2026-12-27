using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>PROMPT_39 pure flow rules (unit tested): car following (Intelligent Driver Model), room on a junction exit, and where and how fast a new car may appear.</summary>
    public static class TrafficFlowRules
    {
        public const float MaxAccel = 2.5f, ComfortBrake = 3f, EmergencyBrake = 8f, MinGap = 2.5f, SpawnMinGap = 8f;

        /// <summary>Acceleration wanted without any obstacle: IDM free-road term below the target speed, a smooth brake above it (corners, lower limits).</summary>
        public static float FreeAcceleration(float v, float target)
        {
            if (target <= 0.05f) return -ComfortBrake;
            if (v > target) return -Mathf.Min(ComfortBrake + 0.5f, (v - target) * 1.5f);
            float r = v / target;
            return MaxAccel * (1f - r * r * r * r);
        }

        /// <summary>IDM interaction term (to subtract from the free acceleration): bumper gap to an obstacle moving at leadSpeed, standstill gap and time headway.</summary>
        public static float Interaction(float v, float gap, float leadSpeed, float minGap, float headway)
        {
            float wanted = minGap + Mathf.Max(0f, v * headway + v * (v - leadSpeed) / (2f * Mathf.Sqrt(MaxAccel * ComfortBrake)));
            float q = wanted / Mathf.Max(0.1f, gap);
            return MaxAccel * q * q;
        }

        /// <summary>A junction exit only needs room for the entering car's own length (plus 1 m), not for a fixed stretch.</summary>
        public static bool ExitHasRoom(float room, float ownLength) => room >= ownLength + 1f;

        /// <summary>
        /// Whether a new car may appear, and its speed. leadGap / followGap are bumper gaps (large when there is nobody), toStopLine the distance to the end of the lane.
        /// Never inside a queue (a standing car ahead or behind within reach); it starts at lane speed, or at the leader's speed when the leader is close and slower.
        /// </summary>
        public static bool SpawnSpeed(float cruise, float leadGap, float leadSpeed, float followGap, float followSpeed, float toStopLine, out float v)
        {
            v = 0f;
            if (leadGap < SpawnMinGap || followGap < SpawnMinGap) return false;
            if (leadGap < 40f && leadSpeed < 1f) return false;
            if (followGap < MinGap + followSpeed * 2f) return false;
            v = cruise;
            if (leadGap < MinGap + cruise * 2.5f) v = Mathf.Min(v, leadSpeed);
            v = Mathf.Min(v, Mathf.Sqrt(2f * 2f * Mathf.Max(0f, toStopLine - 2f)));
            return v > 2f;
        }
    }

    /// <summary>
    /// Conflict-based junction control: a car reserves its connector (its path through the junction); it is refused only while another car holds a connector that crosses or merges with it.
    /// Cars from the same incoming lane follow each other and never block each other here.
    /// </summary>
    public sealed class JunctionBook
    {
        struct Hold { public int car, connector; }
        readonly LaneGraphData _graph;
        readonly List<Hold>[] _held;

        public JunctionBook(LaneGraphData graph)
        {
            _graph = graph;
            _held = new List<Hold>[graph.junctions.Length];
            for (int i = 0; i < _held.Length; i++) _held[i] = new List<Hold>(8);
        }

        /// <summary>PROMPT_58: (holder, holder's connector, own connector) -> the holder is past the place where the two paths meet, so it is no longer in the way. Null: a path is blocked until its rear has left the junction.</summary>
        public System.Func<int, int, int, bool> Cleared;

        public bool PathFree(int junction, int car, int connector)
        {
            var l = _held[junction];
            for (int i = 0; i < l.Count; i++) if (l[i].car != car && _graph.Conflicts(connector, l[i].connector) && (Cleared == null || !Cleared(l[i].car, l[i].connector, connector))) return false;
            return true;
        }

        public bool TryReserve(int junction, int car, int connector)
        {
            if (!PathFree(junction, car, connector)) return false;
            Release(junction, car);
            _held[junction].Add(new Hold { car = car, connector = connector });
            return true;
        }

        public void Release(int junction, int car)
        {
            var l = _held[junction];
            for (int i = l.Count - 1; i >= 0; i--) if (l[i].car == car) l.RemoveAt(i);
        }

        public int Count(int junction) => _held[junction].Count;
        public void Get(int junction, int i, out int car, out int connector) { car = _held[junction][i].car; connector = _held[junction][i].connector; }
    }
}
