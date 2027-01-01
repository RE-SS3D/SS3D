using System;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.StationVoice;
using SS3D.Systems.Settings;

namespace EditorTests
{
    public class StationVoiceShaperTests
    {
        private const int Rate = 44100;

        [TestCase("Hello.", 0)]
        [TestCase("Hull breach in Engineering. Stay calm.", 1)]
        [TestCase("Really? Yes! Pressure is 1.5 bar.", 2)]
        public void SentenceEnds_SkipsTheLastAndDecimals(string text, int expected) =>
            Assert.That(StationVoiceShaper.SentenceEnds(text), Has.Count.EqualTo(expected));

        [Test]
        public void LengthenPauses_StretchesTheSentenceEnd_NotTheComma()
        {
            // "I'm sorry, | but I can't open that door. | I think you know why."
            float[] line = Hum(0.6f, 100f).Concat(Silence(0.4f)).Concat(Hum(1.4f, 100f)).Concat(Silence(0.3f)).Concat(Hum(1f, 100f)).ToArray();

            float[] slow = StationVoiceShaper.LengthenPauses(line, Rate, "I'm sorry, but I can't open that door. I think you know why.");

            Assert.That((slow.Length - line.Length) / (float)Rate, Is.EqualTo(StationVoiceShaper.PauseSeconds - 0.3f).Within(0.03f));
            Assert.That(slow.Take((int)(2.4f * Rate)), Is.EqualTo(line.Take((int)(2.4f * Rate))));
        }

        [Test]
        public void LengthenPauses_NoPauseToFind_LeavesTheLine()
        {
            float[] line = Hum(2f, 100f);

            Assert.That(StationVoiceShaper.LengthenPauses(line, Rate, "One. Two."), Is.EqualTo(line));
        }

        [Test]
        public void FlattenPitch_HalvesTheMovementAndLowersTheVoice()
        {
            float[] line = Hum(1f, 90f).Concat(Hum(1f, 100f)).Concat(Hum(1f, 120f)).ToArray();

            float[] flat = StationVoiceShaper.FlattenPitch(line, Rate, 0.5f, -1f);

            float[] pitch = StationVoiceShaper.TrackPitch(flat, Rate);
            float down = MathF.Pow(2f, -1f / 12f);
            Assert.That(flat, Has.Length.EqualTo(line.Length));
            Assert.That(pitch[50], Is.EqualTo(100f * MathF.Sqrt(0.9f) * down).Within(1.5f));
            Assert.That(pitch[150], Is.EqualTo(100f * down).Within(1.5f));
            Assert.That(pitch[250], Is.EqualTo(100f * MathF.Sqrt(1.2f) * down).Within(1.5f));
        }

        [Test]
        public void Shape_SilenceOrNothing_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => StationVoiceShaper.Shape(new float[Rate], Rate, "Hello."));
            Assert.DoesNotThrow(() => StationVoiceShaper.Shape(new float[1], Rate, "Hello."));
        }

        [Test]
        public void Shape_IsLoudAndNeverClips()
        {
            float[] line = StationVoiceShaper.Shape(Hum(2f, 110f).Select(sample => sample * 0.1f).ToArray(), Rate, "Hello.");

            Assert.That(Level(line, 20000), Is.EqualTo(0.24f).Within(0.04f));
            Assert.That(line.Max(Math.Abs), Is.LessThan(1f));
        }

        [TestCase(StationVoiceStyle.Metallic)]
        [TestCase(StationVoiceStyle.Robotic)]
        [TestCase(StationVoiceStyle.HalfRobotic)]
        public void Shape_ARobotSpeaksOnOneNote_AsLoudAsTheVoice(StationVoiceStyle style)
        {
            float[] rising = Hum(0.7f, 80f).Concat(Hum(0.7f, 95f)).Concat(Hum(0.7f, 115f)).ToArray();

            float[] line = StationVoiceShaper.Shape(rising, Rate, "Hello.", style);

            float[] pitch = StationVoiceShaper.TrackPitch(line, Rate);
            foreach (int frame in new[] { 40, 105, 175 })
                Assert.That(pitch[frame], Is.EqualTo(91f).Within(2f), $"frame {frame}");
            Assert.That(Level(line, 20000), Is.EqualTo(0.24f).Within(0.05f));
            Assert.That(line.Max(Math.Abs), Is.LessThan(1f));
            Assert.DoesNotThrow(() => StationVoiceShaper.Shape(new float[Rate], Rate, "Hello.", style));
            Assert.DoesNotThrow(() => StationVoiceShaper.Shape(new float[1], Rate, "Hello.", style));
        }

        [TestCase(100f)]
        [TestCase(9000f)]
        public void Shape_ASmallSpeakerHasNoLowsOrHighs(float hertz)
        {
            // Mixed with a tone it does carry, which sets the loudness.
            float[] Tone(float tone) => Enumerable.Range(0, Rate).Select(i => 0.1f * MathF.Sin(2f * MathF.PI * tone * i / Rate)).ToArray();
            float[] line = StationVoiceShaper.Shape(Tone(1000f).Zip(Tone(hertz), (a, b) => a + b).ToArray(), Rate, "Hello.");

            Assert.That(Strength(line, hertz), Is.LessThan(0.1f * Strength(line, 1000f)));
        }

        [Test]
        public void RecordedAnnouncer_IsReplaced_ButNotTheChime()
        {
            Assert.That(CommsAudioTrackIds.IsRecordedAnnouncer(CommsAudioTrackIds.ShuttleCalled), Is.True);
            Assert.That(CommsAudioTrackIds.IsRecordedAnnouncer(CommsAudioTrackIds.StationAnnounce), Is.False);
            Assert.That(CommsAudioTrackIds.IsRecordedAnnouncer(string.Empty), Is.False);
        }

        private static float Level(float[] samples, int from) =>
            MathF.Sqrt(samples.Skip(from).Take(Rate).Average(sample => sample * sample));

        /// <summary>How much of one tone is in the middle of a sound.</summary>
        private static float Strength(float[] samples, float hertz)
        {
            double real = 0, imaginary = 0;
            for (int i = 10000; i < 30000; i++)
            {
                real += samples[i] * Math.Cos(2 * Math.PI * hertz * i / Rate);
                imaginary += samples[i] * Math.Sin(2 * Math.PI * hertz * i / Rate);
            }

            return (float)Math.Sqrt(real * real + imaginary * imaginary);
        }

        /// <summary>A buzz with overtones, as a throat makes.</summary>
        private static float[] Hum(float seconds, float hertz) => Enumerable.Range(0, (int)(seconds * Rate))
            .Select(i => Enumerable.Range(1, 8).Sum(k => 0.15f / k * MathF.Sin(2f * MathF.PI * k * hertz * i / Rate))).ToArray();

        private static float[] Silence(float seconds) => new float[(int)(seconds * Rate)];
    }
}
