using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;

namespace EditorTests.Gravity
{
    /// <summary>Who floats when the station's gravity goes (design gravity.md §2): invincible builders too, magboots not.</summary>
    public class GravitySupportTests
    {
        [Test]
        public void GravityOff_FloatsABodyOverTheDeck()
        {
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: true), Is.EqualTo(HumanoidSupportState.Supported));
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false), Is.EqualTo(HumanoidSupportState.Unsupported));
        }

        [Test]
        public void Magboots_HoldTheDeck_ButNotOpenSpace()
        {
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false, magboots: true), Is.EqualTo(HumanoidSupportState.Supported));
            Assert.That(Support(HumanoidSupportState.Unsupported, gravityOn: false, magboots: true), Is.EqualTo(HumanoidSupportState.Unsupported));
        }

        /// <summary>
        /// Everyone floats when the gravity goes, so boots switched on afterwards must catch the deck: what they hand the
        /// rule can't depend on the body floating.
        /// </summary>
        [Test]
        public void MagbootsSwitchedOnWhileFloating_CatchTheDeck_UnlessKnockedDown()
        {
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false, magboots: EvaGearController.Grips(true, false)), Is.EqualTo(HumanoidSupportState.Supported));
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false, magboots: EvaGearController.Grips(true, true)), Is.EqualTo(HumanoidSupportState.Unsupported));
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false, magboots: EvaGearController.Grips(false, false)), Is.EqualTo(HumanoidSupportState.Unsupported));
        }

        [Test]
        public void Invincible_StandsOnOpenSpace_ButFloatsWithoutGravity()
        {
            Assert.That(Support(HumanoidSupportState.Unsupported, gravityOn: true, invincible: true), Is.EqualTo(HumanoidSupportState.Supported));
            Assert.That(Support(HumanoidSupportState.Unknown, gravityOn: true, invincible: true), Is.EqualTo(HumanoidSupportState.Supported));
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false, invincible: true), Is.EqualTo(HumanoidSupportState.Unsupported));
            Assert.That(Support(HumanoidSupportState.Unsupported, gravityOn: false, invincible: true), Is.EqualTo(HumanoidSupportState.Unsupported));
        }

        [Test]
        public void Invincible_WithMagboots_HoldsOnWithoutGravity()
        {
            Assert.That(Support(HumanoidSupportState.Supported, gravityOn: false, invincible: true, magboots: true), Is.EqualTo(HumanoidSupportState.Supported));
        }

        [Test]
        public void UnknownDeck_StaysUnknown_GravityOrNot()
        {
            Assert.That(Support(HumanoidSupportState.Unknown, gravityOn: false), Is.EqualTo(HumanoidSupportState.Unknown));
        }

        private static HumanoidSupportState Support(HumanoidSupportState deck, bool gravityOn, bool invincible = false, bool magboots = false) =>
            HumanoidSpaceSupport.SupportFor(deck, invincible, magboots, gravityOn);
    }
}
