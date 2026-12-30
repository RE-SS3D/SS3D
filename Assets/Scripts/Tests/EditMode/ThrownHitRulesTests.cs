using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>What a thrown item does to the body it hits (combat.md §3): by its weight, and where the item goes after.</summary>
    public class ThrownHitRulesTests
    {
        [TestCase(0.1f, 0)]
        [TestCase(1f, 1)]
        [TestCase(2f, 2)]
        [TestCase(5f, 3)]
        [TestCase(20f, 3)]
        public void Flinch_GrowsWithWeight(float weight, int expected)
        {
            Assert.AreEqual(expected, ThrownHitRules.FlinchStrength(weight));
        }

        [Test]
        public void Push_IsNothingForAPen_AndLessThanABlowAtItsMost()
        {
            Assert.AreEqual(0f, ThrownHitRules.ShoveShare(0.1f));
            Assert.AreEqual(ThrownHitRules.MostShoveShare, ThrownHitRules.ShoveShare(20f), 1e-4f);
            Assert.Less(ThrownHitRules.MostShoveShare, SS3D.Systems.Combat.Interactions.MeleeHitInteraction.HitPushShoveShare);
        }

        // The code shares a byte with the hug, the pat and the shake, and with a blow's.
        [Test]
        public void FlinchCode_IsNoTouchAndNoBlow_AndSurvivesTheWire()
        {
            Assert.IsFalse(TouchCode.TryDecode(ThrownHitRules.FlinchCode, out _, out _));
            Assert.AreNotEqual(MeleeSwingAnimation.StruckFlinchCode, ThrownHitRules.FlinchCode);
            Assert.LessOrEqual(ThrownHitRules.FlinchCode, MeleeSwingAnimation.WindupQuantizedMax);
            foreach (HelpTouch touch in System.Enum.GetValues(typeof(HelpTouch)))
            {
                Assert.AreNotEqual(ThrownHitRules.FlinchCode, TouchCode.Encode(touch, leftHand: true));
            }
        }

        [Test]
        public void Rebound_ComesBackSlowly_AndNeverRises()
        {
            Vector3 back = ThrownHitRules.Rebound(new Vector3(8f, 2f, 0f), Vector3.left);
            Assert.Less(back.x, 0f, "It comes back off the chest");
            Assert.Greater(back.x, -3f, "slowly");
            Assert.LessOrEqual(back.y, 0f);

            Vector3 glancing = ThrownHitRules.Rebound(new Vector3(8f, -1f, 0f), new Vector3(-1f, 0f, 1f));
            Assert.Greater(glancing.z, 0f, "A glancing hit goes off to the side it met");
        }

        [Test]
        public void Rebound_FromInsideOrAbove_GoesBackTheWayItCame()
        {
            Assert.Less(ThrownHitRules.Rebound(new Vector3(6f, 0f, 0f), new Vector3(-6f, 0f, 0f)).x, 0f);
            Vector3 above = ThrownHitRules.Rebound(new Vector3(3f, -5f, 0f), Vector3.up);
            Assert.Less(above.x, 0f);
            Assert.LessOrEqual(above.y, 0f);
        }
    }
}
