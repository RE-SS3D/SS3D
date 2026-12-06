using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="WindFooting"/>: a breach's wind floors a standing body only when it blows hard for a while, and a body
    /// that just got up has time to get clear (playtest 2026-12-06: no counterplay to a breach).
    /// </summary>
    public class WindFootingTests
    {
        private const float Tick = AtmosConstants.TickInterval;
        private const float Strong = AtmosWind.KnockdownSpeed + 1f;

        [Test]
        public void OneGust_Staggers_ASustainedOneFloors()
        {
            WindFooting footing = default;

            Assert.IsFalse(footing.KnocksDown(Strong, 0f, false, false), "the first sample only staggers");
            float now = 0f;
            while (now < AtmosWind.KnockdownExposureSeconds - Tick)
            {
                now += Tick;
                Assert.IsFalse(footing.KnocksDown(Strong, now, false, false), $"still standing at {now:F1} s");
            }

            Assert.IsTrue(footing.KnocksDown(Strong, now + Tick, false, false), "a gust that keeps blowing floors");
        }

        [Test]
        public void ABreakInTheGust_StartsItOver()
        {
            WindFooting footing = default;
            float now = 0f;
            for (; now < AtmosWind.KnockdownExposureSeconds - Tick; now += Tick)
            {
                footing.KnocksDown(Strong, now, false, false);
            }

            footing.KnocksDown(1f, now, false, false);

            Assert.IsFalse(footing.KnocksDown(Strong, now + Tick, false, false), "a lull resets the footing");
        }

        [Test]
        public void AfterGettingUp_TheSameWindCantFloorAgainAtOnce()
        {
            WindFooting footing = default;
            footing.KnocksDown(Strong, 0f, true, false);

            float now = 0f;
            bool floored = false;
            for (; now < AtmosWind.GetUpGraceSeconds - Tick; now += Tick)
            {
                floored |= footing.KnocksDown(Strong, now, false, false);
            }

            Assert.IsFalse(floored, "the grace after getting up");

            for (float until = now + AtmosWind.KnockdownExposureSeconds + 4f * Tick; now < until && !floored; now += Tick)
            {
                floored |= footing.KnocksDown(Strong, now, false, false);
            }

            Assert.IsTrue(floored, "the wind can floor it again once the grace is over");
        }

        [Test]
        public void NeverFloorsAFloatingBody()
        {
            WindFooting footing = default;
            bool floored = false;
            for (float now = 0f; now < 3f; now += Tick)
            {
                floored |= footing.KnocksDown(AtmosWind.MaxSpeed, now, false, true);
            }

            Assert.IsFalse(floored);
        }
    }
}
