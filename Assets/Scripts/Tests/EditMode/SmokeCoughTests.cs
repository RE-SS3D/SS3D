using NUnit.Framework;
using SS3D.Systems.Health;

namespace SS3D.Tests.EditMode
{
    /// <summary>How often a smoky room makes people cough (smoking.md §6a).</summary>
    public sealed class SmokeCoughTests
    {
        [Test]
        public void AThinHaze_MakesNobodyCough()
        {
            Assert.AreEqual(0f, SmokeCough.PerSecond(0f, isHooked: false));
            Assert.AreEqual(0f, SmokeCough.PerSecond(SmokeCough.FromMoles - 0.01f, isHooked: false));
        }

        [Test]
        public void TheThickerItIs_TheMoreTheyCough_UpToAPoint()
        {
            Assert.AreEqual(1f / SmokeCough.FirstEverySeconds, SmokeCough.PerSecond(SmokeCough.FromMoles, isHooked: false), 1e-5f);
            Assert.Greater(SmokeCough.PerSecond(0.6f, isHooked: false), SmokeCough.PerSecond(0.4f, isHooked: false));
            Assert.AreEqual(1f / SmokeCough.WorstEverySeconds, SmokeCough.PerSecond(SmokeCough.WorstMoles, isHooked: false), 1e-5f);
            Assert.AreEqual(1f / SmokeCough.WorstEverySeconds, SmokeCough.PerSecond(20f, isHooked: false), 1e-5f);
        }

        [Test]
        public void ThoseHookedOnNicotine_CoughLess()
        {
            Assert.AreEqual(SmokeCough.PerSecond(1f, isHooked: false) * SmokeCough.UsedToIt, SmokeCough.PerSecond(1f, isHooked: true), 1e-5f);
        }
    }
}
