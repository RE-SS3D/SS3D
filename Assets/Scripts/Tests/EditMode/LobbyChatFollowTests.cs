using NUnit.Framework;
using SS3D.UI.Lobby;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The lobby chat log's follow-the-bottom state (<see cref="LobbyChatFollow"/>): the owner's "chat does not
    /// auto-scroll to a new message even at the bottom", and the "N new messages" pill.
    /// </summary>
    public sealed class LobbyChatFollowTests
    {
        [Test]
        public void Starts_FollowingWithNothingUnread()
        {
            LobbyChatFollow follow = new();
            Assert.IsTrue(follow.Following);
            Assert.AreEqual(0, follow.Unread);
        }

        [Test]
        public void LinesAddedWhileFollowing_KeepFollowingAndAreNotUnread()
        {
            LobbyChatFollow follow = new();
            follow.Scrolled(100f, 100f);
            follow.LinesAdded(1);
            follow.LinesAdded(3);
            Assert.IsTrue(follow.Following);
            Assert.AreEqual(0, follow.Unread);
        }

        [Test]
        public void LayoutGrowthAfterALine_DoesNotStopFollowing()
        {
            // The old check measured after the add: the log's end had moved one line (16 px) away from the offset, which
            // read as "scrolled up" and stopped the log following after its first new line. Growth moves no scroller, so
            // nothing reports it: the decision stays what the reader did.
            LobbyChatFollow follow = new();
            follow.Scrolled(100f, 100f);
            follow.LinesAdded(1);
            Assert.IsFalse(LobbyChatFollow.AtBottom(100f, 116f), "measured after the add, the log looks scrolled up");
            Assert.IsTrue(follow.Following, "but the reader never scrolled, so it keeps following");
        }

        [Test]
        public void ScrollingUp_StopsFollowing_AndNewLinesCount()
        {
            LobbyChatFollow follow = new();
            follow.Scrolled(40f, 100f);
            Assert.IsFalse(follow.Following);

            follow.LinesAdded(2);
            follow.LinesAdded(1);
            Assert.AreEqual(3, follow.Unread);
            Assert.IsFalse(follow.Following, "lines arriving don't pull a reader who is further up");
        }

        [Test]
        public void ReachingTheBottom_FollowsAgainAndReadsEverything()
        {
            LobbyChatFollow follow = new();
            follow.Scrolled(40f, 100f);
            follow.LinesAdded(5);

            follow.Scrolled(100f, 100f);
            Assert.IsTrue(follow.Following);
            Assert.AreEqual(0, follow.Unread);
        }

        [Test]
        public void TheBottomHasAFewPixelsOfSlack()
        {
            Assert.IsTrue(LobbyChatFollow.AtBottom(96f, 100f));
            Assert.IsFalse(LobbyChatFollow.AtBottom(95f, 100f));
            Assert.IsTrue(LobbyChatFollow.AtBottom(0f, 0f), "a log with nothing to scroll is at its bottom");
        }

        [Test]
        public void JumpToBottom_FollowsAndReadsEverything()
        {
            // Sending a line, pressing the pill or opening the tab.
            LobbyChatFollow follow = new();
            follow.Scrolled(40f, 100f);
            follow.LinesAdded(4);

            follow.JumpToBottom();
            Assert.IsTrue(follow.Following);
            Assert.AreEqual(0, follow.Unread);
        }

        [Test]
        public void NoLinesAdded_ChangesNothing()
        {
            LobbyChatFollow follow = new();
            follow.Scrolled(40f, 100f);
            follow.LinesAdded(0);
            follow.LinesAdded(-2);
            Assert.AreEqual(0, follow.Unread);
        }

        [Test]
        public void PillText_IsSingularForOne()
        {
            Assert.AreEqual("1 new message", LobbyChatFollow.PillText(1));
            Assert.AreEqual("2 new messages", LobbyChatFollow.PillText(2));
            Assert.AreEqual("12 new messages", LobbyChatFollow.PillText(12));
        }
    }
}
