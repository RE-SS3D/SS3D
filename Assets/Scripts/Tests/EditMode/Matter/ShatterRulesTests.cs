using NUnit.Framework;
using SS3D.Systems.Cleaning;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>When glass breaks (chemistry.md §3; owner, 2026-12-18: any hard impact, never a placing).</summary>
    public sealed class ShatterRulesTests
    {
        // A drop from the hand meets the floor at about 4.4 m/s, a knock off a table at about 3.8; a set-down arrives near 1.
        // A shove sends it off at about 3.1 (3 m/s and its hop), and it holds (owner, 2026-12-25).
        [TestCase(4.4f, false, true)]
        [TestCase(3.8f, false, true)]
        [TestCase(3.2f, false, false)]
        [TestCase(1f, false, false)]
        [TestCase(0.5f, true, true)]
        public void Glass_BreaksOnAHardHitOrAThrow(float impact, bool thrown, bool breaks) =>
            Assert.That(ShatterRules.Shatters(ShatterRules.GlassSpeed, impact, thrown), Is.EqualTo(breaks));

        [Test]
        public void ZeroSpeed_NeverBreaks() => Assert.That(ShatterRules.Shatters(0f, 20f, true), Is.False);
    }
}
