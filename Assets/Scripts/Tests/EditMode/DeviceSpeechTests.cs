using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.StationVoice;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Lines a device says out loud: who gets them, and where they are read (chat-audio-screens.md).</summary>
    public class DeviceSpeechTests
    {
        [TestCase(960f, 600f, 960f, 600f, Description = "on the screen: left alone")]
        [TestCase(-400f, 600f, 330f, 600f, Description = "off to the left")]
        [TestCase(5000f, 5000f, 1590f, 990f, Description = "off the top right corner")]
        [TestCase(960f, -900f, 960f, 150f, Description = "behind the viewer: above the hands")]
        public void ALineFromOutOfThePicture_IsReadAtItsEdge(float x, float y, float shownX, float shownY) =>
            Assert.AreEqual(new Vector2(shownX, shownY), LocalSpeechAnchor.Inside(new Vector2(x, y), new Vector2(1920f, 1080f)));

        [TestCase(true, false, 3.5f, false, Description = "the voice is being made: the words wait for it")]
        [TestCase(true, false, 4.5f, true, Description = "a slow computer: read it meanwhile")]
        [TestCase(true, true, 5f, false, Description = "another line is being spoken: its turn comes")]
        [TestCase(true, true, 9f, true, Description = "its turn came too late")]
        [TestCase(false, false, 0f, true, Description = "no voice: at once")]
        public void TheWordsShowAsTheVoiceBegins(bool hasVoiceComing, bool isSpeaking, float waited, bool isDue) =>
            Assert.AreEqual(isDue, DeviceSpeech.IsTextDue(hasVoiceComing, isSpeaking, waited));

        [Test]
        public void ALineBeginsBeforeItsEndIsMade_AndAFailedSentenceIsSkipped()
        {
            StationVoiceLine line = new(3);
            Assert.IsFalse(line.TryTake(out _, out _));
            line.Finish(0, new[] { 1f }, 100);
            Assert.IsTrue(line.TryTake(out float[] samples, out int rate));
            Assert.AreEqual((1, 100), (samples.Length, rate));
            Assert.IsFalse(line.TryTake(out _, out _), "the second isn't ready");
            line.Finish(2, new[] { 1f, 2f }, 100);
            Assert.IsFalse(line.TryTake(out _, out _), "in order");
            line.Fail(1, new System.InvalidOperationException("no sound"));
            Assert.IsTrue(line.TryTake(out samples, out _));
            Assert.IsEmpty(samples);
            Assert.AreEqual("no sound", line.Error.Message);
            Assert.IsTrue(line.TryTake(out samples, out _));
            Assert.AreEqual(2, samples.Length);
            Assert.IsTrue(line.IsDone);
        }

        [Test]
        public void SomeoneNearSeveral_HearsTheNearest_AndNobodyOutOfReach()
        {
            DeviceSpeechSource[] points = { new(new Vector3(10f, 0f, 0f)), new(new Vector3(4f, 0f, 0f), Vector3.one) };
            Assert.IsTrue(DeviceSpeechChannel.TryNearest(points, Vector3.zero, 15f, out DeviceSpeechSource nearest));
            Assert.AreEqual(points[1], nearest);
            Assert.IsFalse(DeviceSpeechChannel.TryNearest(points, new Vector3(-20f, 0f, 0f), 15f, out _));
        }
    }
}
