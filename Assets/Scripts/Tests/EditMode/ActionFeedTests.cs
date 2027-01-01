using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Comms;
using SS3D.Systems.Settings;
using SS3D.Systems.Substances;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// What the action feed shows (action-messages.md §5) and how its lines sit in the chat window's log (§6).
    /// </summary>
    public class ActionFeedTests
    {
        private static string[] Texts(ActionFeedModel feed) => feed.Lines.Select(line => line.Text).ToArray();

        private static OocChatMessage Chat(long id, string text) => new() { Id = id, Channel = OocChannel.Ooc, Sender = "x", Text = text };

        [Test]
        public void TheNewestLineIsOnTopAndEachGoesAfterItsTime()
        {
            ActionFeedModel feed = new();
            feed.Add("a", ActionFeedKind.Routine, gesture: false, 0f);
            feed.Add("b", ActionFeedKind.Routine, gesture: false, 1f);
            CollectionAssert.AreEqual(new[] { "b", "a" }, Texts(feed));

            feed.Expire(ActionFeedModel.ShowSeconds);
            CollectionAssert.AreEqual(new[] { "b" }, Texts(feed));
            Assert.AreEqual(1f, feed.Lines[0].Opacity(1f));
            Assert.AreEqual(0f, feed.Lines[0].Opacity(1f + ActionFeedModel.ShowSeconds));
        }

        [Test]
        public void ALineThatIsStillUpIsCountedNotStacked()
        {
            ActionFeedModel feed = new();
            feed.Add("a", ActionFeedKind.Routine, gesture: false, 0f);
            feed.Add("b", ActionFeedKind.Routine, gesture: false, 1f);
            feed.Add("a", ActionFeedKind.Routine, gesture: false, 4f);

            CollectionAssert.AreEqual(new[] { "a", "b" }, Texts(feed));
            Assert.AreEqual(2, feed.Lines[0].Count);
            feed.Expire(7f);
            CollectionAssert.AreEqual(new[] { "a" }, Texts(feed), "its time starts over");
        }

        [Test]
        public void TwoPeopleWhoReadTheSameAreNotCountedAsOne()
        {
            ActionFeedModel feed = new();
            feed.Add("someone flicks the switch", ActionFeedKind.Routine, gesture: false, 0f, actorId: 1);
            feed.Add("someone flicks the switch", ActionFeedKind.Routine, gesture: false, 1f, actorId: 2);
            feed.Add("someone flicks the switch", ActionFeedKind.Routine, gesture: false, 2f, actorId: 1);

            CollectionAssert.AreEqual(new[] { 2, 1 }, feed.Lines.Select(line => line.Count).ToArray());
        }

        [Test]
        public void ALinesKindFollowsWhoDidItToWhom()
        {
            GameObject viewerBody = new("viewer");
            GameObject otherBody = new("other");
            try
            {
                NetworkObject viewer = viewerBody.AddComponent<NetworkObject>();
                NetworkObject other = otherBody.AddComponent<NetworkObject>();
                ActionFeedKind Kind(string key, NetworkObject actor, NetworkObject target) => ActionFeedModel.KindOf(new ActionLine(
                    key, ActionMessageSubSystem.IsAimedAtViewer(actor, target, target == viewer), ActionMessageKeys.IsHostile(key),
                    actorId: actor == null ? ActionLine.NoActor : actor == viewer ? 1 : 2));

                Assert.AreEqual(ActionFeedKind.Routine, Kind(PourLines.PouredInto, null, viewer), "what came of your own pour");
                Assert.AreEqual(ActionFeedKind.Routine, Kind(ActionMessageKeys.DrowsyFelt, null, viewer), "what your body feels");
                Assert.AreEqual(ActionFeedKind.Hostile, Kind(ActionMessageKeys.ShockFelt, null, viewer), "what hurts you");
                Assert.AreEqual(ActionFeedKind.Hostile, Kind(ActionMessageKeys.CrushFelt, null, viewer), "what hurts you");
                Assert.AreEqual(ActionFeedKind.Routine, Kind(ActionMessageKeys.PointAtSelf, viewer, viewer), "what you do to yourself");
                Assert.AreEqual(ActionFeedKind.Routine, Kind(ActionMessageKeys.TakeOpen, viewer, other), "what you do to someone else");
                Assert.AreEqual(ActionFeedKind.AimedAtYou, Kind(ActionMessageKeys.Hug, other, viewer));
                Assert.AreEqual(ActionFeedKind.Hostile, Kind(ActionMessageKeys.TakeOpen, other, viewer));
                Assert.AreEqual(ActionFeedKind.Routine, Kind(ActionMessageKeys.TakeOpen, other, other), "done to someone else");
            }
            finally
            {
                Object.DestroyImmediate(viewerBody);
                Object.DestroyImmediate(otherBody);
            }
        }

        [Test]
        public void ARefusalIsAWarningAndNamesOnlyTheItem()
        {
            string[] refusals = ActionMessageKeys.All.Select(line => line.Key).Where(ActionMessageKeys.IsRefusal).ToArray();
            CollectionAssert.IsSupersetOf(refusals, new[]
            {
                PourLines.IsFull, PourLines.IsEmpty, PourLines.IsSealed, PourLines.IsFrozen, PourLines.StomachFull,
                PillLines.StomachFull, PillLines.NoRoom, ActionMessageKeys.TooFull, SmokingLines.PackEmpty, ActionMessageKeys.OtherHandBusy,
            });
            foreach (string key in new[] { PourLines.PouredInto, PourLines.FilledFrom, PourLines.Drank, PourLines.Opened, PillLines.Dissolved, null })
            {
                Assert.IsFalse(ActionMessageKeys.IsRefusal(key), key);
            }

            foreach (string key in refusals.Append(ActionMessageKeys.BotLocked))
            {
                string warning = ActionMessageSubSystem.Format(key, "ACTOR", "TARGET", "cup", "25 mL");
                StringAssert.DoesNotContain("ACTOR", warning, "a warning has no actor to name");
                StringAssert.DoesNotContain("TARGET", warning);
                StringAssert.DoesNotContain("25 mL", warning, "nothing moved");
            }
        }

        [Test]
        public void AStackThatWontJoinSaysWhichIsInHand()
        {
            Assert.AreEqual("The white floor tile doesn't stack with the grey floor tile in your hand.",
                ActionMessageSubSystem.Format(ActionMessageKeys.StackDifferent, "grey floor tile", string.Empty, "white floor tile"));
            Assert.AreEqual("That's too many: one stack holds 20.",
                ActionMessageSubSystem.Format(ActionMessageKeys.StackTooMany, "20", string.Empty, "white floor tile"));
        }

        [Test]
        public void AFullFeedDropsRoutineLinesBeforeWhatWasDoneToYou()
        {
            ActionFeedModel feed = new();
            feed.Add("taken", ActionFeedKind.Hostile, gesture: false, 0f);
            feed.Add("old", ActionFeedKind.Routine, gesture: false, 0f);
            for (int i = 0; i < ActionFeedModel.MaxShown; i++)
            {
                feed.Add("routine " + i, ActionFeedKind.Routine, gesture: false, 1f);
            }

            Assert.AreEqual(ActionFeedModel.MaxShown, feed.Lines.Count);
            CollectionAssert.Contains(Texts(feed), "taken");
            CollectionAssert.DoesNotContain(Texts(feed), "old");
            CollectionAssert.DoesNotContain(Texts(feed), "routine 0", "the oldest routine line goes next");
        }

        [Test]
        public void TheLogKeepsActionLinesWhereTheyArrived()
        {
            ClientChatLog log = new(10);
            log.AddAction("before any chat");
            log.Add(Chat(5, "five"));
            log.AddAction("after five");
            log.Add(Chat(6, "six"));
            log.Add(Chat(2, "replayed"));

            CollectionAssert.AreEqual(new[] { "before any chat", "replayed", "five", "after five", "six" },
                log.Messages.Select(message => message.Text).ToArray());
            Assert.AreEqual(6, log.LastChatId, "the server is asked for history after its own newest line");
            CollectionAssert.AllItemsAreUnique(log.Messages.Select(message => message.Id).ToArray());
        }

        [Test]
        public void ABusyRoomCannotPushTheTalkOutOfTheLog()
        {
            ClientChatLog log = new(3);
            log.Add(Chat(1, "hello"));
            for (int i = 0; i < 5; i++)
            {
                log.AddAction("action " + i);
            }

            CollectionAssert.AreEqual(new[] { "hello", "action 2", "action 3", "action 4" },
                log.Messages.Select(message => message.Text).ToArray());
        }

        [Test]
        public void TheLogsVersionMovesOnlyWhenItsLinesDo()
        {
            ClientChatLog log = new(10);
            log.Add(Chat(1, "hello"));
            int version = log.Version;
            Assert.IsFalse(log.Add(Chat(1, "hello")), "a duplicate");
            log.AddAction(string.Empty);
            Assert.AreEqual(version, log.Version);
            log.AddAction("waves");
            Assert.AreNotEqual(version, log.Version);
        }

        [Test]
        public void ABusyRoomCannotPushTheTalkOutOfTheOpenColumn()
        {
            ClientChatLog log = new(50);
            log.Add(Chat(1, "hello"));
            for (int i = 0; i < OocColumnModel.RecallLines; i++)
            {
                log.AddAction("action " + i);
            }

            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();
            column.Collect(0f, recalled: true, log.Messages, shown);
            Assert.AreEqual("hello", shown[0].Message.Text);
            Assert.AreEqual(1 + OocColumnModel.RecallActionLines, shown.Count);
            Assert.AreEqual("action " + (OocColumnModel.RecallLines - 1), shown[shown.Count - 1].Message.Text, "the newest stay");

            column.Hidden = OocColumnFilter.Ooc;
            column.Collect(0f, recalled: true, log.Messages, shown);
            Assert.AreEqual(OocColumnModel.RecallLines, shown.Count, "with no talk to show, the action lines get the room");
        }

        // The heights: 43 is what the smallest panel leaves its lines, one line of talk; 337 is the default place at 1080p.
        [TestCase(43f, 20, 0)]
        [TestCase(100f, 20, 2)]
        [TestCase(100f, 90, 1)]
        [TestCase(337f, 20, OocColumnModel.RecallActionLines)]
        public void AShortPanelKeepsTheLastLineOfTalk(float room, int letters, int actions)
        {
            ClientChatLog log = new(50);
            log.Add(Chat(1, "hello"));
            for (int i = 0; i < 10; i++)
            {
                log.AddAction(new string('x', letters));
            }

            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();
            column.Collect(0f, recalled: true, log.Messages, shown, room: room);
            Assert.AreEqual("hello", shown[0].Message.Text);
            Assert.AreEqual(1 + actions, shown.Count);
        }

        // An admin's message takes 68 px, a line of talk 46 and an action line 24; 421 is the full height at 1080p.
        [TestCase(114f, 1, 1, 0)]
        [TestCase(421f, 6, 4, 6)]
        [TestCase(200f, 0, 0, 5)]
        [TestCase(43f, 1, 0, 0)]
        public void AnAdminsMessageIsNotPushedOutOfTheOpenColumn(float room, int talkSaid, int talk, int actions)
        {
            OocColumnModel column = new();
            column.Receive(new OocChatMessage { Id = 1, Channel = OocChannel.Help, Sender = "admin", Text = "please stop", Persistent = true }, 0f);
            ClientChatLog log = new(50);
            for (int i = 0; i < talkSaid; i++)
            {
                log.Add(Chat(2 + i, "hello"));
            }

            for (int i = 0; i < 10; i++)
            {
                log.AddAction("waves");
            }

            List<OocColumnModel.Shown> shown = new();
            column.Collect(0f, recalled: true, log.Messages, shown, room: room);
            Assert.IsTrue(shown[0].Pinned);
            Assert.AreEqual(talk, shown.Count(line => line.Message.Channel == OocChannel.Ooc));
            Assert.AreEqual(actions, shown.Count(line => line.Message.Channel == OocChannel.Action));

            column.Dismiss(1);
            column.Collect(0f, recalled: true, log.Messages, shown, room: room);
            Assert.AreEqual(talkSaid, shown.Count(line => line.Message.Channel == OocChannel.Ooc), "read, it makes way");
        }

        [Test]
        public void ALongLastLineOfTalkIsNotCutOffByActionLines()
        {
            ClientChatLog log = new(50);
            log.Add(Chat(1, new string('x', 140)));
            log.AddAction("waves");
            log.AddAction("bows");
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();

            column.Collect(0f, recalled: true, log.Messages, shown, room: 105f);
            CollectionAssert.AreEqual(new[] { 140, 4 }, shown.Select(line => line.Message.Text.Length).ToArray(), "78 px of talk leave room for one");
        }

        [Test]
        public void AColumnKeptInViewDoesNotRepeatTheFeed()
        {
            ClientChatLog log = new(10);
            log.Add(Chat(1, "hello"));
            log.AddAction("waves");
            log.Add(Chat(2, "bye"));
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();

            column.Collect(0f, recalled: true, log.Messages, shown, withActions: false);
            CollectionAssert.AreEqual(new[] { "hello", "bye" }, shown.Select(line => line.Message.Text).ToArray());
        }

        [Test]
        public void TheActionChipHidesActionLinesInTheColumn()
        {
            ClientChatLog log = new(10);
            log.Add(Chat(1, "hello"));
            log.AddAction("waves");
            OocColumnModel column = new();
            List<OocColumnModel.Shown> shown = new();

            column.Collect(0f, recalled: true, log.Messages, shown);
            Assert.AreEqual(2, shown.Count);
            Assert.AreEqual("ACTION", OocChatFormat.Tag(shown[1].Message.Channel));
            Assert.AreEqual(string.Empty, OocChatFormat.SenderName(shown[1].Message), "the words name who acts");

            column.Hidden = OocColumnFilter.Action;
            column.Collect(0f, recalled: true, log.Messages, shown);
            CollectionAssert.AreEqual(new[] { "hello" }, shown.Select(line => line.Message.Text).ToArray());
        }
    }
}
