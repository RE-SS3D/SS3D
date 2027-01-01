using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>The heavy loops of <see cref="StationVoiceShaper"/>, compiled by Burst. Direct calls and no jobs: a job can't be started off the main thread.</summary>
    [BurstCompile(FloatMode = FloatMode.Fast)]
    internal static class StationVoicePitch
    {
        internal const float FrameSeconds = 0.01f;
        internal const float SilenceLevel = 0.006f;

        private const float LowestPitch = 60f;
        private const float HighestPitch = 220f;
        private const float VoicedCorrelation = 0.5f;

        /// <summary>The pitch in hertz every 10 ms as heard, 0 where there is none.</summary>
        internal static float[] Track(float[] samples, int rate)
        {
            UnsafeList<float> input = Copy(samples);
            UnsafeList<float> pitch = Zeros((int)(samples.Length / (rate * FrameSeconds)) + 1);
            try
            {
                TrackBurst(in input, rate, ref pitch);
                return ToArray(in pitch);
            }
            finally
            {
                input.Dispose();
                pitch.Dispose();
            }
        }

        /// <summary>The sound with its pitch moved towards <paramref name="middle"/> and by <paramref name="shift"/>; <paramref name="pitch"/> is from <see cref="Track"/>.</summary>
        internal static float[] Move(float[] samples, int rate, float[] pitch, float middle, float movement, float shift)
        {
            UnsafeList<float> input = Copy(samples);
            UnsafeList<float> heard = Copy(pitch);
            UnsafeList<float> output = Zeros(samples.Length);
            try
            {
                MoveBurst(in input, rate, in heard, middle, movement, shift, ref output);
                return ToArray(in output);
            }
            finally
            {
                input.Dispose();
                heard.Dispose();
                output.Dispose();
            }
        }

        internal static UnsafeList<float> Copy(float[] from)
        {
            using NativeArray<float> native = new(from, Allocator.Persistent);
            UnsafeList<float> list = new(from.Length, Allocator.Persistent);
            list.CopyFrom(in native);
            return list;
        }

        private static UnsafeList<float> Zeros(int length)
        {
            UnsafeList<float> list = new(length, Allocator.Persistent);
            list.Resize(length, NativeArrayOptions.ClearMemory);
            return list;
        }

        internal static float[] ToArray(in UnsafeList<float> list)
        {
            float[] array = new float[list.Length];
            for (int i = 0; i < array.Length; i++) array[i] = list[i];
            return array;
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        private static void TrackBurst(in UnsafeList<float> samples, int rate, ref UnsafeList<float> pitch)
        {
            // A quarter of the detail is plenty for a voice under 220 Hz, and 16 times as fast.
            int step = Math.Max(1, rate / 11025);
            UnsafeList<float> small = new(samples.Length / step + 1, Allocator.Persistent);
            for (int i = 0; i < samples.Length / step; i++)
            {
                float sum = 0f;
                for (int j = 0; j < step; j++) sum += samples[i * step + j];
                small.AddNoResize(sum / step);
            }

            float smallRate = (float)rate / step;
            int shortest = (int)(smallRate / HighestPitch);
            int longest = (int)(smallRate / LowestPitch) + 1;
            int window = longest * 2;
            UnsafeList<float> match = new(longest + 2, Allocator.Persistent);
            match.Resize(longest + 2, NativeArrayOptions.ClearMemory);
            for (int f = 0; f < pitch.Length; f++)
            {
                int from = (int)(f * FrameSeconds * smallRate) - (window + longest) / 2;
                if (from < 0 || from + window + longest + 1 >= small.Length) continue;
                if (Rms(in small, from, window) < SilenceLevel * 2f) continue;

                float best = 0f;
                for (int lag = shortest - 1; lag <= longest + 1; lag++)
                {
                    match[lag] = Correlation(in small, from, from + lag, window, 1);
                    if (lag >= shortest && lag <= longest) best = Math.Max(best, match[lag]);
                }

                if (best < VoicedCorrelation) continue;

                // The first strong peak: a later one is the same pitch, counted twice.
                for (int lag = shortest; lag <= longest; lag++)
                {
                    if (match[lag] < best * 0.9f || match[lag] < match[lag - 1] || match[lag] < match[lag + 1]) continue;

                    float curve = match[lag - 1] - 2f * match[lag] + match[lag + 1];
                    float offset = curve < 0f ? 0.5f * (match[lag - 1] - match[lag + 1]) / curve : 0f;
                    pitch[f] = smallRate / (lag + offset);
                    break;
                }
            }

            small.Dispose();
            match.Dispose();
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        private static void MoveBurst(in UnsafeList<float> samples, int rate, in UnsafeList<float> pitch, float middle, float movement, float shift, ref UnsafeList<float> output)
        {
            UnsafeList<int> marks = new(256, Allocator.Persistent);
            FindMarks(in samples, rate, in pitch, ref marks);
            UnsafeList<float> weight = new(samples.Length, Allocator.Persistent);
            weight.Resize(samples.Length, NativeArrayOptions.ClearMemory);
            int nearest = 0;
            double at = marks[0];
            while (at < samples.Length)
            {
                while (nearest + 1 < marks.Length && Math.Abs(marks[nearest + 1] - at) <= Math.Abs(marks[nearest] - at)) nearest++;

                int mark = marks[nearest];
                int before = nearest > 0 ? mark - marks[nearest - 1] : marks[1] - mark;
                int after = nearest + 1 < marks.Length ? marks[nearest + 1] - mark : before;
                float hertz = PitchAt(in pitch, mark, rate);
                bool voiced = hertz > 0f;
                // A sound without pitch goes back exactly where it was.
                int target = voiced ? (int)Math.Round(at) : mark;
                int first = Math.Max(-before, -Math.Min(mark, target));
                int end = Math.Min(after, samples.Length - Math.Max(mark, target));
                for (int i = first; i < end; i++)
                {
                    float window = 0.5f + 0.5f * (float)Math.Cos((float)Math.PI * i / (i < 0 ? before : after));
                    output[target + i] += samples[mark + i] * window;
                    weight[target + i] += window;
                }

                if (voiced)
                {
                    float wanted = middle * (float)Math.Pow(hertz / middle, movement) * shift;
                    at += after * hertz / wanted;
                }
                else
                {
                    if (nearest + 1 >= marks.Length) break;
                    at = marks[nearest + 1];
                }
            }

            for (int i = 0; i < output.Length; i++) output[i] /= Math.Max(weight[i], 0.6f);
            marks.Dispose();
            weight.Dispose();
        }

        /// <summary>One mark per pitch period, each on the same point of the wave; every 5 ms where there is no pitch.</summary>
        private static void FindMarks(in UnsafeList<float> samples, int rate, in UnsafeList<float> pitch, ref UnsafeList<int> marks)
        {
            marks.Add(0);
            bool wasVoiced = false;
            while (true)
            {
                int last = marks[marks.Length - 1];
                float hertz = PitchAt(in pitch, last, rate);
                int next;
                if (hertz <= 0f)
                {
                    next = last + rate / 200;
                }
                else
                {
                    int period = (int)(rate / hertz);
                    next = wasVoiced ? BestMatch(in samples, last, period) : Peak(in samples, last + period / 2, period);
                }

                if (next >= samples.Length) break;

                marks.Add(next);
                wasVoiced = hertz > 0f;
            }

            if (marks.Length == 1) marks.Add(samples.Length);
        }

        /// <summary>The point about one period on where the wave looks most like it does at <paramref name="mark"/>.</summary>
        private static int BestMatch(in UnsafeList<float> samples, int mark, int period)
        {
            int half = period / 2;
            int slack = period / 6;
            if (mark - half < 0 || mark + period + slack + half >= samples.Length) return mark + period;

            int best = mark + period;
            float strongest = float.MinValue;
            for (int candidate = mark + period - slack; candidate <= mark + period + slack; candidate++)
            {
                float match = Correlation(in samples, mark - half, candidate - half, period, 4);
                if (match <= strongest) continue;

                strongest = match;
                best = candidate;
            }

            return best;
        }

        private static int Peak(in UnsafeList<float> samples, int from, int length)
        {
            int best = from;
            for (int i = from; i < Math.Min(from + length, samples.Length); i++)
            {
                if (Math.Abs(samples[i]) > Math.Abs(samples[best])) best = i;
            }

            return best;
        }

        private static float PitchAt(in UnsafeList<float> pitch, int sample, int rate) =>
            pitch[Math.Min(pitch.Length - 1, (int)(sample / (rate * FrameSeconds) + 0.5f))];

        private static float Rms(in UnsafeList<float> samples, int from, int length)
        {
            float sum = 0f;
            for (int i = from; i < from + length; i++) sum += samples[i] * samples[i];
            return (float)Math.Sqrt(sum / length);
        }

        private static float Correlation(in UnsafeList<float> samples, int a, int b, int length, int step)
        {
            float both = 0f, first = 0f, second = 0f;
            for (int i = 0; i < length; i += step)
            {
                float x = samples[a + i];
                float y = samples[b + i];
                both += x * y;
                first += x * x;
                second += y * y;
            }

            return both / ((float)Math.Sqrt(first * second) + 1e-9f);
        }
    }
}
