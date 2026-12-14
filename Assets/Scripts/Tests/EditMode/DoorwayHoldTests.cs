using NUnit.Framework;
using SS3D.Systems.Furniture;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="DoorwayHold.Blocked"/>: an opening doorway holds a remote owner's step shut until the server tick it had
    /// seen is the door's clear time past the open: an airlock's leaf slide, nothing for a firelock.
    /// </summary>
    public class DoorwayHoldTests
    {
        private const float TickDelta = 1f / 30f;

        [Test]
        public void AnOwnerThatHasNotSeenTheOpen_IsHeld()
        {
            Assert.IsTrue(DoorwayHold.Blocked(100, 95, TickDelta, AirlockApproachLead.LeavesClearSeconds));
            Assert.IsTrue(DoorwayHold.Blocked(100, 99, TickDelta, 0f));
        }

        [Test]
        public void AnOwnerThatSawTheOpenJustNow_IsHeldWhileTheLeavesSlide()
        {
            Assert.IsTrue(DoorwayHold.Blocked(100, 100, TickDelta, AirlockApproachLead.LeavesClearSeconds));
            Assert.IsTrue(DoorwayHold.Blocked(100, 119, TickDelta, AirlockApproachLead.LeavesClearSeconds));
        }

        [Test]
        public void OnceTheLeavesClearedOnItsScreen_TheOwnerPasses()
        {
            Assert.IsFalse(DoorwayHold.Blocked(100, 120, TickDelta, AirlockApproachLead.LeavesClearSeconds));
            Assert.IsFalse(DoorwayHold.Blocked(100, 400, TickDelta, AirlockApproachLead.LeavesClearSeconds));
        }

        [Test]
        public void AFirelock_LetsTheOwnerThroughOnceItSawItDrop()
        {
            Assert.IsFalse(DoorwayHold.Blocked(100, 100, TickDelta, 0f));
        }
    }
}
