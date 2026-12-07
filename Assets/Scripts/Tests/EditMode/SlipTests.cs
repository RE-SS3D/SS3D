using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The banana peel slip (cleaning.md §3): who stands on a slippery item and who slips (<see cref="Slippery"/>), the
    /// feet-first launch (<see cref="SlipLaunch"/>) and the squash on the peel (<see cref="SquishVisual"/>).
    /// </summary>
    public class SlipTests
    {
        private const float Reach = 0.3f;

        [Test]
        public void IsOver_FeetWithinReachOfTheItem_StandOnIt()
        {
            Vector3 peel = new(2f, 0.1f, 3f);

            Assert.IsTrue(Slippery.IsOver(new Vector3(2.2f, 0f, 3.1f), peel, Reach), "a foot on the peel");
            Assert.IsFalse(Slippery.IsOver(new Vector3(2.4f, 0f, 3f), peel, Reach), "a step past it");
            Assert.IsFalse(Slippery.IsOver(new Vector3(2f, 3f, 3f), peel, Reach), "a body on the deck above");
        }

        [Test]
        public void Slips_WalkingOrRunning_Slips_ButShufflingDoesNot()
        {
            Assert.IsTrue(Slippery.Slips(new Vector3(1.2f, 0f, 0f), 0.6f, false), "a walk slips, as in /tg/");
            Assert.IsTrue(Slippery.Slips(new Vector3(0f, 0f, 4f), 0.6f, false), "a run slips");
            Assert.IsFalse(Slippery.Slips(new Vector3(0.3f, 0f, 0.2f), 0.6f, false), "a shuffle or a nudge does not");
            Assert.IsFalse(Slippery.Slips(new Vector3(0f, -5f, 0f), 0.6f, false), "falling onto it is not moving onto it");
        }

        [Test]
        public void Slips_ASkiddingPeel_SlipsNobody_EvenAtARun()
        {
            Assert.IsFalse(Slippery.Slips(new Vector3(0f, 0f, 4f), 0.6f, true),
                "a peel skidding from a slip runs under people who never walked onto it");
        }

        [Test]
        public void SlipLaunch_ThrowsTheLegsForwardAndUp_AndTheUpperBodyBack()
        {
            Vector3 forward = Vector3.forward;

            Vector3 legs = SlipLaunch.Change(0.3f, 1f, false, forward, 1f);
            Vector3 hips = SlipLaunch.Change(1f, 1f, true, forward, 1f);
            Vector3 head = SlipLaunch.Change(1.6f, 1f, false, forward, 1f);

            Assert.Greater(legs.z, 0f, "the feet keep going");
            Assert.Greater(legs.y, hips.y, "the feet rise faster than the hips: the body tips onto its back");
            Assert.Greater(hips.y, 0f, "the body leaves the floor for a moment");
            Assert.Less(head.z, 0f, "the head goes back");
        }

        [Test]
        public void SlipLaunch_WithoutGravity_DoesNotLift()
        {
            Vector3 legs = SlipLaunch.Change(0.3f, 1f, false, Vector3.right, 0f);

            Assert.AreEqual(0f, legs.y, "no lift off the station's plane");
            Assert.Greater(legs.x, 0f);
        }

        [Test]
        public void PickStyle_EverySlipStaysAShortKnockdown_AndOnlyTheTopRollsAreHuge()
        {
            SlipStyle low = SlipLaunch.PickStyle(0f, 0f, 0f, 0f, 0f);
            SlipStyle high = SlipLaunch.PickStyle(0.87f, 1f, 1f, 1f, 1f);
            SlipStyle huge = SlipLaunch.PickStyle(1f, 0.5f, 0.5f, 0.5f, 0.5f);

            foreach (SlipStyle style in new[] { low, high, huge })
            {
                Assert.That(style.Seconds, Is.InRange(2f, 3f), "combat.md §5's 2–3 s knockdown");
                Assert.That(style.Strength, Is.GreaterThanOrEqualTo(SlipLaunch.MinStrength), "even the weakest slip throws the feet up");
            }

            Assert.IsFalse(low.Big);
            Assert.IsFalse(high.Big);
            Assert.IsTrue(huge.Big, "the top rolls send the body flying");
            Assert.Greater(huge.Strength, high.Strength);
            Assert.Less(low.Veer, 0f, "the feet can go off to the left");
            Assert.Greater(high.Veer, 0f, "or to the right");
            Assert.AreNotEqual(Mathf.Sign(low.Roll), Mathf.Sign(high.Roll), "the body rolls onto either side");
        }

        [Test]
        public void Change_AVeer_SendsTheFeetSideways_ButTheHeadStillGoesBack()
        {
            SlipStyle veer = new(1f, 30f, 0f, 1f, 2.5f, false);

            Vector3 legs = SlipLaunch.Change(0.3f, 1f, false, Vector3.forward, 1f, veer);
            Vector3 head = SlipLaunch.Change(1.6f, 1f, false, Vector3.forward, 1f, veer);
            Vector3 plainHead = SlipLaunch.Change(1.6f, 1f, false, Vector3.forward, 1f);

            Assert.Greater(legs.x, 0.5f, "the feet veer to the right");
            Assert.Greater(legs.z, 0f, "and still keep going");
            Assert.AreEqual(plainHead, head, "the head goes straight back, so the body twists as it goes over");
        }

        [Test]
        public void Change_Strength_ScalesTheWholeLaunch()
        {
            SlipStyle strong = new(1.5f, 0f, 0f, 1f, 2.5f, true);

            Vector3 plain = SlipLaunch.Change(0.3f, 1f, false, Vector3.forward, 1f);
            Vector3 big = SlipLaunch.Change(0.3f, 1f, false, Vector3.forward, 1f, strong);

            Assert.AreEqual(plain.y * 1.5f, big.y, 1e-4f);
        }

        [Test]
        public void Squash_StartsFlat_WobblesPastItsShape_AndSettles()
        {
            Assert.AreEqual(0.3f, SquishVisual.Squash(0f, 0.7f, 6f, 22f), 1e-4f, "flattened at the step");
            Assert.Greater(SquishVisual.Squash(Mathf.PI / 22f, 0.7f, 6f, 22f), 1f, "springs back taller than it was");
            Assert.AreEqual(1f, SquishVisual.Squash(0.9f, 0.7f, 6f, 22f), 0.01f, "back to shape by the end");
        }
    }
}
