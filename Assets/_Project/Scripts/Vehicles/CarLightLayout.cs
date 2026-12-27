using System;
using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Where a lamp sits on a car. FrontLeft .. SideRight are the six turn indicators.</summary>
    public enum LampSlot { HeadL, HeadR, TailL, TailR, ReverseL, ReverseR, FrontLeft, FrontRight, RearLeft, RearRight, SideLeft, SideRight }

    /// <summary>One lamp in car space: a small patch of 4 corners and a centre, projected onto the body (BL, TL, TR, BR as seen from outside).</summary>
    [Serializable]
    public struct Lamp
    {
        public LampSlot slot;
        public Vector3 centre, c0, c1, c2, c3;
    }

    /// <summary>All lamps of one car model. hasHeadLens / hasTailLens: the model has its own lens mesh (its position anchors the lamps).</summary>
    [Serializable]
    public sealed class CarLightLayout
    {
        public string modelId;
        public bool hasHeadLens, hasTailLens;
        public Lamp[] lamps = new Lamp[0];

        public bool TryGet(LampSlot slot, out Lamp lamp)
        {
            for (int i = 0; i < lamps.Length; i++) if (lamps[i].slot == slot) { lamp = lamps[i]; return true; }
            lamp = default; return false;
        }

        /// <summary>Every slot exactly once.</summary>
        public bool Complete
        {
            get
            {
                int seen = 0;
                for (int i = 0; i < lamps.Length; i++) seen |= 1 << (int)lamps[i].slot;
                return lamps.Length == 12 && seen == (1 << 12) - 1;
            }
        }
    }

    /// <summary>What one car's lamps are doing this frame. indicatorLeft / Right already include the blink phase and the hazards.</summary>
    public struct LampState
    {
        public bool head, parking, brake, reverse, indicatorLeft, indicatorRight;
        public bool AnyLit => head || parking || brake || reverse || indicatorLeft || indicatorRight;
    }

    /// <summary>Pure lamp rules (unit-tested).</summary>
    public static class CarLampLogic
    {
        public const float IndicatorHz = 1.5f;

        // linear colours, read by the RealDrive/CarLamp shader as they are
        public static readonly Color Amber = new Color(1.6f, 0.55f, 0f), BrakeRed = new Color(1.8f, 0.02f, 0.01f), TailRed = new Color(0.35f, 0.004f, 0.003f),
            HeadWhite = new Color(1.6f, 1.5f, 1.2f), ParkWhite = new Color(0.4f, 0.37f, 0.3f), ReverseWhite = new Color(1.3f, 1.3f, 1.3f);

        // emission of the models' own lens meshes: pure red, or a light lens texture clips to white
        public static readonly Color LensBrake = new Color(1.6f, 0.03f, 0.02f), LensTail = new Color(0.3f, 0.005f, 0.004f);

        public static bool Blink(float time) => VehicleLightLogic.BlinkOn(time, IndicatorHz);

        /// <summary>State from the driving inputs: hazards blink both sides, left and right work on their own.</summary>
        public static LampState Make(bool headlights, bool parking, bool brake, bool reverse, bool left, bool right, bool hazards, bool blinkOn)
            => new LampState { head = headlights, parking = parking, brake = brake, reverse = reverse, indicatorLeft = (left || hazards) && blinkOn, indicatorRight = (right || hazards) && blinkOn };

        /// <summary>Is this lamp lit, and in which colour.</summary>
        public static bool Lit(LampSlot slot, in LampState s, out Color colour)
        {
            switch (slot)
            {
                case LampSlot.HeadL:
                case LampSlot.HeadR: colour = s.head ? HeadWhite : ParkWhite; return s.head || s.parking;
                case LampSlot.TailL:
                case LampSlot.TailR: colour = s.brake ? BrakeRed : TailRed; return s.brake || s.head || s.parking;
                case LampSlot.ReverseL:
                case LampSlot.ReverseR: colour = ReverseWhite; return s.reverse;
                case LampSlot.FrontLeft:
                case LampSlot.RearLeft:
                case LampSlot.SideLeft: colour = Amber; return s.indicatorLeft;
                default: colour = Amber; return s.indicatorRight;
            }
        }
    }
}
