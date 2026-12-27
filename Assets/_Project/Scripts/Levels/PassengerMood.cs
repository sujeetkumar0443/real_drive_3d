using System;
using UnityEngine;

namespace RealDrive.Levels
{
    public enum MoodCause { Crash, Pedestrian, OffRoad, HardBrake, Debug }

    /// <summary>The passenger's mood (0-100). Starts at 100, only ever drops, is active during the ride only. Pure logic: the level manager feeds it impacts and per-frame driving state.</summary>
    public sealed class PassengerMood
    {
        readonly MoodSettings _s;
        float _lastImpactTime = float.NegativeInfinity, _lastBrakeTime = float.NegativeInfinity, _prevSpeedMs = -1f, _offRoadAcc;
        public float Value { get; private set; } = 100f;
        public bool Depleted => Value <= 0f;
        public int Crashes { get; private set; }
        /// <summary>(amount in percent, cause) for every drop; used for the "-8%" popup.</summary>
        public event Action<float, MoodCause> Dropped;

        public PassengerMood(MoodSettings settings) { _s = settings; }

        public void Reset()
        {
            Value = 100f; Crashes = 0; _offRoadAcc = 0f; _prevSpeedMs = -1f;
            _lastImpactTime = _lastBrakeTime = float.NegativeInfinity;
        }

        void Drop(float amount, MoodCause cause)
        {
            if (amount <= 0f || Value <= 0f) return;
            float before = Value;
            Value = Mathf.Max(0f, Value - amount);
            Dropped?.Invoke(before - Value, cause);
        }

        /// <summary>A collision with traffic, a building or an object. One crash counts once (cooldown); a continuing scrape extends the same crash.</summary>
        public void OnImpact(float strength01, float time)
        {
            if (strength01 < _s.minImpactStrength) return;
            bool sameCrash = time - _lastImpactTime < _s.crashCooldown;
            _lastImpactTime = time;
            if (sameCrash) return;
            Crashes++;
            Drop(strength01 <= _s.lightMaxStrength ? _s.lightCrashPercent : strength01 <= _s.mediumMaxStrength ? _s.mediumCrashPercent : _s.hardCrashPercent, MoodCause.Crash);
        }

        /// <summary>Hitting a pedestrian or prop. (The game has no pedestrians yet, so nothing calls this in play.)</summary>
        public void OnPedestrianHit() => Drop(_s.pedestrianPercent, MoodCause.Pedestrian);

        /// <summary>Debug / tests: drop an exact amount.</summary>
        public void DropBy(float percent) => Drop(percent, MoodCause.Debug);

        /// <summary>Per frame while riding: off-road time and very hard braking.</summary>
        public void Tick(float dt, float speedMs, bool offRoad, float time)
        {
            if (offRoad)
            {
                _offRoadAcc += _s.offRoadPercentPerSecond * dt;
                if (_offRoadAcc >= 1f) { float whole = Mathf.Floor(_offRoadAcc); _offRoadAcc -= whole; Drop(whole, MoodCause.OffRoad); }
            }
            if (_prevSpeedMs >= 0f && dt > 1e-4f)
            {
                float decel = (_prevSpeedMs - speedMs) / dt;
                if (decel > _s.hardBrakeDecel && _prevSpeedMs * 3.6f > _s.hardBrakeMinSpeedKmh && time - _lastBrakeTime >= _s.hardBrakeCooldown)
                {
                    _lastBrakeTime = time;
                    Drop(_s.hardBrakePercent, MoodCause.HardBrake);
                }
            }
            _prevSpeedMs = speedMs;
        }

        /// <summary>0 = happy (>= 70), 1 = neutral (>= 35), 2 = angry.</summary>
        public static int Face(float mood) => mood >= 70f ? 0 : (mood >= 35f ? 1 : 2);
    }
}
