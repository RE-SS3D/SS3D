using NUnit.Framework;
using SS3D.Networking;

namespace SS3D.Tests.EditMode
{
    /// <summary><see cref="SimulatedLag"/>: what the toolbar and the <c>lag</c> command set and say back.</summary>
    public class SimulatedLagTests
    {
        [TearDown]
        public void TearDown() => SimulatedLag.Set(0);

        [Test]
        public void Set_ClampsToWhatTheSocketCanHold()
        {
            SimulatedLag.Set(SimulatedLag.MaxRoundTripMs + 500, 5000, 150);

            Assert.That(SimulatedLag.RoundTripMs, Is.EqualTo(SimulatedLag.MaxRoundTripMs));
            Assert.That(SimulatedLag.JitterMs, Is.EqualTo(SimulatedLag.MaxRoundTripMs), "jitter never makes a delay negative");
            Assert.That(SimulatedLag.LossPercent, Is.EqualTo(100));

            SimulatedLag.Set(-10, -1, -1);
            Assert.IsFalse(SimulatedLag.IsOn);
        }

        [Test]
        public void Describe_ReadsAsTyped()
        {
            Assert.That(SimulatedLag.Describe(), Is.EqualTo("off"));
            SimulatedLag.Set(150);
            Assert.That(SimulatedLag.Describe(), Is.EqualTo("150 ms"));
            SimulatedLag.Set(150, 20, 2);
            Assert.That(SimulatedLag.Describe(), Is.EqualTo("150 ms ±20, 2% loss"));
            SimulatedLag.Set(0, 0, 5);
            Assert.IsTrue(SimulatedLag.IsOn, "loss alone still counts as on");
        }
    }
}
