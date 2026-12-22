using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;

namespace EditorTests
{
    /// <summary>
    /// The shock's clock (<see cref="ShockSpasm"/>, combat.md §5): full and stiff at first, then fading to nothing, and the
    /// same shock heard twice on a host starts once.
    /// </summary>
    public class ShockSpasmTests
    {
        [Test]
        public void AShock_IsStiffAtFirst_ThenFades_AndEnds()
        {
            ShockSpasm shock = new();
            Assert.IsFalse(shock.IsRunning);
            Assert.Zero(shock.Strength(0f, out _));

            Assert.IsTrue(shock.TryBegin(1f, 5f, 10f));

            Assert.AreEqual(1f, shock.Strength(10.5f, out bool stiff));
            Assert.IsTrue(stiff);
            Assert.AreEqual(0.5f, shock.Strength(13f, out stiff), 0.0001f, "halfway through the fade");
            Assert.IsFalse(stiff);
            Assert.Zero(shock.Strength(15f, out _));
            Assert.IsFalse(shock.IsRunning, "over once the jitter's time is up");
        }

        [Test]
        public void TheSameShockHeardTwice_StartsOnce_AndALaterOneStartsAgain()
        {
            ShockSpasm shock = new();
            Assert.IsTrue(shock.TryBegin(1f, 5f, 10f));
            Assert.IsFalse(shock.TryBegin(1f, 5f, 10.01f), "a host hears its own RPC again");

            Assert.IsTrue(shock.TryBegin(1f, 5f, 12f));
            Assert.AreEqual(1f, shock.Strength(12.5f, out bool stiff));
            Assert.IsTrue(stiff, "a new shock locks the body up again");
        }

        [Test]
        public void AShock_IsNeverTooShortToSee()
        {
            ShockSpasm shock = new();
            Assert.IsTrue(shock.TryBegin(0f, 0f, 0f));

            Assert.AreEqual(0.1f, shock.StiffSeconds, 0.0001f);
            Assert.AreEqual(0.5f, shock.Strength(0.15f, out bool stiff), 0.0001f, "and it fades for a tenth of a second");
            Assert.IsFalse(stiff);
        }
    }
}
