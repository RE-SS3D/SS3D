using System;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.StationVoice;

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
        public void RecordedAnnouncer_IsReplaced_ButNotTheChime()
        {
            Assert.That(CommsAudioTrackIds.IsRecordedAnnouncer(CommsAudioTrackIds.ShuttleCalled), Is.True);
            Assert.That(CommsAudioTrackIds.IsRecordedAnnouncer(CommsAudioTrackIds.StationAnnounce), Is.False);
            Assert.That(CommsAudioTrackIds.IsRecordedAnnouncer(string.Empty), Is.False);
        }

        /// <summary>A buzz with overtones, as a throat makes.</summary>
        private static float[] Hum(float seconds, float hertz) => Enumerable.Range(0, (int)(seconds * Rate))
            .Select(i => Enumerable.Range(1, 8).Sum(k => 0.15f / k * MathF.Sin(2f * MathF.PI * k * hertz * i / Rate))).ToArray();

        private static float[] Silence(float seconds) => new float[(int)(seconds * Rate)];
    }
}
