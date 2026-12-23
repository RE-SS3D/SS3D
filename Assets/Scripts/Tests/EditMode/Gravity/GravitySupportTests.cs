using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Tests;
using UnityEngine;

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
        /// Everyone floats when the gravity goes, so boots switched on afterwards must catch the deck: they grip on a floating
        /// body, though they hold nothing yet. That the grip is what the movement reads is EvaGearScenarios' to check.
        /// </summary>
        [Test]
        public void MagbootsSwitchedOnWhileFloating_Grip_UnlessKnockedDown()
        {
            GameObject host = new("Body");
            try
            {
                Ragdoll ragdoll = host.AddComponent<Ragdoll>();
                HumanoidBodyStateMachine body = host.AddComponent<HumanoidBodyStateMachine>();
                EvaGearController gear = host.AddComponent<EvaGearController>();
                BodyAnimationSnapshot floating = BodyAnimationSnapshot.Default;
                floating.IsFloating = true;
                PrivateFields.Set(body, "_snapshot", floating);
                PrivateFields.Set(gear, "_ragdoll", ragdoll);
                PrivateFields.Set(gear, "_bodyState", body);
                Assert.That(gear.MagbootsGrip, Is.False, "switched off");

                PrivateFields.Set(gear, "_magbootsOn", true);
                Assert.That(gear.MagbootsGrip, Is.True, "switched on while floating");
                Assert.That(gear.MagbootsAnchored, Is.False, "holding nothing yet");

                PrivateFields.Set(ragdoll, "_presentation", BodyPresentationState.Collapsed);
                Assert.That(gear.MagbootsGrip, Is.False, "knocked down");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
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
