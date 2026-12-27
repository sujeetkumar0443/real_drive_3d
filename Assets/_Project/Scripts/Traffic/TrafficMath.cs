using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>Pure traffic logic: car-following (Intelligent Driver Model) and the traffic-light cycle.</summary>
    public static class TrafficMath
    {
        /// <summary>IDM acceleration. gap = bumper-to-bumper distance to the obstacle ahead (use a huge number for none), leadSpeed = its speed.</summary>
        public static float FollowAcceleration(float speed, float desiredSpeed, float gap, float leadSpeed,
                                               float maxAccel = 2.2f, float comfortBrake = 2.8f, float minGap = 2.0f, float headway = 1.4f)
        {
            desiredSpeed = Mathf.Max(0.1f, desiredSpeed);
            float free = 1f - Mathf.Pow(speed / desiredSpeed, 4f);
            if (gap > 500f) return maxAccel * free;
            gap = Mathf.Max(0.1f, gap);
            float dv = speed - leadSpeed;
            float sStar = minGap + Mathf.Max(0f, speed * headway + speed * dv / (2f * Mathf.Sqrt(maxAccel * comfortBrake)));
            float a = maxAccel * (free - (sStar * sStar) / (gap * gap));
            return Mathf.Max(a, -9f);   // never harder than an emergency stop
        }

        /// <summary>Distance needed to stop from `speed` at comfortable braking.</summary>
        public static float StoppingDistance(float speed, float comfortBrake = 2.8f) => speed * speed / (2f * comfortBrake);

        /// <summary>True when a car at `speed` cannot stop comfortably before a stop line `distance` ahead (so it should drive through a yellow light).</summary>
        public static bool ShouldRunYellow(float speed, float distance) => StoppingDistance(speed, 4.5f) > distance;
    }

    public enum SignalColour { Red = 0, Yellow = 1, Green = 2 }

    /// <summary>Two-phase timed traffic light: phase 0 green, yellow, all red, phase 1 green, yellow, all red. Pure and deterministic.</summary>
    public readonly struct SignalCycle
    {
        public readonly float green, yellow, allRed, offset, green1;   // green = phase 0, green1 = phase 1

        public SignalCycle(float green = 14f, float yellow = 2.5f, float allRed = 1.5f, float offset = 0f, float green1 = -1f)
        { this.green = green; this.yellow = yellow; this.allRed = allRed; this.offset = offset; this.green1 = green1 < 0f ? green : green1; }

        public float Period => green + green1 + 2f * (yellow + allRed);

        /// <summary>PROMPT_58: the same lights, moved on by some seconds.</summary>
        public SignalCycle Advanced(float seconds) => new SignalCycle(green, yellow, allRed, Mathf.Repeat(offset + seconds, Period), green1);

        /// <summary>Is this phase green, for how long already, and how long still?</summary>
        public bool InGreen(int phase, float time, out float since, out float left)
        {
            float local = Mathf.Repeat(time + offset - (phase == 0 ? 0f : green + yellow + allRed), Period), g = phase == 0 ? green : green1; since = local; left = g - local; return local < g;
        }

        public SignalColour ColourFor(int phase, float time)
        {
            float half = green + yellow + allRed;
            float t = Mathf.Repeat(time + offset, Period);
            float local = t - (phase == 0 ? 0f : half);
            if (local < 0f) local += Period;
            float g = phase == 0 ? green : green1;
            if (local < g) return SignalColour.Green;
            if (local < g + yellow) return SignalColour.Yellow;
            return SignalColour.Red;
        }
    }
}
