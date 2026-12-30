using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>Being flashed and deafened (health.md, "Senses"): how much is gone at each moment, and what that does to a body.</summary>
    public class SensesTests
    {
        private const float Tick = 0.02f;
        private const uint Now = 1000;

        [TestCase(5f, 1f, 1f, TestName = "Level_IsItsStrengthUntilTheFade")]
        [TestCase(2f, 1f, 1f, TestName = "Level_StartsToFadeTwoSecondsBeforeTheEnd")]
        [TestCase(1f, 1f, 0.5f, TestName = "Level_FadesEvenly")]
        [TestCase(1f, 0.6f, 0.3f, TestName = "Level_AWeakOneFadesFromItsOwnStrength")]
        [TestCase(0f, 1f, 0f, TestName = "Level_IsOverAtItsEnd")]
        public void Level(float secondsLeft, float strength, float expected) =>
            Assert.AreEqual(expected, Senses.Level(Loss(secondsLeft, strength), Now, Tick, Senses.FlashFadeSeconds), 1e-3f);

        [Test]
        public void ASenseThatWorks_IsNotLost()
        {
            Assert.AreEqual(0f, Senses.Level(default, 0, Tick, 1f), "at the very first tick");
            Assert.AreEqual(0f, Senses.Level(default, Now, Tick, 1f));
            Assert.IsFalse(Senses.IsDeaf(HealthSnapshot.Default));
        }

        [Test]
        public void TwoFlashes_KeepTheLaterEndAndTheStronger_NeverTheSum()
        {
            SenseLoss both = Senses.Merge(Loss(5f, 0.5f), Loss(2f, 1f), Now);
            Assert.AreEqual(Loss(5f, 1f), both);
            Assert.AreEqual(both, Senses.Merge(Loss(2f, 1f), Loss(5f, 0.5f), Now), "in either order");
        }

        [Test]
        public void AFlashThatIsOver_AddsNothingToANewOne()
        {
            Assert.AreEqual(Loss(1f, 0.5f), Senses.Merge(new SenseLoss(Now, 1f), Loss(1f, 0.5f), Now));
            Assert.AreEqual(default(SenseLoss), Senses.Merge(new SenseLoss(Now, 1f), new SenseLoss(Now - 5, 1f), Now));
        }

        [Test]
        public void Apply_PutsThemInTheSnapshot_AndTakesThemOutWhenTheyEnd()
        {
            List<IHealthEffectModifier> modifiers = new() { new Bang(Loss(1f, 1f), Loss(2f, 0.8f)) };
            HealthSnapshot after = Senses.Apply(HealthSnapshot.Default, modifiers, Now, Tick);
            Assert.AreEqual(Loss(1f, 1f), after.Flash);
            Assert.AreEqual(Loss(2f, 0.8f), after.Deafness);

            // The snapshot goes out only when it changes: with nothing lost it is the one a well body has.
            HealthSnapshot later = Senses.Apply(HealthSnapshot.Default, modifiers, Now + 1000, Tick);
            Assert.IsTrue(HealthSnapshot.Default.Equals(later));
        }

        [Test]
        public void ADeadBody_LosesNoSense()
        {
            HealthSnapshot dead = HealthSnapshot.Default;
            dead.State = HealthState.Dead;
            HealthSnapshot after = Senses.Apply(dead, new List<IHealthEffectModifier> { new Bang(Loss(5f, 1f), Loss(5f, 1f)) }, Now, Tick);
            Assert.AreEqual(default(SenseLoss), after.Flash);
            Assert.AreEqual(default(SenseLoss), after.Deafness);
        }

        [TestCase(5f, 1f, true, TestName = "Blinded_WalksUnsteadily")]
        [TestCase(0.8f, 1f, false, TestName = "SightComingBack_WalksAsUsual")]
        [TestCase(5f, 0.5f, false, TestName = "HalfBlinded_WalksAsUsual")]
        public void AFlashedBody(float secondsLeft, float strength, bool unsteady)
        {
            HealthSnapshot after = Senses.Apply(HealthSnapshot.Default,
                new List<IHealthEffectModifier> { new Bang(Loss(secondsLeft, strength), default) }, Now, Tick);
            Assert.AreEqual(unsteady, after.IsUnsteady);
            Assert.AreEqual(!unsteady, after.CanSprint);
            Assert.AreEqual(unsteady ? HealthConstants.UnsteadySpeedMultiplier : 1f, after.MovementSpeedMultiplier, 1e-4f);
        }

        [Test]
        public void ABodyAlreadyUnsteady_IsNotSlowedTwice()
        {
            HealthSnapshot helpedUp = HealthSimulation.ApplyUnsteady(HealthSnapshot.Default, true);
            HealthSnapshot after = Senses.Apply(helpedUp, new List<IHealthEffectModifier> { new Bang(Loss(5f, 1f), default) }, Now, Tick);
            Assert.AreEqual(helpedUp.MovementSpeedMultiplier, after.MovementSpeedMultiplier);
        }

        private static SenseLoss Loss(float seconds, float strength) => new(Now + (uint)(seconds / Tick), strength);

        private sealed class Bang : IHealthEffectModifier
        {
            public Bang(SenseLoss flash, SenseLoss deafness)
            {
                Flash = flash;
                Deafness = deafness;
            }

            public SenseLoss Flash { get; }

            public SenseLoss Deafness { get; }

            public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
            {
            }
        }
    }
}
