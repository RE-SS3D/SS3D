using NUnit.Framework;
using SS3D.Systems.Audio;
using UnityEngine;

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

        [TestCase(false)]
        [TestCase(true, TestName = "ASoundOfTheWorld_IsTurnedDownForTheDeaf, a short clip")]
        public void ASoundOfTheWorld_IsTurnedDownForTheDeaf(bool settled)
        {
            GameObject ears = new("Ears", typeof(AudioListener));
            GameObject host = new("Sound", typeof(AudioSource));
            float listenerAir = AudioSourceOcclusion.ListenerAir;
            try
            {
                AudioSourceOcclusion.ListenerAir = 1f;
                float clear = Play(host, settled);
                LocalHearing.Follow(1f, 1f);
                Assert.Greater(clear, 0f);
                Assert.AreEqual(clear * LocalHearing.LeftWhenDeaf, Play(host, settled), 1e-4f);
            }
            finally
            {
                AudioSourceOcclusion.ListenerAir = listenerAir;
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(ears);
            }
        }

        private static float Play(GameObject host, bool settled)
        {
            AudioSourceOcclusion occlusion = host.TryGetComponent(out AudioSourceOcclusion before) ? before : host.AddComponent<AudioSourceOcclusion>();
            if (settled)
            {
                occlusion.PrepareSettled(0.8f);
            }
            else
            {
                occlusion.PrepareForPlayback(0.8f);
            }

            return host.GetComponent<AudioSource>().volume;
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
