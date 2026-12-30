using NUnit.Framework;
using SS3D.Systems.Audio;

namespace EditorTests
{
    /// <summary>How well the player's own ears work (audio.md §4): every sound of the world is multiplied by it.</summary>
    public class LocalHearingTests
    {
        [SetUp]
        [TearDown]
        public void GoodEars() => LocalHearing.Clear();

        [Test]
        public void EarsThatWork_ChangeNothing()
        {
            Assert.AreEqual(1f, LocalHearing.Factor);
            LocalHearing.Follow(0f, 1f);
            Assert.AreEqual(1f, LocalHearing.Factor);
            // What AudioSourceOcclusion does with it: exactly the volume and the filter the air alone gives.
            foreach (float air in new[] { 0f, 0.35f, 1f })
            {
                Assert.AreEqual(AudioAirState.CutoffHz(air), AudioAirState.CutoffHz(air * LocalHearing.Factor));
            }
        }

        [Test]
        public void TheDeaf_KeepADullThump()
        {
            Assert.AreEqual(LocalHearing.LeftWhenDeaf, LocalHearing.FactorAt(1f), 1e-5f);
            Assert.Less(AudioAirState.CutoffHz(LocalHearing.FactorAt(1f)), 600f, "no words in it");
        }

        [Test]
        public void HearingGoesFast_ButTheBangIsStillHeard_AndComesBack()
        {
            LocalHearing.Follow(1f, 0.02f);
            Assert.Greater(LocalHearing.Factor, 0.8f, "a frame later");
            LocalHearing.Follow(1f, 1f);
            Assert.AreEqual(LocalHearing.LeftWhenDeaf, LocalHearing.Factor, 1e-5f);
            LocalHearing.Follow(0f, 1f);
            Assert.AreEqual(1f, LocalHearing.Factor);
        }
    }
}
