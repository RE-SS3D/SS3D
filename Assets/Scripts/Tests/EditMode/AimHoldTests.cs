using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The right button with a gun in hand: a hold aims, a quick click still opens the interaction menu, and losing the gun
    /// (dropped, swapped, knocked down) lowers the aim. Harm raises a gun, and fires it, only while it is aimed.
    /// </summary>
    public sealed class AimHoldTests
    {
        private const float Hold = AimHold.HoldSeconds;

        [Test]
        public void ClickBeforeTheHoldTime_IsATap()
        {
            AimHold aim = default;
            aim.Press(10f);

            Assert.AreEqual(AimHoldEvent.None, aim.Tick(true, true, 10f + (Hold * 0.5f)));
            Assert.AreEqual(AimHoldEvent.Tap, aim.Tick(false, true, 10f + (Hold * 0.9f)));
            Assert.IsFalse(aim.IsPending);
            Assert.IsFalse(aim.IsAiming);
        }

        [Test]
        public void ClickReleasedInTheSameFrameAsThePress_IsATap()
        {
            AimHold aim = default;
            aim.Press(5f);

            Assert.AreEqual(AimHoldEvent.Tap, aim.Tick(false, true, 5f));
        }

        [Test]
        public void HoldingPastTheHoldTime_BeginsOnceThenEndsOnRelease()
        {
            AimHold aim = default;
            aim.Press(0f);

            Assert.AreEqual(AimHoldEvent.Begin, aim.Tick(true, true, Hold));
            Assert.IsTrue(aim.IsAiming);
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(true, true, Hold + 1f));
            Assert.AreEqual(AimHoldEvent.End, aim.Tick(false, true, Hold + 2f));
            Assert.IsFalse(aim.IsAiming);
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(false, true, Hold + 3f));
        }

        [Test]
        public void ReleasedLongAfterTheHoldTimeWithoutATick_OpensNoMenu()
        {
            // A frame hitch: the first tick after the press already sees the button up, well past the hold time.
            AimHold aim = default;
            aim.Press(0f);

            Assert.AreEqual(AimHoldEvent.None, aim.Tick(false, true, Hold + 0.5f));
            Assert.IsFalse(aim.IsPending);
        }

        [Test]
        public void LosingTheGunWhileAiming_Ends()
        {
            AimHold aim = default;
            aim.Press(0f);
            aim.Tick(true, true, Hold);

            Assert.AreEqual(AimHoldEvent.End, aim.Tick(true, false, Hold + 0.1f));
            Assert.IsFalse(aim.IsAiming);
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(true, true, Hold + 0.2f), "Still holding the button: no new aim without a new press");
        }

        [Test]
        public void LosingTheGunBeforeTheHoldTime_NeitherAimsNorOpensTheMenu()
        {
            AimHold aim = default;
            aim.Press(0f);

            Assert.AreEqual(AimHoldEvent.None, aim.Tick(true, false, Hold * 0.5f));
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(false, false, Hold * 0.6f));
        }

        [Test]
        public void ANewPressAfterAnAim_StartsOver()
        {
            AimHold aim = default;
            aim.Press(0f);
            aim.Tick(true, true, Hold);
            aim.Tick(false, true, Hold + 1f);

            aim.Press(20f);
            Assert.IsTrue(aim.IsPending);
            Assert.AreEqual(AimHoldEvent.Tap, aim.Tick(false, true, 20.05f));
        }

        [Test]
        public void Reset_ForgetsAPressWithoutAnEvent()
        {
            AimHold aim = default;
            aim.Press(0f);
            aim.Tick(true, true, Hold);

            aim.Reset();

            Assert.IsFalse(aim.IsAiming);
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(false, true, Hold + 1f));
        }

        [Test]
        public void IdleNeverFiresAnything()
        {
            AimHold aim = default;

            Assert.AreEqual(AimHoldEvent.None, aim.Tick(true, true, 1f));
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(false, false, 2f));
        }

        [Test]
        public void HarmWithAGun_IsRangedOnlyWhileAimed()
        {
            Assert.AreEqual(HumanoidCombatMode.Ranged, HumanoidCombatMode.Ranged.HarmStance(aimed: true));
            Assert.AreEqual(HumanoidCombatMode.Melee, HumanoidCombatMode.Ranged.HarmStance(aimed: false));
        }

        [Test]
        public void HarmWithoutAGun_IsMeleeEvenWhenAskedToAim()
        {
            Assert.AreEqual(HumanoidCombatMode.Melee, HumanoidCombatMode.Melee.HarmStance(aimed: true));
            Assert.AreEqual(HumanoidCombatMode.Melee, HumanoidCombatMode.Melee.HarmStance(aimed: false));
        }
    }
}
