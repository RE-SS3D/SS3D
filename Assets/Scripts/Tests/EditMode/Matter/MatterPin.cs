using NUnit.Framework;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Phase 0 of Documents/architecture/2026-12_matter-model.md: today's numbers, which later phases must keep. Every pin is
    /// logged as <c>[matter-pin] name=value</c> before it is checked, so a failing run names the new value.
    /// </summary>
    internal static class MatterPin
    {
        /// <summary>Checks <paramref name="actual"/> is within <paramref name="percent"/> % of <paramref name="expected"/>.</summary>
        public static void Near(string name, float actual, float expected, float percent = 0.5f)
        {
            TestContext.WriteLine($"[matter-pin] {name}={actual:R}");
            Assert.That(actual, Is.EqualTo(expected).Within(percent).Percent, name);
        }

        /// <summary>
        /// Logs every pin, then checks each is within <paramref name="percent"/> % of its expected value, so one run names
        /// every new value.
        /// </summary>
        public static void NearAll(float percent, params (string Name, float Actual, float Expected)[] pins)
        {
            foreach ((string name, float actual, float _) in pins)
            {
                TestContext.WriteLine($"[matter-pin] {name}={actual:R}");
            }

            foreach ((string name, float actual, float expected) in pins)
            {
                Assert.That(actual, Is.EqualTo(expected).Within(percent).Percent, name);
            }
        }

        /// <summary>Checks <paramref name="actual"/> is within <paramref name="tolerance"/> of <paramref name="expected"/>.</summary>
        public static void Within(string name, float actual, float expected, float tolerance)
        {
            TestContext.WriteLine($"[matter-pin] {name}={actual:R}");
            Assert.That(actual, Is.EqualTo(expected).Within(tolerance), name);
        }
    }
}
