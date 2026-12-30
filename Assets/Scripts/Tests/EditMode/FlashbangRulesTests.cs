using NUnit.Framework;
using SS3D.Systems.Combat;

namespace EditorTests
{
    /// <summary>What a flashbang does by distance and by what is worn against it (combat.md §5).</summary>
    public class FlashbangRulesTests
    {
        private const int Bare = 0;
        private const int Sunglasses = 1;
        private const int SecurityHeadset = 1;
        private const float Close = 1e-3f;

        [TestCase(0f, 5f)]
        [TestCase(1f, 5f)]
        [TestCase(2f, 3f)]
        [TestCase(3f, 2f)]
        public void WithinThreeMetres_ABareBodyFalls_LessLongFurtherOut(float distance, float seconds)
        {
            FlashbangHit hit = FlashbangRules.On(distance, false, Bare, Bare, true);
            Assert.AreEqual(seconds, hit.KnockdownSeconds, Close);
            Assert.AreEqual(0f, hit.StaggerSeconds);
            Assert.AreEqual((1f, 5f, 1f, 12f), (hit.Flash, hit.FlashSeconds, hit.Deafness, hit.DeafnessSeconds));
        }

        [Test]
        public void FurtherOut_ABareBodyOnlyStaggers_AndTheEffectWearsThinWithDistance()
        {
            FlashbangHit near = FlashbangRules.On(3.1f, false, Bare, Bare, true);
            FlashbangHit far = FlashbangRules.On(FlashbangRules.Range, false, Bare, Bare, true);
            Assert.AreEqual(0f, near.KnockdownSeconds);
            Assert.Greater(near.StaggerSeconds, 0f);
            Assert.AreEqual((0.5f, 2.5f), (far.Flash, far.FlashSeconds));
            Assert.AreEqual(0.6f, far.Deafness, Close);
            Assert.AreEqual(4f, far.DeafnessSeconds, Close);
            Assert.Greater(near.Flash, far.Flash);
            Assert.IsTrue(FlashbangRules.On(FlashbangRules.Range + 0.01f, false, Bare, Bare, true).IsNothing, "out of its reach");
        }

        [Test]
        public void Sunglasses_StopTheFlash_ButNotTheBang()
        {
            FlashbangHit hit = FlashbangRules.On(2f, false, Sunglasses, Bare, true);
            Assert.AreEqual(0f, hit.Flash);
            Assert.AreEqual(1f, hit.Deafness);
            Assert.AreEqual(3f, hit.KnockdownSeconds, Close);
        }

        [Test]
        public void ASecurityHeadset_StopsTheBang_ButNotTheFlash()
        {
            FlashbangHit hit = FlashbangRules.On(2f, false, Bare, SecurityHeadset, true);
            Assert.AreEqual(1f, hit.Flash);
            Assert.AreEqual(0f, hit.Deafness);
            Assert.AreEqual(3f, hit.KnockdownSeconds, Close);
        }

        [Test]
        public void Both_StandThroughOne_UnlessItIsAtTheirFeet()
        {
            Assert.IsTrue(FlashbangRules.On(2f, false, Sunglasses, SecurityHeadset, true).IsNothing);

            FlashbangHit atTheirFeet = FlashbangRules.On(1f, false, Sunglasses, SecurityHeadset, true);
            Assert.AreEqual(0.5f, atTheirFeet.Deafness, Close);
            Assert.AreEqual(2.5f, atTheirFeet.KnockdownSeconds, Close);

            FlashbangHit held = FlashbangRules.On(0f, true, Sunglasses, SecurityHeadset, true);
            Assert.AreEqual(0.75f, held.Deafness, Close);
            Assert.AreEqual(3.75f, held.KnockdownSeconds, Close);
        }

        [Test]
        public void WithNoAir_OnlyWhoeverHoldsItFeelsTheBang()
        {
            FlashbangHit near = FlashbangRules.On(2f, false, Bare, Bare, false);
            Assert.AreEqual(0f, near.Deafness);
            Assert.AreEqual(1f, near.Flash, "light needs no air");
            Assert.IsTrue(FlashbangRules.On(2f, false, Sunglasses, Bare, false).IsNothing);
            Assert.AreEqual(1f, FlashbangRules.On(0f, true, Sunglasses, Bare, false).Deafness);
        }
    }
}
