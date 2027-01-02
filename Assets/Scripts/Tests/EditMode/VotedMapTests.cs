using NUnit.Framework;
using SS3D.Systems.Rounds;

namespace SS3D.Tests.EditMode
{
    /// <summary>When a map the players voted for gives way to the one before it (round-config.md §7a).</summary>
    public sealed class VotedMapTests
    {
        private VotedMap _voted;

        [SetUp]
        public void SetUp()
        {
            _voted = new VotedMap();
            _voted.Choose("voted", "old");
        }

        [Test]
        public void TheVotedMapFails_GivesWayOnce()
        {
            Assert.IsTrue(_voted.TryDrop("voted", out string before));
            Assert.AreEqual("old", before);
            Assert.IsFalse(_voted.TryDrop("voted", out _), "it was dropped already");
        }

        [Test]
        public void AnotherMapFails_TheVotedOneKeepsItsTry()
        {
            Assert.IsFalse(_voted.TryDrop("old", out _), "it was loading when the vote closed");
            Assert.IsTrue(_voted.TryDrop("voted", out string before));
            Assert.AreEqual("old", before);
        }

        [Test]
        public void ARoundStartedOnIt_LaterFailuresAreNotTheVotes()
        {
            _voted.Started("old");
            _voted.Started("voted");
            Assert.IsFalse(_voted.TryDrop("voted", out _));
        }

        [Test]
        public void ARoundStartedOnAnotherMap_TheVotedOneKeepsItsTry()
        {
            _voted.Started("old");
            Assert.IsTrue(_voted.TryDrop("voted", out _));
        }

        [Test]
        public void AnAdminChose_NothingIsUndone()
        {
            _voted.Forget();
            Assert.IsFalse(_voted.TryDrop("voted", out _));
        }

        [Test]
        public void VotedOverAPickNobodyTried_GoesBackPastIt()
        {
            _voted.Choose("third", "voted");
            Assert.IsTrue(_voted.TryDrop("third", out string before));
            Assert.AreEqual("old", before);
        }

        [Test]
        public void ThePick_IsPromised_UntilARoundStartsOnIt()
        {
            Assert.AreEqual("voted", _voted.Pick);
            _voted.Started("old");
            Assert.AreEqual("voted", _voted.Pick);
            _voted.Started("voted");
            Assert.IsNull(_voted.Pick);
        }

        [Test]
        public void VotedForTheMapAlreadySet_IsAPromiseToo_ButHasNoneToGoBackTo()
        {
            _voted.Forget();
            Assert.IsNull(_voted.Pick, "an admin chose");
            _voted.Keep("current");
            Assert.AreEqual("current", _voted.Pick);
            Assert.IsFalse(_voted.TryDrop("current", out _));
            _voted.Started("current");
            Assert.IsNull(_voted.Pick);
        }

        [Test]
        public void VotedOverAnAdminsChoice_GoesBackToThat()
        {
            _voted.Forget();
            _voted.Choose("third", "admins");
            Assert.IsTrue(_voted.TryDrop("third", out string before));
            Assert.AreEqual("admins", before);
        }
    }
}
