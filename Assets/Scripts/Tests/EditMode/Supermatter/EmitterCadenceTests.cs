using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Supermatter;

namespace EditorTests.Supermatter
{
    /// <summary>The emitter's firing clock against /tg/'s <c>fire_beam</c> (supermatter-engine.plan.md emitter).</summary>
    public class EmitterCadenceTests
    {
        private const float Tick = 0.2f;

        [Test]
        public void SwitchedOn_FirstShotAfterTenSeconds_ThenBurstsOfFour()
        {
            var cadence = new EmitterCadence();
            var random = new System.Random(3);
            List<float> shots = Run(cadence, random, 60f, _ => true);

            Assert.AreEqual(10f, shots[0], 0.01f);
            Assert.AreEqual(2f, shots[1] - shots[0], 0.01f);
            Assert.AreEqual(2f, shots[2] - shots[1], 0.01f);
            Assert.AreEqual(2f, shots[3] - shots[2], 0.01f);

            float pause = shots[4] - shots[3];
            Assert.That(pause, Is.InRange(EmitterCadence.MinimumDelay - 0.01f, EmitterCadence.MaximumDelay + Tick));
            Assert.AreEqual(2f, shots[5] - shots[4], 0.01f, "a new burst starts");
        }

        [Test]
        public void Unpowered_HoldsItsShot_AndFiresAsSoonAsPowerReturns()
        {
            var cadence = new EmitterCadence();
            var random = new System.Random(3);
            List<float> shots = Run(cadence, random, 20f, time => time < 5f || time >= 15f);

            Assert.AreEqual(15f, shots[0], 0.01f, "overdue since 10 s, fires on the first powered tick");
            Assert.AreEqual(17f, shots[1], 0.01f);
        }

        [Test]
        public void Reset_RestartsTheLongWait()
        {
            var cadence = new EmitterCadence();
            var random = new System.Random(3);
            Run(cadence, random, 11f, _ => true);
            cadence.Reset();
            Assert.AreEqual(EmitterCadence.MaximumDelay, cadence.UntilNextShot, 0.001f);
        }

        private static List<float> Run(EmitterCadence cadence, System.Random random, float seconds, System.Func<float, bool> powered)
        {
            var shots = new List<float>();
            int ticks = UnityEngine.Mathf.RoundToInt(seconds / Tick);
            for (int i = 1; i <= ticks; i++)
            {
                float time = i * Tick;
                if (cadence.Advance(Tick, powered(time), random))
                    shots.Add(time);
            }

            return shots;
        }
    }
}
