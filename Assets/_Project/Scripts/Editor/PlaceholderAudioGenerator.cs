using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Generates simple PLACEHOLDER audio (procedural WAV files, 22.05 kHz mono 16-bit) so the vehicle audio can be
    /// tested without real assets. Loops are seamless (integer-Hz partials, or cross-faded noise).
    /// Output: Assets/_Project/Audio/Placeholder/PLACEHOLDER_*.wav. Replace with real CC0/CC-BY clips later.
    /// </summary>
    public static class PlaceholderAudioGenerator
    {
        public const string Folder = "Assets/_Project/Audio/Placeholder";
        const int Rate = 22050;

        public static void GenerateAll()
        {
            Directory.CreateDirectory(Folder);
            Write("PLACEHOLDER_engine_idle", EngineLoop(25f, 14));
            Write("PLACEHOLDER_engine_mid", EngineLoop(70f, 10));
            Write("PLACEHOLDER_engine_high", EngineLoop(130f, 8));
            Write("PLACEHOLDER_tyre_squeal", Squeal());
            Write("PLACEHOLDER_road_wind", NoiseLoop(2.0f, 0.15f, 0.5f, 11));
            Write("PLACEHOLDER_brake_loop", NoiseLoop(1.5f, 0.55f, 0.35f, 23));
            Write("PLACEHOLDER_engine_start", EngineStart());
            Write("PLACEHOLDER_engine_off", EngineOff());
            Write("PLACEHOLDER_handbrake", Handbrake());
            Write("PLACEHOLDER_gear_shift", Thud(0.16f, 140f, 0.35f, 5));
            Write("PLACEHOLDER_impact_light", Thud(0.35f, 180f, 0.8f, 7));
            Write("PLACEHOLDER_impact_heavy", Thud(0.7f, 70f, 1.0f, 9));
            AssetDatabase.Refresh();
        }

        // ---- generators (return samples in -1..1) ----

        static float[] EngineLoop(float fundamentalHz, int harmonics)
        {
            // 1 second: every partial is an integer number of cycles, so the loop is perfectly seamless.
            int n = Rate;
            var s = new float[n];
            int f0 = Mathf.RoundToInt(fundamentalHz);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float v = 0f;
                for (int h = 1; h <= harmonics; h++)
                {
                    float amp = 1f / (h * 0.8f) * (h % 2 == 0 ? 0.75f : 1f);
                    v += amp * Mathf.Sin(2f * Mathf.PI * f0 * h * t + h * 0.7f);
                }
                float firing = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * Mathf.Max(2, f0 / 5) * t);
                s[i] = v * firing;
            }
            Normalize(s, 0.6f);
            return s;
        }

        static float[] Squeal()
        {
            int n = Rate;
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float v = Mathf.Sin(2f * Mathf.PI * 1810f * t) + 0.7f * Mathf.Sin(2f * Mathf.PI * 2147f * t)
                          + 0.4f * Mathf.Sin(2f * Mathf.PI * 2711f * t + 1f);
                v *= 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 7f * t);
                s[i] = v;
            }
            Normalize(s, 0.45f);
            return s;
        }

        static float[] NoiseLoop(float seconds, float lowpass, float gain, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var rng = new System.Random(seed);
            var s = new float[n];
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                y += lowpass * (white - y);
                s[i] = y;
            }
            // Cross-fade the tail into the head for a seamless loop.
            int fade = Rate / 10;
            for (int i = 0; i < fade; i++)
            {
                float w = i / (float)fade;
                s[i] = s[i] * w + s[n - fade + i] * (1f - w);
            }
            var loop = new float[n - fade];
            Array.Copy(s, loop, loop.Length);
            Normalize(loop, gain);
            return loop;
        }

        static float[] EngineStart()
        {
            int n = Mathf.RoundToInt(1.3f * Rate);
            var s = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float rpmHz = t < 0.9f ? Mathf.Lerp(6f, 14f, t / 0.9f) : Mathf.Lerp(14f, 25f, (t - 0.9f) / 0.4f);
                phase += 2f * Mathf.PI * rpmHz / Rate;
                float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(phase)), 3f);
                float v = pulse * (Mathf.Sin(phase * 4f) + 0.5f * Mathf.Sin(phase * 9f));
                float env = Mathf.Clamp01(t / 0.05f) * (t > 1.1f ? Mathf.Clamp01((1.3f - t) / 0.2f) : 1f);
                s[i] = v * env;
            }
            Normalize(s, 0.6f);
            return s;
        }

        static float[] EngineOff()
        {
            int n = Mathf.RoundToInt(0.9f * Rate);
            var s = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float hz = Mathf.Lerp(25f, 6f, t / 0.9f);
                phase += 2f * Mathf.PI * hz / Rate;
                float v = Mathf.Sin(phase * 3f) + 0.5f * Mathf.Sin(phase * 7f);
                s[i] = v * (1f - t / 0.9f);
            }
            Normalize(s, 0.55f);
            return s;
        }

        static float[] Handbrake()
        {
            int n = Mathf.RoundToInt(0.4f * Rate);
            var s = new float[n];
            var rng = new System.Random(3);
            float[] clickAt = { 0.02f, 0.10f, 0.18f };
            for (int c = 0; c < clickAt.Length; c++)
            {
                int start = Mathf.RoundToInt(clickAt[c] * Rate);
                for (int i = 0; i < 700 && start + i < n; i++)
                {
                    float env = Mathf.Exp(-i / 120f);
                    s[start + i] += (float)(rng.NextDouble() * 2.0 - 1.0) * env + 0.5f * Mathf.Sin(i * 0.35f) * env;
                }
            }
            Normalize(s, 0.6f);
            return s;
        }

        static float[] Thud(float seconds, float hz, float noiseAmount, int seed)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var s = new float[n];
            var rng = new System.Random(seed);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t / (seconds * 0.25f));
                float tone = Mathf.Sin(2f * Mathf.PI * hz * t * (1f - 0.4f * t / seconds));
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / (seconds * 0.12f));
                s[i] = (tone + noise * noiseAmount) * env;
            }
            Normalize(s, 0.85f);
            return s;
        }

        static void Normalize(float[] s, float peak)
        {
            float max = 1e-6f;
            for (int i = 0; i < s.Length; i++) max = Mathf.Max(max, Mathf.Abs(s[i]));
            float k = peak / max;
            for (int i = 0; i < s.Length; i++) s[i] *= k;
        }

        // ---- 16-bit PCM mono WAV writer ----

        static void Write(string name, float[] samples)
        {
            string path = Path.Combine(Folder, name + ".wav");
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = samples.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + dataBytes);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);          // PCM
                w.Write((short)1);          // mono
                w.Write(Rate);
                w.Write(Rate * 2);          // byte rate
                w.Write((short)2);          // block align
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++)
                    w.Write((short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), -32768, 32767));
            }
        }
    }
}
