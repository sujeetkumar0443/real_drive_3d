using System.Diagnostics;

namespace RealDrive.Core
{
    /// <summary>Main-thread time spent in the game's own audio scripts (the engine's mixer thread is not included). Allocation free.</summary>
    public static class AudioCpu
    {
        static long _ticks; static int _frames;

        public static long Begin() => Stopwatch.GetTimestamp();
        public static void End(long begin) => _ticks += Stopwatch.GetTimestamp() - begin;
        public static void Frame() => _frames++;
        public static void Reset() { _ticks = 0; _frames = 0; }
        public static int Frames => _frames;
        public static double AverageMs => _frames > 0 ? _ticks * 1000.0 / Stopwatch.Frequency / _frames : 0.0;
    }
}
