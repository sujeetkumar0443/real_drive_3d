using System;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Persisted clock state (JsonUtility).</summary>
    [Serializable]
    public sealed class TimeOfDaySaveData
    {
        public float hours = 9f;
        public int day;
    }

    /// <summary>Pure game clock: hours since midnight, wraps at 24 and counts days. No Unity objects.</summary>
    public sealed class TimeOfDayClock
    {
        public static readonly float[] SpeedSteps = { 1f, 4f, 16f, 64f, 256f };

        public float Hours { get; private set; }
        public int Day { get; private set; }
        public bool Paused { get; set; }
        /// <summary>Real minutes for one full 24 h day.</summary>
        public float DayLengthMinutes { get; set; } = 24f;
        public int SpeedIndex { get; private set; }
        public float SpeedMultiplier => SpeedSteps[SpeedIndex];

        public TimeOfDayClock(float startHours = 9f, float dayLengthMinutes = 24f)
        {
            DayLengthMinutes = Mathf.Max(0.1f, dayLengthMinutes);
            Hours = Wrap(startHours);
        }

        public static float Wrap(float hours) => Mathf.Repeat(hours, 24f);

        public void Advance(float deltaSeconds)
        {
            if (Paused || deltaSeconds <= 0f) return;
            float add = deltaSeconds / (DayLengthMinutes * 60f) * 24f * SpeedMultiplier;
            float h = Hours + add;
            while (h >= 24f) { h -= 24f; Day++; }
            Hours = h;
        }

        public void SetHours(float hours) => Hours = Wrap(hours);

        public void SetSpeedIndex(int index) => SpeedIndex = Mathf.Clamp(index, 0, SpeedSteps.Length - 1);
        public void StepSpeed(int direction) => SetSpeedIndex(SpeedIndex + (direction >= 0 ? 1 : -1));
        public void CycleSpeed() => SpeedIndex = (SpeedIndex + 1) % SpeedSteps.Length;

        public TimeOfDaySaveData ToSave() => new TimeOfDaySaveData { hours = Hours, day = Day };

        public void Restore(TimeOfDaySaveData data)
        {
            if (data == null) return;
            Hours = float.IsNaN(data.hours) || float.IsInfinity(data.hours) ? 9f : Wrap(data.hours);
            Day = Mathf.Max(0, data.day);
        }
    }
}
