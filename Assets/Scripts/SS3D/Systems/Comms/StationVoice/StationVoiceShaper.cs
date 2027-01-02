using SS3D.Systems.Settings;
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>
    /// Makes a plain voice sound calm in the wrong way (comms.md §8): it waits a little too long between sentences, and
    /// its pitch moves half as much. Then it comes through a wall panel's speaker. Plain maths on samples, for any thread.
    /// </summary>
    public static class StationVoiceShaper
    {
        /// <summary>How long it waits between sentences.</summary>
        public const float PauseSeconds = 0.65f;
        /// <summary>How much of its pitch movement is left: 1 is all of it, 0 a monotone.</summary>
        public const float PitchMovement = 0.5f;
        /// <summary>How far the voice is moved up or down: not at all (owner, 2027-01-01).</summary>
        public const float PitchSemitones = 0f;

        private const float FrameSeconds = StationVoicePitch.FrameSeconds;
        private const float SilenceLevel = StationVoicePitch.SilenceLevel;
        /// <summary>What <see cref="Trim"/> leaves of the silence before and after.</summary>
        private const float StartSeconds = 1f / 30f;
        private const float EndSeconds = 1f / 12f;
        private const float Loudness = 0.12f;
        /// <summary>Shorter silences are the closed lips of a "p" or "b", not a pause.</summary>
        private const int ShortestPauseFrames = 12;
        /// <summary>How far from where its text puts it a sentence's end may lie, as a share of the line.</summary>
        private const float PauseSearch = 0.15f;

        /// <summary>The whole treatment: even loudness, no silence at the ends, longer pauses, flatter pitch or a robot's, a wall panel's speaker.</summary>
        public static float[] Shape(float[] samples, int rate, string text, StationVoiceStyle style = StationVoiceStyle.Natural)
        {
            float[] line = LengthenPauses(Trim(Level(samples), rate), rate, text);
            return style switch
            {
                StationVoiceStyle.Metallic => StationVoiceIntercom.Apply(StationVoiceRobot.Metallic(OnOneNote(line, rate), rate), rate),
                StationVoiceStyle.Robotic => StationVoiceIntercom.Apply(StationVoiceRobot.Robotic(line, rate), rate, isRobot: true),
                StationVoiceStyle.HalfRobotic => StationVoiceIntercom.Apply(StationVoiceRobot.HalfRobotic(line, OnOneNote(line, rate), rate), rate, isRobot: true),
                _ => StationVoiceIntercom.Apply(FlattenPitch(line, rate, PitchMovement, PitchSemitones), rate),
            };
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

            return StationVoicePitch.Move(samples, rate, pitch, middle, movement, (float)Math.Pow(2, semitones / 12));
        }

        /// <summary>The same note for every sentence, whatever its own middle was.</summary>
        private static float[] OnOneNote(float[] samples, int rate)
        {
            float[] pitch = TrackPitch(samples, rate);
            return Median(pitch) <= 0f ? samples : StationVoicePitch.Move(samples, rate, pitch, StationVoiceRobot.Hertz, 0f, 1f);
        }

        /// <summary>The pitch in hertz every 10 ms, 0 where there is none.</summary>
        public static float[] TrackPitch(float[] samples, int rate) => WithoutJumps(StationVoicePitch.Track(samples, rate));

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
    }
}
