using System;
using System.Collections.Generic;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>
    /// Makes a plain voice sound calm in the wrong way (comms.md §8): it waits a little too long between sentences, and
    /// its pitch moves half as much and sits a semitone lower. Plain maths on samples, for any thread.
    /// </summary>
    public static class StationVoiceShaper
    {
        /// <summary>How long it waits between sentences.</summary>
        public const float PauseSeconds = 0.65f;
        /// <summary>How much of its pitch movement is left: 1 is all of it, 0 a monotone.</summary>
        public const float PitchMovement = 0.5f;
        public const float PitchSemitones = -1f;

        private const float LowestPitch = 60f;
        private const float HighestPitch = 220f;
        private const float FrameSeconds = 0.01f;
        private const float SilenceLevel = 0.006f;
        /// <summary>What <see cref="Trim"/> leaves of the silence before and after.</summary>
        private const float StartSeconds = 1f / 30f;
        private const float EndSeconds = 1f / 12f;
        private const float Loudness = 0.12f;
        /// <summary>Shorter silences are the closed lips of a "p" or "b", not a pause.</summary>
        private const int ShortestPauseFrames = 12;
        /// <summary>How far from where its text puts it a sentence's end may lie, as a share of the line.</summary>
        private const float PauseSearch = 0.15f;
        private const float VoicedCorrelation = 0.5f;

        /// <summary>The whole treatment: even loudness, no silence at the ends, longer pauses, flatter and lower pitch.</summary>
        public static float[] Shape(float[] samples, int rate, string text)
        {
            float[] line = LengthenPauses(Trim(Level(samples), rate), rate, text);
            return FlattenPitch(line, rate, PitchMovement, PitchSemitones);
        }

        /// <summary>Where each sentence but the last ends in <paramref name="text"/>, as a share of its length.</summary>
        public static List<float> SentenceEnds(string text)
        {
            List<float> ends = new();
            string line = text.Trim();
            for (int i = 0; i < line.Length - 1; i++)
            {
                if (line[i] is '.' or '!' or '?' && char.IsWhiteSpace(line[i + 1]) && !IsAbbreviation(line, i)) ends.Add((i + 1f) / line.Length);
            }

            return ends;
        }

        /// <summary>Its sentences, each to be spoken on its own.</summary>
        public static List<string> Sentences(string text)
        {
            string line = text.Trim();
            List<string> sentences = new();
            int from = 0;
            foreach (float end in SentenceEnds(line))
            {
                int to = (int)Math.Round(end * line.Length);
                sentences.Add(line.Substring(from, to - from).Trim());
                from = to;
            }

            sentences.Add(line.Substring(from).Trim());
            return sentences;
        }

        /// <summary>A shaped sentence with the pause after it, for when another one follows.</summary>
        public static float[] WithPause(float[] samples, int rate)
        {
            float[] output = new float[samples.Length + (int)((PauseSeconds - EndSeconds - StartSeconds) * rate)];
            Array.Copy(samples, output, samples.Length);
            return output;
        }

        /// <summary>
        /// Stretches the pause the voice already left at the end of each sentence. A sentence whose pause can't be found is
        /// left alone.
        /// </summary>
        public static float[] LengthenPauses(float[] samples, int rate, string text)
        {
            int frame = (int)(rate * FrameSeconds);
            int frames = samples.Length / frame;
            List<(int Start, int Length)> silences = new();
            int start = -1;
            for (int i = 0; i <= frames; i++)
            {
                bool silent = i < frames && Rms(samples, i * frame, frame) < SilenceLevel;
                if (silent && start < 0) start = i;
                if (silent || start < 0) continue;

                if (start > 0 && i < frames && i - start >= ShortestPauseFrames) silences.Add((start, i - start));
                start = -1;
            }

            SortedDictionary<int, int> added = new();
            foreach (float end in SentenceEnds(text))
            {
                (int Start, int Length) longest = default;
                foreach ((int Start, int Length) silence in silences)
                {
                    float middle = (silence.Start + silence.Length / 2f) / frames;
                    if (Math.Abs(middle - end) < PauseSearch && silence.Length > longest.Length) longest = silence;
                }

                int missing = (int)(PauseSeconds * rate) - longest.Length * frame;
                if (longest.Length > 0 && missing > 0) added[(longest.Start + longest.Length / 2) * frame] = missing;
            }

            List<float> output = new(samples.Length + added.Count * rate);
            int copied = 0;
            foreach (KeyValuePair<int, int> pause in added)
            {
                output.AddRange(new ArraySegment<float>(samples, copied, pause.Key - copied));
                output.AddRange(new float[pause.Value]);
                copied = pause.Key;
            }

            output.AddRange(new ArraySegment<float>(samples, copied, samples.Length - copied));
            return output.ToArray();
        }

        /// <summary>
        /// Moves the pitch without changing the pace or the voice's character: cuts the sound into grains of two pitch
        /// periods and lays them down again at the new spacing (PSOLA). Whatever has no pitch, an "s" or a silence, stays.
        /// </summary>
        public static float[] FlattenPitch(float[] samples, int rate, float movement, float semitones)
        {
            float[] pitch = TrackPitch(samples, rate);
            float middle = Median(pitch);
            if (middle <= 0f) return samples;

            List<int> marks = Marks(samples, rate, pitch);
            float shift = (float)Math.Pow(2, semitones / 12);
            float[] output = new float[samples.Length];
            float[] weight = new float[samples.Length];
            int nearest = 0;
            double at = marks[0];
            while (at < samples.Length)
            {
                while (nearest + 1 < marks.Count && Math.Abs(marks[nearest + 1] - at) <= Math.Abs(marks[nearest] - at)) nearest++;

                int mark = marks[nearest];
                int before = nearest > 0 ? mark - marks[nearest - 1] : marks[1] - mark;
                int after = nearest + 1 < marks.Count ? marks[nearest + 1] - mark : before;
                float hertz = PitchAt(pitch, mark, rate);
                bool voiced = hertz > 0f;
                // A sound without pitch goes back exactly where it was.
                int target = voiced ? (int)Math.Round(at) : mark;
                for (int i = -before; i < after; i++)
                {
                    int from = mark + i;
                    int to = target + i;
                    if (from < 0 || from >= samples.Length || to < 0 || to >= samples.Length) continue;

                    float window = 0.5f + 0.5f * (float)Math.Cos(Math.PI * i / (i < 0 ? before : after));
                    output[to] += samples[from] * window;
                    weight[to] += window;
                }

                if (voiced)
                {
                    float wanted = middle * (float)Math.Pow(hertz / middle, movement) * shift;
                    at += after * hertz / wanted;
                }
                else
                {
                    if (nearest + 1 >= marks.Count) break;
                    at = marks[nearest + 1];
                }
            }

            for (int i = 0; i < output.Length; i++) output[i] /= Math.Max(weight[i], 0.6f);
            return output;
        }

        /// <summary>The pitch in hertz every 10 ms, 0 where there is none.</summary>
        public static float[] TrackPitch(float[] samples, int rate)
        {
            // A quarter of the detail is plenty for a voice under 220 Hz, and 16 times as fast.
            int step = Math.Max(1, rate / 11025);
            float[] small = new float[samples.Length / step];
            for (int i = 0; i < small.Length; i++)
            {
                float sum = 0f;
                for (int j = 0; j < step; j++) sum += samples[i * step + j];
                small[i] = sum / step;
            }

            float smallRate = (float)rate / step;
            int shortest = (int)(smallRate / HighestPitch);
            int longest = (int)(smallRate / LowestPitch) + 1;
            int window = longest * 2;
            float[] pitch = new float[(int)(samples.Length / (rate * FrameSeconds)) + 1];
            float[] match = new float[longest + 2];
            for (int f = 0; f < pitch.Length; f++)
            {
                int from = (int)(f * FrameSeconds * smallRate) - (window + longest) / 2;
                if (from < 0 || from + window + longest + 1 >= small.Length) continue;
                if (Rms(small, from, window) < SilenceLevel * 2f) continue;

                float best = 0f;
                for (int lag = shortest - 1; lag <= longest + 1; lag++)
                {
                    match[lag] = Correlation(small, from, from + lag, window);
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

            return WithoutJumps(pitch);
        }

        /// <summary>One mark per pitch period, each on the same point of the wave; every 5 ms where there is no pitch.</summary>
        private static List<int> Marks(float[] samples, int rate, float[] pitch)
        {
            List<int> marks = new() { 0 };
            bool wasVoiced = false;
            while (true)
            {
                int last = marks[marks.Count - 1];
                float hertz = PitchAt(pitch, last, rate);
                int next;
                if (hertz <= 0f)
                {
                    next = last + rate / 200;
                }
                else
                {
                    int period = (int)(rate / hertz);
                    next = wasVoiced ? BestMatch(samples, last, period) : Peak(samples, last + period / 2, period);
                }

                if (next >= samples.Length) break;

                marks.Add(next);
                wasVoiced = hertz > 0f;
            }

            if (marks.Count == 1) marks.Add(samples.Length);
            return marks;
        }

        /// <summary>The point about one period on where the wave looks most like it does at <paramref name="mark"/>.</summary>
        private static int BestMatch(float[] samples, int mark, int period)
        {
            int half = period / 2;
            int slack = period / 6;
            if (mark - half < 0 || mark + period + slack + half >= samples.Length) return mark + period;

            int best = mark + period;
            float strongest = float.MinValue;
            for (int candidate = mark + period - slack; candidate <= mark + period + slack; candidate++)
            {
                float match = Correlation(samples, mark - half, candidate - half, period, 4);
                if (match <= strongest) continue;

                strongest = match;
                best = candidate;
            }

            return best;
        }

        private static int Peak(float[] samples, int from, int length)
        {
            int best = from;
            for (int i = from; i < Math.Min(from + length, samples.Length); i++)
            {
                if (best >= samples.Length || Math.Abs(samples[i]) > Math.Abs(samples[best])) best = i;
            }

            return best;
        }

        private static float PitchAt(float[] pitch, int sample, int rate) =>
            pitch[Math.Min(pitch.Length - 1, (int)(sample / (rate * FrameSeconds) + 0.5f))];

        /// <summary>Takes the middle of every five frames that have a pitch, so one misheard octave doesn't make the voice yelp.</summary>
        private static float[] WithoutJumps(float[] pitch)
        {
            float[] smooth = new float[pitch.Length];
            List<float> near = new(5);
            for (int i = 0; i < pitch.Length; i++)
            {
                if (pitch[i] <= 0f) continue;

                near.Clear();
                for (int j = Math.Max(0, i - 2); j <= Math.Min(pitch.Length - 1, i + 2); j++)
                {
                    if (pitch[j] > 0f) near.Add(pitch[j]);
                }

                near.Sort();
                smooth[i] = near[near.Count / 2];
            }

            return smooth;
        }

        /// <summary>The full stop of "Dr. Reyes" or of an initial.</summary>
        private static bool IsAbbreviation(string line, int stop)
        {
            if (line[stop] != '.') return false;
            int from = stop;
            while (from > 0 && char.IsLetter(line[from - 1])) from--;
            return line.Substring(from, stop - from) is "Dr" or "Mr" or "Mrs" or "Ms" or "St" or { Length: 1 };
        }

        private static float Median(float[] pitch)
        {
            List<float> voiced = new();
            foreach (float hertz in pitch)
            {
                if (hertz > 0f) voiced.Add(hertz);
            }

            voiced.Sort();
            return voiced.Count > 0 ? voiced[voiced.Count / 2] : 0f;
        }

        private static float[] Trim(float[] samples, int rate)
        {
            int first = 0;
            int last = samples.Length - 1;
            while (first < last && Math.Abs(samples[first]) < SilenceLevel) first++;
            while (last > first && Math.Abs(samples[last]) < SilenceLevel) last--;

            first = Math.Max(0, first - (int)(rate * StartSeconds));
            last = Math.Min(samples.Length, last + (int)(rate * EndSeconds));
            float[] trimmed = new float[last - first];
            Array.Copy(samples, first, trimmed, 0, trimmed.Length);
            return trimmed;
        }

        /// <summary>The same loudness for every line, measured on the speech and not the silence around it.</summary>
        private static float[] Level(float[] samples)
        {
            float loudest = 0f;
            foreach (float sample in samples) loudest = Math.Max(loudest, Math.Abs(sample));

            double sum = 0;
            int count = 0;
            foreach (float sample in samples)
            {
                if (Math.Abs(sample) <= loudest * 0.01f) continue;

                sum += sample * sample;
                count++;
            }

            if (count == 0) return samples;

            float gain = Loudness / (float)Math.Sqrt(sum / count);
            float[] level = new float[samples.Length];
            for (int i = 0; i < samples.Length; i++) level[i] = (float)Math.Tanh(samples[i] * gain);
            return level;
        }

        private static float Rms(float[] samples, int from, int length)
        {
            float sum = 0f;
            for (int i = from; i < from + length; i++) sum += samples[i] * samples[i];
            return (float)Math.Sqrt(sum / length);
        }

        private static float Correlation(float[] samples, int a, int b, int length, int step = 1)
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
