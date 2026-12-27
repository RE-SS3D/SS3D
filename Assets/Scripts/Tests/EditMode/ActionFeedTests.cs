using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Settings;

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
