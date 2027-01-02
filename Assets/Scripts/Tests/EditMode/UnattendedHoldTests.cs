using NUnit.Framework;
using SS3D.Systems.Rounds;

namespace SS3D.Tests.EditMode
{
    public sealed class UnattendedHoldTests
    {
        [Test]
        public void Hold_WithNoAdminOnline_LapsesOnce_AfterTheWait()
        {
            UnattendedHold hold = new();
            for (int i = 1; i < UnattendedHold.Seconds; i++)
                Assert.IsFalse(hold.Tick(heldByAdmin: true, adminOnline: false), $"second {i}");

            Assert.IsTrue(hold.Tick(true, false));
            Assert.IsFalse(hold.Tick(false, false));
        }

        [TestCase(true, true)]
        [TestCase(false, false)]
        public void AdminOnline_OrNoHold_StartsTheWaitOver(bool heldByAdmin, bool adminOnline)
        {
            UnattendedHold hold = new();
            for (int i = 1; i < UnattendedHold.Seconds; i++)
                hold.Tick(true, false);

            Assert.IsFalse(hold.Tick(heldByAdmin, adminOnline));
            for (int i = 1; i < UnattendedHold.Seconds; i++)
                Assert.IsFalse(hold.Tick(true, false), $"second {i}");

            Assert.IsTrue(hold.Tick(true, false));
        }
    }
}
