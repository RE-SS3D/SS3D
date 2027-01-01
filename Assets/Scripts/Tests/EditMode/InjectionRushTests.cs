using NUnit.Framework;
using SS3D.Systems.ScreenEffects;

namespace SS3D.Tests.EditMode
{
    /// <summary>The rush a medipen gives (chemistry §9): it comes at once, beats twice, and is over in a second and a half.</summary>
    public class InjectionRushTests
    {
        [Test]
        public void TheRush_HitsAtOnce_AndIsOverInASecondAndAHalf()
        {
            Assert.AreEqual(0f, InjectionRush.Strength(0f));
            Assert.Greater(InjectionRush.Strength(0.08f), 0.95f, "all of it, straight away");
            Assert.Greater(InjectionRush.Strength(1f), 0.2f, "still there after a second");
            Assert.AreEqual(0f, InjectionRush.Strength(InjectionRush.Seconds));
            Assert.AreEqual(0f, InjectionRush.Strength(10f));
        }

        // Three swells a second or more is what light-sensitive players must not get.
        [Test]
        public void TheRush_SwellsTwice_AndNeverFlickers()
        {
            int swells = 0;
            bool rising = false;
            float last = 0f;
            for (float t = 0.005f; t <= InjectionRush.Seconds; t += 0.005f)
            {
                float now = InjectionRush.Strength(t);
                Assert.That(now, Is.InRange(0f, 1f));
                bool rises = now > last + 1e-4f;
                swells += rises && !rising ? 1 : 0;
                rising = rises;
                last = now;
            }

            Assert.AreEqual(2, swells);
        }
    }
}
