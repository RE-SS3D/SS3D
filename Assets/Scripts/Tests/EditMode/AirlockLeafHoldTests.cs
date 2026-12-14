using NUnit.Framework;
using SS3D.Systems.Furniture;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="AirlockLeafHold.Blocked"/>: an opening airlock's leaves hold a remote owner's step shut until the server tick
    /// it had seen is <see cref="AirlockApproachLead.LeavesClearSeconds"/> past the open.
    /// </summary>
    public class AirlockLeafHoldTests
    {
        private const float TickDelta = 1f / 30f;

        [Test]
        public void AnOwnerThatHasNotSeenTheOpen_IsHeld()
        {
            Assert.IsTrue(AirlockLeafHold.Blocked(100, 95, TickDelta));
        }

        [Test]
        public void AnOwnerThatSawTheOpenJustNow_IsHeldWhileTheLeavesSlide()
        {
            Assert.IsTrue(AirlockLeafHold.Blocked(100, 100, TickDelta));
            Assert.IsTrue(AirlockLeafHold.Blocked(100, 119, TickDelta));
        }

        [Test]
        public void OnceTheLeavesClearedOnItsScreen_TheOwnerPasses()
        {
            Assert.IsFalse(AirlockLeafHold.Blocked(100, 120, TickDelta));
            Assert.IsFalse(AirlockLeafHold.Blocked(100, 400, TickDelta));
        }
    }
}
