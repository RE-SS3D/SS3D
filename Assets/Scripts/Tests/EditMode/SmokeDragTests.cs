using NUnit.Framework;
using SS3D.Systems.Smoking;

namespace SS3D.Tests.EditMode
{
    /// <summary>How long a pull on a smoke lasts, and the one breath it ends in (<see cref="SmokeDrag"/>).</summary>
    public sealed class SmokeDragTests
    {
        [Test]
        public void AShortPuffEndsInOneFaintBreath()
        {
            SmokeDrag drag = new();
            drag.Pull(10f, 0.5f);

            Assert.IsTrue(drag.IsPulling);
            Assert.IsFalse(drag.Tick(10.4f, out _));
            Assert.IsFalse(drag.Tick(10.5f, out _), "The breath is held a moment first.");
            Assert.IsFalse(drag.IsPulling);
            Assert.IsTrue(drag.HoldsBreath);
            Assert.IsTrue(drag.Tick(10.5f + SmokeDrag.BreathSeconds, out float strength));
            Assert.AreEqual(0f, strength, 0.001f);
            Assert.IsFalse(drag.Tick(20f, out _), "One pull, one breath.");
        }

        [Test]
        public void AskingAgainInTimeMakesOneLongerPull()
        {
            SmokeDrag drag = new();
            drag.Pull(0f, 1.2f);
            drag.Tick(1f, out _);
            drag.Pull(1f, 1.2f);
            drag.Tick(2f, out _);

            Assert.IsTrue(drag.IsPulling);
            Assert.IsFalse(drag.Tick(2.2f, out _));
            Assert.IsTrue(drag.Tick(2.2f + SmokeDrag.BreathSeconds, out float strength));
            Assert.Greater(strength, 0.3f);
            Assert.Less(strength, 0.6f);
        }

        [Test]
        public void FullLungsTakeNoMore()
        {
            SmokeDrag drag = new();
            for (int second = 0; second < 10 && !drag.HoldsBreath; second++)
            {
                drag.Pull(second, 1.2f);
                drag.Tick(second + 0.6f, out _);
            }

            Assert.IsFalse(drag.IsPulling);
            drag.Pull(4.8f, 1.2f);
            Assert.IsFalse(drag.IsPulling, "Not with the breath held.");
            Assert.IsTrue(drag.Tick(SmokeDrag.MaxSeconds + SmokeDrag.BreathSeconds, out float strength));
            Assert.AreEqual(1f, strength, 0.001f);
        }

        [Test]
        public void LosingTheSmokeEndsThePullThere()
        {
            SmokeDrag drag = new();
            drag.Pull(0f, 4f);
            drag.Stop(1f);

            Assert.IsFalse(drag.Tick(1f, out _));
            Assert.IsFalse(drag.IsPulling);
            Assert.IsTrue(drag.Tick(1f + SmokeDrag.BreathSeconds, out float strength));
            Assert.Less(strength, 0.2f);
        }

        [Test]
        public void ASmokeThatGoesOutMidPull_BreathesNothingOut_AndStartsAnewWhenLitAgain()
        {
            SmokeDrag drag = new();
            drag.Pull(0f, SmokeDrag.MaxSeconds);
            drag.Tick(1f, out _);
            drag.Reset();

            Assert.IsFalse(drag.IsPulling);
            Assert.IsFalse(drag.HoldsBreath);
            Assert.IsFalse(drag.Tick(100f, out _));

            drag.Pull(100f, 0.65f);
            Assert.IsTrue(drag.IsPulling);
            Assert.IsFalse(drag.Tick(100.65f, out _));
            Assert.IsTrue(drag.Tick(100.65f + SmokeDrag.BreathSeconds, out float strength));
            Assert.Less(strength, 0.2f, "one short puff, not all the time since the first");
        }

        [Test]
        public void NothingPulledIsNothingBreathedOut()
        {
            Assert.IsFalse(new SmokeDrag().Tick(100f, out _));
        }
    }
}
