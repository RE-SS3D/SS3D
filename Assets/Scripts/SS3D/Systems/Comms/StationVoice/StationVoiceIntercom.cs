using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>
    /// Plays a voice through a wall panel's small speaker (comms.md §8): no lows or highs, the speaker's own ring, an
    /// amplifier driven a little too hard, the metal box behind it and a trace of hiss. For any thread, as <see cref="StationVoicePitch"/>.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Fast)]
    internal static class StationVoiceIntercom
    {
        /// <summary>How loud the speech in a line comes out (RMS). Twice the plain voice, which was too quiet (owner, 2027-01-01).</summary>
        internal const float Loudness = 0.24f;

        private const float LowestHertz = 350f;
        private const float HighestHertz = 3600f;
        /// <summary>A robot's buzz needs more of the tones to be understood, so its speaker is a better one.</summary>
        private const float RobotLowestHertz = 250f;
        private const float RobotHighestHertz = 5200f;
        private const float BodyHertz = 900f;
        private const float BodyDecibels = 3f;
        private const float RingHertz = 2100f;
        private const float RingDecibels = 6f;
        private const float DriveLevel = 0.48f;
        private const float HissLevel = 0.0024f;
        /// <summary>Quieter samples are the gaps in speech and don't count for its loudness.</summary>
        private const float SpeechLevel = 0.01f;
        /// <summary>Peaks are left alone up to here and rounded off above.</summary>
        private const float Knee = 0.6f;

        internal static float[] Apply(float[] samples, int rate, bool isRobot = false)
        {
            UnsafeList<float> sound = StationVoicePitch.Copy(samples);
            try
            {
                ApplyBurst(ref sound, rate, isRobot ? RobotLowestHertz : LowestHertz, isRobot ? RobotHighestHertz : HighestHertz);
                return StationVoicePitch.ToArray(in sound);
            }
            finally
            {
                sound.Dispose();
            }
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        private static void ApplyBurst(ref UnsafeList<float> sound, int rate, float lowest, float highest)
        {
            // Two filters a side with these widths make a flat fourth-order edge (Butterworth).
            Filter(ref sound, Filter2.HighPass(lowest, 0.541f, rate));
            Filter(ref sound, Filter2.HighPass(lowest, 1.307f, rate));
            Filter(ref sound, Filter2.LowPass(highest, 0.541f, rate));
            Filter(ref sound, Filter2.LowPass(highest, 1.307f, rate));
            Filter(ref sound, Filter2.Peak(BodyHertz, 1.5f, BodyDecibels, rate));
            Filter(ref sound, Filter2.Peak(RingHertz, 2.5f, RingDecibels, rate));

            float level = SpeechRms(in sound);
            if (level <= 0f) return;
            for (int i = 0; i < sound.Length; i++) sound[i] = (float)Math.Tanh(sound[i] / level * DriveLevel);

            Reflect(ref sound, rate);
            float gain = Loudness / Math.Max(SpeechRms(in sound), 1e-6f);
            uint seed = 0x9E3779B9;
            float hiss = 0f;
            for (int i = 0; i < sound.Length; i++)
            {
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                hiss += ((seed / (float)uint.MaxValue * 2f - 1f) - hiss) * 0.4f;
                sound[i] = Round(sound[i] * gain + hiss * HissLevel * 3.5f);
            }
        }

        /// <summary>The box behind the speaker: three short echoes that colour the sound.</summary>
        private static void Reflect(ref UnsafeList<float> sound, int rate)
        {
            int first = (int)(0.0043f * rate);
            int second = (int)(0.0079f * rate);
            int third = (int)(0.0131f * rate);
            // From the end, so that what it reads is still the sound without echoes.
            for (int i = sound.Length - 1; i >= first; i--)
            {
                float echo = 0.405f * sound[i - first];
                if (i >= second) echo -= 0.27f * sound[i - second];
                if (i >= third) echo += 0.18f * sound[i - third];
                sound[i] += echo;
            }
        }

        internal static void Filter(ref UnsafeList<float> sound, Filter2 filter)
        {
            float a = 0f, b = 0f;
            for (int i = 0; i < sound.Length; i++)
            {
                float x = sound[i];
                float y = filter.B0 * x + a;
                a = filter.B1 * x - filter.A1 * y + b;
                b = filter.B2 * x - filter.A2 * y;
                sound[i] = y;
            }
        }

        private static float Round(float sample)
        {
            float size = Math.Abs(sample);
            return size <= Knee ? sample : Math.Sign(sample) * (Knee + (1f - Knee) * (float)Math.Tanh((size - Knee) / (1f - Knee)));
        }

        internal static float SpeechRms(in UnsafeList<float> sound)
        {
            double sum = 0;
            int count = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                if (Math.Abs(sound[i]) <= SpeechLevel) continue;
                sum += sound[i] * sound[i];
                count++;
            }

            return count == 0 ? 0f : (float)Math.Sqrt(sum / count);
        }

        /// <summary>A second-order filter (the Audio EQ Cookbook's).</summary>
        internal struct Filter2
        {
            public float B0, B1, B2, A1, A2;

            public static Filter2 HighPass(float hertz, float q, int rate)
            {
                double turn = 2 * Math.PI * hertz / rate, width = Math.Sin(turn) / (2 * q), cos = Math.Cos(turn);
                return Of((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + width, -2 * cos, 1 - width);
            }

            public static Filter2 LowPass(float hertz, float q, int rate)
            {
                double turn = 2 * Math.PI * hertz / rate, width = Math.Sin(turn) / (2 * q), cos = Math.Cos(turn);
                return Of((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + width, -2 * cos, 1 - width);
            }

            /// <summary>Only the tones around <paramref name="hertz"/>, those as loud as they were.</summary>
            public static Filter2 Band(float hertz, float q, int rate)
            {
                double turn = 2 * Math.PI * hertz / rate, width = Math.Sin(turn) / (2 * q), cos = Math.Cos(turn);
                return Of(width, 0, -width, 1 + width, -2 * cos, 1 - width);
            }

            public static Filter2 Peak(float hertz, float q, float decibels, int rate)
            {
                double turn = 2 * Math.PI * hertz / rate, width = Math.Sin(turn) / (2 * q), cos = Math.Cos(turn);
                double gain = Math.Pow(10, decibels / 40);
                return Of(1 + width * gain, -2 * cos, 1 - width * gain, 1 + width / gain, -2 * cos, 1 - width / gain);
            }

            private static Filter2 Of(double b0, double b1, double b2, double a0, double a1, double a2) => new()
            {
                B0 = (float)(b0 / a0), B1 = (float)(b1 / a0), B2 = (float)(b2 / a0), A1 = (float)(a1 / a0), A2 = (float)(a2 / a0),
            };
        }
    }
}
