using System;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>PROMPT_58: the zebra crossings people may use: from which footpath to which, and where the driven lanes run over the stripes. Baked by MegaCityCrossings.</summary>
    [CreateAssetMenu(fileName = "PedestrianCrossings", menuName = "Real Drive/Pedestrian Crossings")]
    public sealed class PedestrianCrossings : ScriptableObject
    {
        /// <summary>A traffic lane runs over the crossing at this distance along it.</summary>
        [Serializable] public struct Cut { public int lane; public float s; }

        [Serializable]
        public sealed class Crossing
        {
            [Tooltip("Where people wait, on the pavement at both ends of the stripes.")] public Vector3 a, b;
            [Tooltip("The painted middle line of the stripes between them (x, z).")] public Vector2 stripeA, stripeB;
            public float roadY;
            [Tooltip("Footpath (chain of the crowd paths) and place on it at both ends.")] public int chainA; public float sA; public int chainB; public float sB;
            [Tooltip("Junction with traffic lights and the signal group of the cars that come over the stripes; -1 = no lights.")] public int junction = -1, phase = -1;
            public Cut[] cuts = Array.Empty<Cut>();
            public float Length => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        }

        public Crossing[] crossings = Array.Empty<Crossing>();
    }

    /// <summary>What the traffic offers the people at the crossings.</summary>
    public interface ICrossingTraffic
    {
        /// <summary>Red for the cars (with lights), and every car is far enough away to stop in comfort.</summary>
        bool MayStep(int crossing);
        /// <summary>People on the stripes: +1 when somebody steps out, -1 when he has left. Cars wait while anybody is there.</summary>
        void AddPeople(int crossing, int change);
    }

    public static class CrossingControl { public static ICrossingTraffic Traffic; }
}
