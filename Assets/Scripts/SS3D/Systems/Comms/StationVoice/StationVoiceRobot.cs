using SS3D.Systems.Settings;
using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Filter2 = SS3D.Systems.Comms.StationVoice.StationVoiceIntercom.Filter2;

namespace SS3D.Systems.Comms.StationVoice
{
    /// <summary>
    /// The robotic styles of the station's voice (<see cref="StationVoiceStyle"/>), put on a line before the wall panel's
    /// speaker. For any thread, as <see cref="StationVoicePitch"/>.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Fast)]
    internal static class StationVoiceRobot
    {
        /// <summary>The one note it speaks on: voice 9's own middle, and the same for every sentence of a line.</summary>
        internal const float Hertz = 91f;

        private const float RingFeedback = 0.62f;
        private const float RingShare = 0.55f;
        private const float WarbleShare = 0.22f;

        private const int Bands = 24;
        private const float LowestBand = 110f;
        private const float HighestBand = 7500f;
        /// <summary>How fast a band follows the voice; slower smears the words.</summary>
        private const float FollowHertz = 45f;
        private const float HissFromHertz = 3000f;
        private const float BuzzShareOfHalf = 0.55f;
        private const float VoiceShareOfHalf = 0.5f;

        /// <param name="flat">The line on one note, <see cref="Hertz"/>.</param>
        internal static float[] Metallic(float[] flat, int rate) => Run(flat, flat, rate, StationVoiceStyle.Metallic);

        /// <param name="line">The line with its own pitch.</param>
        internal static float[] Robotic(float[] line, int rate) => Run(line, line, rate, StationVoiceStyle.Robotic);

        internal static float[] HalfRobotic(float[] line, float[] flat, int rate) => Run(line, flat, rate, StationVoiceStyle.HalfRobotic);

        private static float[] Run(float[] line, float[] flat, int rate, StationVoiceStyle style)
        {
            UnsafeList<float> sound = StationVoicePitch.Copy(line);
            UnsafeList<float> note = StationVoicePitch.Copy(flat);
            try
            {
                if (style == StationVoiceStyle.Metallic) RingBurst(ref sound, rate);
                else BuzzBurst(ref sound, in note, rate, style == StationVoiceStyle.HalfRobotic);
                return StationVoicePitch.ToArray(in sound);
            }
            finally
            {
                sound.Dispose();
                note.Dispose();
            }
        }

        /// <summary>An echo of half a period, again and again, as in a metal tube, and a slow warble over it.</summary>
        [BurstCompile(FloatMode = FloatMode.Fast)]
        private static void RingBurst(ref UnsafeList<float> sound, int rate)
        {
            int delay = (int)(rate / (2f * Hertz));
            UnsafeList<float> ring = new(sound.Length, Allocator.Persistent);
            for (int i = 0; i < sound.Length; i++) ring.AddNoResize(sound[i] + (i >= delay ? RingFeedback * ring[i - delay] : 0f));

            float share = RingShare * StationVoiceIntercom.SpeechRms(in sound) / Math.Max(StationVoiceIntercom.SpeechRms(in ring), 1e-6f);
            double turn = Math.PI * Hertz / rate;
            for (int i = 0; i < sound.Length; i++)
            {
                float sample = sound[i] * (1f - RingShare) + ring[i] * share;
                sound[i] = sample * (1f - WarbleShare + WarbleShare * 1.41f * (float)Math.Sin(turn * i % (2 * Math.PI)));
            }

            ring.Dispose();
        }

        /// <summary>A vocoder: how loud the voice is in each band of tones sets how loud a buzz is there.</summary>
        [BurstCompile(FloatMode = FloatMode.Fast)]
        private static void BuzzBurst(ref UnsafeList<float> sound, in UnsafeList<float> flat, int rate, [MarshalAs(UnmanagedType.U1)] bool isHalf)
        {
            int length = sound.Length;
            UnsafeList<float> buzz = new(length, Allocator.Persistent);
            UnsafeList<float> output = new(length, Allocator.Persistent);
            output.Resize(length, NativeArrayOptions.ClearMemory);
            MakeBuzz(in sound, rate, ref buzz);

            float step = (float)Math.Pow(HighestBand / LowestBand, 1.0 / Bands);
            float low = LowestBand;
            UnsafeList<float> voice = new(length, Allocator.Persistent);
            UnsafeList<float> band = new(length, Allocator.Persistent);
            for (int b = 0; b < Bands; b++)
            {
                float middle = low * (float)Math.Sqrt(step);
                // Two of them in a row are this much narrower than one.
                Filter2 filter = Filter2.Band(middle, 0.644f * middle / (low * step - low), rate);
                voice.CopyFrom(in sound);
                StationVoiceIntercom.Filter(ref voice, filter);
                StationVoiceIntercom.Filter(ref voice, filter);
                Follow(ref voice, FollowHertz, rate);
                band.CopyFrom(in buzz);
                StationVoiceIntercom.Filter(ref band, filter);
                StationVoiceIntercom.Filter(ref band, filter);

                double sum = 0;
                for (int i = 0; i < length; i++) sum += band[i] * band[i];
                float even = 1f / (float)Math.Sqrt(sum / Math.Max(length, 1) + 1e-9);
                for (int i = 0; i < length; i++) output[i] += band[i] * even * Math.Max(voice[i], 0f);
                low *= step;
            }

            float gain = StationVoiceIntercom.SpeechRms(in sound) / Math.Max(StationVoiceIntercom.SpeechRms(in output), 1e-6f);
            for (int i = 0; i < length; i++)
                sound[i] = isHalf ? output[i] * gain * BuzzShareOfHalf + flat[i] * VoiceShareOfHalf : output[i] * gain;

            buzz.Dispose();
            output.Dispose();
            voice.Dispose();
            band.Dispose();
        }

        /// <summary>Two saws a hair apart, and a hiss in their place where the voice hisses, so that an "s" stays one.</summary>
        private static void MakeBuzz(in UnsafeList<float> voice, int rate, ref UnsafeList<float> buzz)
        {
            UnsafeList<float> high = new(voice.Length, Allocator.Persistent);
            UnsafeList<float> all = new(voice.Length, Allocator.Persistent);
            high.CopyFrom(in voice);
            all.CopyFrom(in voice);
            StationVoiceIntercom.Filter(ref high, Filter2.HighPass(HissFromHertz, 0.541f, rate));
            StationVoiceIntercom.Filter(ref high, Filter2.HighPass(HissFromHertz, 1.307f, rate));
            Follow(ref high, 35f, rate);
            Follow(ref all, 35f, rate);

            uint seed = 0x9E3779B9;
            for (int i = 0; i < voice.Length; i++)
            {
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                float noise = (seed / (float)uint.MaxValue * 2f - 1f) * 0.866f;
                float hiss = Math.Clamp((high[i] / (all[i] + 1e-4f) - 0.25f) * 3f, 0f, 1f);
                double turns = (double)i / rate * Hertz;
                float saw = (float)(turns % 1 + turns * 1.004 % 1) - 1f;
                buzz.AddNoResize(saw * (1f - hiss) + noise * (0.025f + hiss));
            }

            high.Dispose();
            all.Dispose();
        }

        /// <summary>Replaces a sound by how loud it is from moment to moment.</summary>
        private static void Follow(ref UnsafeList<float> sound, float hertz, int rate)
        {
            for (int i = 0; i < sound.Length; i++) sound[i] = Math.Abs(sound[i]);
            StationVoiceIntercom.Filter(ref sound, Filter2.LowPass(hertz, 0.707f, rate));
        }
    }
}
