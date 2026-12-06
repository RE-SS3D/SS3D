using NUnit.Framework;
using SS3D.Systems.Audio;

namespace SS3D.Tests.EditMode
{
    /// <summary>A long breathing loop fades back; worse breathing or a pause brings it back to full.</summary>
    public class BreathingHabituationTests
    {
        private const float Tick = 0.1f;

        private static float Play(ref BreathingHabituation habituation, float target, float seconds)
        {
            float scale = 1f;
            for (float t = 0f; t < seconds; t += Tick)
            {
                scale = habituation.Step(target, Tick);
            }

            return scale;
        }

        [Test]
        public void AFreshLoopPlaysAtFullVolume()
        {
            BreathingHabituation habituation = default;
            Assert.AreEqual(1f, Play(ref habituation, 0.5f, BreathingHabituation.OnsetSeconds - 1f), 1e-4f);
        }

        [Test]
        public void ALongLoopFadesBackAndStaysThere()
        {
            BreathingHabituation habituation = default;
            float seconds = BreathingHabituation.OnsetSeconds + BreathingHabituation.FadeSeconds + 1f;
            Assert.AreEqual(BreathingHabituation.HabituatedScale, Play(ref habituation, 0.5f, seconds), 1e-4f);
            Assert.AreEqual(BreathingHabituation.HabituatedScale, Play(ref habituation, 0.5f, 120f), 1e-4f);
        }

        [Test]
        public void BreathingGettingClearlyWorseRenewsIt()
        {
            BreathingHabituation habituation = default;
            Play(ref habituation, 0.3f, 60f);
            Assert.AreEqual(1f, habituation.Step(0.3f + BreathingHabituation.RenewRise + 0.05f, Tick), 1e-4f);
        }

        [Test]
        public void ASlightRiseDoesNotRenewIt()
        {
            BreathingHabituation habituation = default;
            Play(ref habituation, 0.3f, 60f);
            Assert.AreEqual(BreathingHabituation.HabituatedScale, habituation.Step(0.35f, Tick), 1e-4f);
        }

        [Test]
        public void SilenceResetsIt()
        {
            BreathingHabituation habituation = default;
            Play(ref habituation, 0.5f, 60f);
            habituation.Step(0f, Tick);
            Assert.AreEqual(1f, habituation.Step(0.5f, Tick), 1e-4f);
        }
    }
}
