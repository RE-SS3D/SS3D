using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>How clearly a listener hears a line: it stays as it was heard, and a dying listener hears it garbled.</summary>
    public class LocalSpeechHearingTests
    {
        [Test]
        public void MuffledLineStaysMuffledWhenListenerWalksIntoRange()
        {
            Assert.AreEqual(AudibilityTier.Muffled, LocalSpeechListener.Settle(AudibilityTier.Muffled, AudibilityTier.Clear));
        }

        [Test]
        public void ClearLineHidesWhenListenerWalksOutOfRange()
        {
            Assert.AreEqual(AudibilityTier.Inaudible, LocalSpeechListener.Settle(AudibilityTier.Clear, AudibilityTier.Inaudible));
        }

        [Test]
        public void HealthyListenerHearsClearly()
        {
            Assert.AreEqual(AudibilityTier.Clear, LocalSpeechListener.HearingCap(HealthSnapshot.Default));
        }

        [Test]
        public void CriticalListenerHearsGarbled()
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.State = HealthState.Critical;

            Assert.AreEqual(AudibilityTier.Muffled, LocalSpeechListener.HearingCap(snapshot));
        }

        [Test]
        public void UnconsciousListenerHearsNothing()
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.State = HealthState.Critical;
            snapshot.IsConscious = false;

            Assert.AreEqual(AudibilityTier.Inaudible, LocalSpeechListener.HearingCap(snapshot));
        }
    }
}
