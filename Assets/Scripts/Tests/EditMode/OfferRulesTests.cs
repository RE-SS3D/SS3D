using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>What ends an offer (inventory-storage.md §9).</summary>
    public class OfferRulesTests
    {
        [TestCase(true, true, true, 1f, true, TestName = "Held out to someone near")]
        [TestCase(false, true, true, 1f, false, TestName = "The item has left the hand")]
        [TestCase(true, false, true, 1f, false, TestName = "The giver is out cold")]
        [TestCase(true, true, false, 1f, false, TestName = "The taker has no hand to take it with")]
        [TestCase(true, true, true, OfferRules.FarthestApart + 0.1f, false, TestName = "One of them walked off")]
        public void AnOffer_Stands(bool holdsIt, bool canAct, bool takerCanTake, float metresApart, bool stands) =>
            Assert.AreEqual(stands, OfferRules.Stands(holdsIt, canAct, takerCanTake, metresApart));

        [TestCase(0f, true)]
        [TestCase(90f, true)]
        [TestCase(-170f, false)]
        public void TheArm_IsHeldOut_OnlyTowardSomeoneAhead(float bearing, bool isOut) =>
            Assert.AreEqual(isOut, OfferRules.ArmIsOut(Vector3.forward, Quaternion.Euler(0f, bearing, 0f) * Vector3.forward + (Vector3.up * 0.3f)));
    }
}
