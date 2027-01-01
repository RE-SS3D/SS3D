using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SS3D.Systems.Comms;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The dots over the head of someone writing (comms.md §5): what a draft shows the others, what the server takes from a
    /// client, and who gets dots when places in the crowd cap run out.
    /// </summary>
    public class TypingIndicatorTests
    {
        private const string BubbleUssPath = "Content/Systems/UI/Comms/LocalSpeechBubbles/LocalSpeechBubble.uss";

        private static readonly ComposeRoute Local = new(null, null, string.Empty);

        [Test]
        public void Draft_TypesPausesAndStartsAgain()
        {
            TypingReporter reporter = new();
            Assert.AreEqual(TypingState.None, reporter.Read(null, Local, 0f), "closed");
            Assert.AreEqual(TypingState.Typing, reporter.Read(string.Empty, Local, 10f), "just opened");
            Assert.AreEqual(TypingState.Typing, reporter.Read("hel", Local, 12f));
            Assert.AreEqual(TypingState.Typing, reporter.Read("hel", Local, 12f + TypingReporter.PauseSeconds - 0.1f));
            Assert.AreEqual(TypingState.Paused, reporter.Read("hel", Local, 12f + TypingReporter.PauseSeconds));
            Assert.AreEqual(TypingState.Typing, reporter.Read("hell", Local, 30f), "a key starts it again");
            Assert.AreEqual(TypingState.None, reporter.Read(null, Local, 31f), "sent or cancelled");
            Assert.AreEqual(TypingState.Typing, reporter.Read(string.Empty, Local, 60f), "a new draft starts its own clock");
        }

        [Test]
        public void Draft_ToARadio_SaysSo()
        {
            CommsChannel radio = ScriptableObject.CreateInstance<CommsChannel>();
            ComposeRoute route = new(null, radio, string.Empty);
            TypingReporter reporter = new();

            Assert.AreEqual(TypingState.RadioTyping, reporter.Read("need a welder", route, 0f));
            Assert.AreEqual(TypingState.RadioPaused, reporter.Read("need a welder", route, TypingReporter.PauseSeconds));
            Object.DestroyImmediate(radio);
        }

        [TestCase(OocChannel.Ooc)]
        [TestCase(OocChannel.Looc)]
        [TestCase(OocChannel.Dead)]
        [TestCase(OocChannel.Admin)]
        [TestCase(OocChannel.Help)]
        public void Draft_OutOfCharacter_ShowsNothing(OocChannel channel)
        {
            Assert.AreEqual(TypingState.None, new TypingReporter().Read("brb", new ComposeRoute(channel, null, "brb"), 0f));
        }

        [TestCase("/")]
        [TestCase(":")]
        [TestCase("/oo")]
        [TestCase(" /oo")]
        [TestCase("/bug")]
        [TestCase("/bug the door ate me")]
        public void Draft_CommandOrUnfinishedWord_ShowsNothing(string draft)
        {
            // "/oo" still routes to local speech: without this, every /ooc line would flash dots over the writer's head.
            Assert.AreEqual(TypingState.None, new TypingReporter().Read(draft, Local, 0f));
        }

        [Test]
        public void Server_TakesOnlyNamedStates_FromSomeoneWhoCanSpeak()
        {
            Assert.AreEqual(TypingState.Paused, LocalSpeechEmitter.AcceptTyping(TypingState.Paused, canSpeak: true));
            Assert.AreEqual(TypingState.None, LocalSpeechEmitter.AcceptTyping(TypingState.Typing, canSpeak: false));
            Assert.AreEqual(TypingState.None, LocalSpeechEmitter.AcceptTyping((TypingState)200, canSpeak: true));
        }

        [TestCase(TypingState.Typing, false, true, 9.9f, true, TestName = "Dots_InSightAndReach_Show")]
        [TestCase(TypingState.RadioPaused, false, true, 9.9f, true, TestName = "Dots_OnTheRadioAndPaused_Show")]
        [TestCase(TypingState.Typing, false, false, 2f, false, TestName = "Dots_BehindAWall_DontShow")]
        [TestCase(TypingState.Typing, false, true, 10.1f, false, TestName = "Dots_PastTheReachOfSpeech_DontShow")]
        [TestCase(TypingState.Typing, true, true, 0f, false, TestName = "Dots_OverYourOwnHead_DontShow")]
        [TestCase(TypingState.None, false, true, 2f, false, TestName = "Dots_OfSomeoneNotWriting_DontShow")]
        public void Dots_AreSeenNotHeard(TypingState typing, bool isViewer, bool inSight, float distance, bool shown)
        {
            Assert.AreEqual(shown, TypingBubbles.ShowsDots(typing, isViewer, inSight, distance, reach: 10f));
        }

        [Test]
        public void Dots_TakeThePlacesTalkersLeave_NearestFirst()
        {
            Dictionary<string, float> distances = new() { ["far"] = 9f, ["near"] = 1f, ["middle"] = 4f };

            CollectionAssert.AreEqual(new[] { "near", "middle", "far" }, Pick(distances, talkingCount: 0));
            CollectionAssert.AreEqual(new[] { "near" }, Pick(distances, talkingCount: 2), "two others are talking");
            CollectionAssert.IsEmpty(Pick(distances, talkingCount: 3), "the cap is full");
            CollectionAssert.AreEqual(new[] { "far" }, Pick(distances, talkingCount: 3, "far"),
                "someone whose line shows already holds a place");
            CollectionAssert.AreEqual(new[] { "far", "near", "middle" }, Pick(distances, talkingCount: 1, "far"));
        }

        [Test]
        public void SheetStylesTheTypingChip()
        {
            string uss = File.ReadAllText(Path.Combine(Application.dataPath, BubbleUssPath));
            foreach (string cls in new[] { "comms-subtitle--typing", "comms-subtitle--typing-shown", "comms-subtitle--paused", "comms-subtitle__dot" })
            {
                Assert.That(uss, Does.Contain("." + cls + " {"), $"LocalSpeechBubble.uss has no rule for .{cls}");
            }
        }

        private static List<string> Pick(Dictionary<string, float> distances, int talkingCount, string talking = null) =>
            TypingBubbles.Pick(distances.Keys, each => each == talking, each => distances[each], talkingCount, maxVisible: 3);
    }
}
