using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Voice;

namespace EditorTests
{
    public class VoiceTextFixesTests
    {
        [TestCase("Help, there's a Cindy in maintenance.", "Help, there's a syndie in maintenance.")]
        [TestCase("The bomb is in telecoms.", "The bomb is in telecomms.")]
        [TestCase("They've got the disc.", "They've got the disk.")]
        [TestCase("He discovered it.", "He discovered it.")]
        [TestCase("   ", "")]
        public void Apply_PutsTheGamesSpellingBack(string heard, string expected) =>
            Assert.That(VoiceTextFixes.Apply(heard), Is.EqualTo(expected));

        [Test]
        public void MicrophoneChoices_LeaveOutSpeakersAndTheSystemDefault()
        {
            string[] devices = { "Default Input Device", "Monitor of WH-1000XM3", "HD Pro Webcam C920", "WH-1000XM3" };

            Assert.That(VoiceMicrophone.Choices(devices), Is.EqualTo(new[] { "HD Pro Webcam C920", "WH-1000XM3" }));
        }

        [Test]
        public void Apply_LineThatFits_IsLeftWhole()
        {
            string line = new('a', CommsSubSystem.MaxMessageLength);

            Assert.That(VoiceTextFixes.Apply(line), Is.EqualTo(line));
        }

        [TestCase(5)]
        [TestCase(400)]
        public void Apply_OverlongLine_IsCutToWhatChatSends(int wordLength)
        {
            string line = string.Join(" ", Enumerable.Repeat(new string('a', wordLength), 100));

            string cut = VoiceTextFixes.Apply(line);

            Assert.That(cut.Length, Is.LessThanOrEqualTo(CommsSubSystem.MaxMessageLength));
            Assert.That(cut, Does.EndWith("a…"));
            if (wordLength < CommsSubSystem.MaxMessageLength) Assert.That((cut.Length - 1) % (wordLength + 1), Is.EqualTo(wordLength), "cut inside a word");
        }

        [TestCase(0, 0, 100, 0)]
        [TestCase(10, 40, 100, 30)]
        [TestCase(90, 20, 100, 30)]
        public void RecordingThatWrapsAround_IsMeasuredToTheEnd(int from, int to, int length, int expected) =>
            Assert.AreEqual(expected, VoiceMicrophone.Span(from, to, length));
    }
}
