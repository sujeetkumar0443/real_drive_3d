using System;
using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>
    /// PROMPT_40: the path of one foot over a walk cycle, in the space of the person (z forward, y up). Pure math, no allocation, unit tested.
    /// t = 0 is this foot's heel strike; the other foot is half a cycle later. Heel strike toe up, roll flat on the heel, sole flat, heel up on the ball of the foot, swing.
    /// </summary>
    public static class CrowdGait
    {
        public const float Stance = 0.6f, FlatFrom = 0.09f, FlatTo = 0.36f;
        public const float StrikePitch = 15f, ToeOffPitch = -45f, HeelBack = 0.05f, HalfWidth = 0.075f, Lift = 0.035f;
        public const float MaxExtension = 0.973f;
        public const int Samples = 64;

        /// <summary>What the path needs to know about one body (measured by CrowdBuilder.BakeGait).</summary>
        [Serializable]
        public class Body
        {
            public float ankleHeight, ballForward = 0.13f, legLength = 0.83f, clipPhase;     // clipPhase: where in the clip the left heel strikes
            public float Stride => Mathf.Clamp(1.5f * legLength, 1.22f, 1.3f);               // metres travelled in one cycle
            public float Front => 0.36f * legLength;                                        // ankle ahead of the body at heel strike
            public Vector3 leftRestPos, rightRestPos;       // IK goal relative to the foot bone (foot bone space)
            public Quaternion leftRestRot = Quaternion.identity, rightRestRot = Quaternion.identity;        // foot bone, flat sole, person space
            public Quaternion leftGoalRot = Quaternion.identity, rightGoalRot = Quaternion.identity;        // IK goal relative to the foot bone
            public Quaternion leftToeRest = Quaternion.identity, rightToeRest = Quaternion.identity;      // toe bone, flat sole, person space
            public Vector3[] hips = new Vector3[0];         // Samples x (left, right) hip joints over the clip
            public float[] drop = new float[0];             // how far the hips are lowered, over the clip
        }

        /// <summary>Ankle position (x = 0) and sole pitch in degrees (toe up positive) at cycle time t.</summary>
        public static void Foot(Body b, float t, out Vector3 ankle, out float pitch)
        {
            t = Mathf.Repeat(t, 1f);
            if (t < Stance) { Grounded(b, t, out ankle, out pitch); return; }
            float s = (t - Stance) / (1f - Stance), swing = 1f - Stance;
            Grounded(b, Stance, out Vector3 off, out _);
            Grounded(b, 0f, out Vector3 strike, out _);
            float s2 = s * s, s3 = s2 * s;
            float z = (2f * s3 - 3f * s2 + 1f) * off.z + (s3 - 2f * s2 + s) * (-b.Stride * swing * 0.7f) + (-2f * s3 + 3f * s2) * strike.z + (s3 - s2) * (-b.Stride * swing);      // lands at ground speed, so no skid
            float y = Mathf.Lerp(off.y, strike.y, Mathf.SmoothStep(0f, 1f, s)) + Lift * Mathf.Sin(Mathf.PI * s);
            ankle = new Vector3(0f, y, z);
            pitch = s < 0.45f ? Mathf.SmoothStep(ToeOffPitch, -5f, s / 0.45f) : s < 0.8f ? Mathf.SmoothStep(-5f, StrikePitch - 1f, (s - 0.45f) / 0.35f) : Mathf.SmoothStep(StrikePitch - 1f, StrikePitch, (s - 0.8f) / 0.2f);
        }

        /// <summary>How far the toes are bent against the foot (degrees, 0 or negative like the pitch): they stay on the ground while the heel lifts, and straighten early in the swing.</summary>
        public static float ToeBend(float t, float pitch)
        {
            t = Mathf.Repeat(t, 1f);
            if (t < Stance) return Mathf.Min(0f, pitch);
            return ToeOffPitch * Mathf.Clamp01(1f - (t - Stance) / (1f - Stance) * 4f);
        }

        static void Grounded(Body b, float t, out Vector3 ankle, out float pitch)
        {
            float x = b.Front - b.Stride * t;       // where the flat ankle would be: moves back exactly as fast as the body moves forward
            pitch = t < FlatFrom ? StrikePitch * (1f - Mathf.SmoothStep(0f, 1f, t / FlatFrom))
                  : t <= FlatTo ? 0f : ToeOffPitch * Mathf.Pow((t - FlatTo) / (Stance - FlatTo), 1.6f);
            float pivot = pitch > 0f ? -HeelBack : b.ballForward;      // turn on the heel, later on the ball of the foot
            float rad = pitch * Mathf.Deg2Rad, c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float dz = -pivot, dy = b.ankleHeight;
            ankle = new Vector3(0f, dz * s + dy * c, x + pivot + dz * c - dy * s);
        }

        public static float SampleDrop(Body b, float clipPhase)
        {
            if (b.drop.Length != Samples) return 0f;
            float x = Mathf.Repeat(clipPhase, 1f) * Samples; int i = (int)x % Samples;
            return Mathf.Lerp(b.drop[i], b.drop[(i + 1) % Samples], x - (int)x);
        }

        public static Vector3 SampleHip(Body b, float clipPhase, int foot)
        {
            float x = Mathf.Repeat(clipPhase, 1f) * Samples; int i = (int)x % Samples;
            return Vector3.Lerp(b.hips[i * 2 + foot], b.hips[((i + 1) % Samples) * 2 + foot], x - (int)x);
        }

        /// <summary>Never further from the hip than the leg reaches with a slightly bent knee.</summary>
        public static Vector3 ClampReach(Vector3 ankle, Vector3 hip, float legLength)
        {
            Vector3 d = ankle - hip; float max = MaxExtension * legLength, m = d.magnitude;
            return m > max ? hip + d * (max / m) : ankle;
        }

        /// <summary>Hip lowering over the clip so that no planted foot is out of reach; a smooth curve that is never below the need.</summary>
        public static float[] DropCurve(Body b)
        {
            var need = new float[Samples];
            for (int i = 0; i < Samples; i++)
                for (int f = 0; f < 2; f++)
                {
                    float t = Mathf.Repeat(i / (float)Samples - b.clipPhase - 0.5f * f, 1f);
                    if (t > Stance) continue;
                    Foot(b, t, out Vector3 a, out _);
                    Vector3 hip = b.hips[i * 2 + f]; a.x = f == 0 ? -HalfWidth : HalfWidth;
                    float reach = MaxExtension * b.legLength, flat = (a.x - hip.x) * (a.x - hip.x) + (a.z - hip.z) * (a.z - hip.z);
                    need[i] = Mathf.Max(need[i], hip.y - (a.y + Mathf.Sqrt(Mathf.Max(0f, reach * reach - flat))));
                }
            var wide = new float[Samples]; var smooth = new float[Samples];
            for (int i = 0; i < Samples; i++) for (int k = -4; k <= 4; k++) wide[i] = Mathf.Max(wide[i], need[(i + k + Samples) % Samples]);
            for (int i = 0; i < Samples; i++) { for (int k = -4; k <= 4; k++) smooth[i] += wide[(i + k + Samples) % Samples]; smooth[i] /= 9f; }
            return smooth;
        }
    }
}
