using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Interactions;

namespace EditorTests
{
    public class RefusalStreaksTests
    {
        private const int Sink = 1;
        private const int Chair = 2;

        private static readonly InteractionId Fill = InteractionId.FromWire(1);
        private static readonly InteractionId Empty = InteractionId.FromWire(2);

        [Test]
        public void ADoubleClick_IsNoWarning()
        {
            RefusalStreaks streaks = new();

            Assert.IsFalse(streaks.Add(Sink, Fill, 0f));
            Assert.IsFalse(streaks.Add(Sink, Fill, 0.1f));
        }

        [Test]
        public void TheSameRefusalAgainAndAgain_WarnsOncePerStreak()
        {
            RefusalStreaks streaks = new();

            Assert.IsFalse(streaks.Add(Sink, Fill, 0f));
            Assert.IsFalse(streaks.Add(Sink, Fill, 5f));
            Assert.IsTrue(streaks.Add(Sink, Fill, 10f));
            Assert.IsFalse(streaks.Add(Sink, Fill, 11f));
        }

        [Test]
        public void ALongPause_StartsOver()
        {
            RefusalStreaks streaks = new();
            float later = 1f + RefusalStreaks.MaxGapSeconds + 0.1f;

            streaks.Add(Sink, Fill, 0f);
            streaks.Add(Sink, Fill, 1f);

            Assert.IsFalse(streaks.Add(Sink, Fill, later));
            Assert.IsFalse(streaks.Add(Sink, Fill, later + 1f));
            Assert.IsTrue(streaks.Add(Sink, Fill, later + 2f));
        }

        [Test]
        public void TappingAToggle_IsNoWarning()
        {
            RefusalStreaks streaks = new();

            for (int i = 0; i < 10; i++)
            {
                Assert.IsFalse(streaks.Add(Sink, i % 2 == 0 ? Fill : Empty, i * 0.4f));
            }
        }

        [Test]
        public void AnotherTarget_StartsOver()
        {
            RefusalStreaks streaks = new();

            streaks.Add(Sink, Fill, 0f);
            streaks.Add(Sink, Fill, 1f);

            Assert.IsFalse(streaks.Add(Chair, Fill, 2f));
            Assert.IsFalse(streaks.Add(Sink, Fill, 3f));
        }
    }
}
