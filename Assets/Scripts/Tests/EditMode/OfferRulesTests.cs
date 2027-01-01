using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>What ends an offer (inventory-storage.md §9).</summary>
    public class OfferRulesTests
    {
        [TestCase(true, true, true, true, 1f, true, TestName = "Held out to someone near")]
        [TestCase(false, true, true, true, 1f, false, TestName = "The item has left the hand")]
        [TestCase(true, false, true, true, 1f, false, TestName = "The giver is out cold")]
        [TestCase(true, true, false, true, 1f, false, TestName = "The giver went to Harm")]
        [TestCase(true, true, true, false, 1f, false, TestName = "The taker has no hand to take it with")]
        [TestCase(true, true, true, true, OfferRules.FarthestApart + 0.1f, false, TestName = "One of them walked off")]
        public void AnOffer_Stands(bool holdsIt, bool canAct, bool inHelp, bool takerCanTake, float metresApart, bool stands) =>
            Assert.AreEqual(stands, OfferRules.Stands(holdsIt, canAct, inHelp, takerCanTake, metresApart));

        [TestCase(0f, true)]
        [TestCase(90f, true)]
        [TestCase(-170f, false)]
        public void TheArm_IsHeldOut_OnlyTowardSomeoneAhead(float bearing, bool isOut) =>
            Assert.AreEqual(isOut, OfferRules.ArmIsOut(Vector3.forward, Quaternion.Euler(0f, bearing, 0f) * Vector3.forward + (Vector3.up * 0.3f)));

        [Test]
        public void APoint_HasTheArmFirst_AndTheOfferGetsItBack()
        {
            GameObject body = new("Body");
            try
            {
                HumanoidPointGesture gesture = body.AddComponent<HumanoidPointGesture>();
                gesture.Aim(HandSide.Right, Vector3.forward);
                gesture.HoldOut(HandSide.Left, Vector3.forward);
                Assert.AreEqual(HandSide.Right, gesture.Side, "the point keeps its arm");
                Assert.IsTrue(gesture.Takes(HandSide.Right) && gesture.Takes(HandSide.Left), "and the other one waits for it");
                gesture.StopHoldingOut();
                Assert.IsTrue(gesture.IsPointing, "and the end of an offer doesn't end it");

                gesture.Stop();
                gesture.HoldOut(HandSide.Left, Vector3.forward);
                Assert.IsTrue(gesture.IsPointing && gesture.Side == HandSide.Left, "then the offering arm is out");
                Assert.IsTrue(gesture.Takes(HandSide.Left));
                Assert.IsFalse(gesture.Takes(HandSide.Right), "and the other one is free");
                gesture.StopHoldingOut();
                Assert.IsFalse(gesture.IsPointing || gesture.Takes(HandSide.Left), "until the offer ends");
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }
    }
}
