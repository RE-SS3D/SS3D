using NUnit.Framework;
using SS3D.Systems.Supermatter;

namespace EditorTests.Supermatter
{
    /// <summary>The coil's store against /tg/'s <c>energy_accumulator</c> (supermatter-engine.plan.md arcs-coils).</summary>
    public class TeslaCoilAccumulatorTests
    {
        [Test]
        public void Capture_KeepsAQuarterOnAGrid_AndNothingOffOne()
        {
            var coil = new TeslaCoilAccumulator();
            Assert.AreEqual(750_000f, coil.Capture(1_000_000f, onGrid: true), 0.5f);
            Assert.AreEqual(250_000d, coil.StoredJoules, 0.5d);

            Assert.AreEqual(1_000_000f, coil.Capture(1_000_000f, onGrid: false), 0.5f);
            Assert.AreEqual(250_000d, coil.StoredJoules, 0.5d);
        }

        [Test]
        public void Release_IsTheClosedForm_WhateverTheTickLength()
        {
            // dE/dt = −0.04 E − 2000: 1 MJ over 2 s leaves ((0.04e6 + 2000) e^−0.08 − 2000) / 0.04.
            double expected = 1e6 - ((0.04 * 1e6 + 2000) * System.Math.Exp(-0.08) - 2000) / 0.04;
            Assert.AreEqual(expected, TeslaCoilAccumulator.EnergyOutput(1e6, 2f), 1d);

            var once = new TeslaCoilAccumulator();
            var often = new TeslaCoilAccumulator();
            once.Capture(4e6f, true);
            often.Capture(4e6f, true);
            float onceOut = once.Release(2f);
            float oftenOut = 0f;
            for (int i = 0; i < 10; i++)
                oftenOut += often.Release(0.2f);

            Assert.AreEqual(onceOut, oftenOut, onceOut * 1e-4f);
        }

        [Test]
        public void Release_EmptiesASmallStore_ThroughTheConstantTerm()
        {
            var coil = new TeslaCoilAccumulator();
            coil.Capture(4000f, true); // 1 kJ stored: the 2 kW floor drains it in well under a second.
            Assert.AreEqual(1000f, coil.Release(1f), 0.01f);
            Assert.AreEqual(0d, coil.StoredJoules);
        }

        [Test]
        public void SteadyInput_ComesOutHalfAfter17Seconds_And90PercentAfterAMinute()
        {
            // The closed form's time constant is 25 s. /tg/'s header claims 40 s and 2 min: that was an older
            // 4%-per-tick release on 2 s ticks, and the comment outlived it.
            const float inputWatts = 400_000f;
            var coil = new TeslaCoilAccumulator();
            float output = 0f;
            for (int tick = 1; tick <= 1200; tick++)
            {
                coil.Capture(inputWatts * 0.2f / TeslaCoilAccumulator.CaptureShare, true);
                output = coil.Release(0.2f) / 0.2f;
                if (tick == 85)
                    Assert.AreEqual(0.5f, output / inputWatts, 0.03f, "at 17 s");
                if (tick == 290)
                    Assert.AreEqual(0.9f, output / inputWatts, 0.02f, "at 58 s");
            }

            Assert.AreEqual(1f, output / inputWatts, 0.01f, "at 4 min");
        }
    }
}
