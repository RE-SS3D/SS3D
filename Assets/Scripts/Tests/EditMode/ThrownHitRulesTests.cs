using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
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

        [TestCase(0.1f, 0f)]
        [TestCase(0.5f, 2f)]
        [TestCase(2f, 5f)]
        [TestCase(5f, 8f)]
        [TestCase(20f, 8f)]
        public void Brute_GrowsWithWeight_AndAPenDoesNone(float weight, float expected)
        {
            Assert.AreEqual(expected, ThrownHitRules.Brute(weight));
        }

        [Test]
        public void Brute_AtItsMost_IsNoMoreThanAPunch_AndNeitherBruisesNorStaggers()
        {
            Assert.LessOrEqual(ThrownHitRules.MostBrute, MeleeWeaponProfile.Fists.BruteDamage);
            Assert.Less(ThrownHitRules.MostBrute, HealthConstants.BruisedThreshold);
            Assert.IsFalse(HitReaction.IsStagger(ThrownHitRules.MostBrute));
        }

        // A body skips its own reaction to a thrown item's hit; a blow in the same frame must still get one.
        [Test]
        public void ANotedThrow_IsForgottenByTheNextHit()
        {
            NotedHit noted = new();
            Assert.IsFalse(noted.Thrown);
            noted.NoteFrom(Vector3.right, null, thrown: true);
            Assert.IsTrue(noted.Thrown);
            noted.NoteFrom(Vector3.right, Vector3.up, thrown: false);
            Assert.IsFalse(noted.Thrown);
        }

        [Test]
        public void Push_IsNothingForAPen_AndLessThanABlowAtItsMost()
        {
            Assert.AreEqual(0f, ThrownHitRules.ShoveShare(0.1f));
            Assert.AreEqual(ThrownHitRules.MostShoveShare, ThrownHitRules.ShoveShare(20f), 1e-4f);
            Assert.Less(ThrownHitRules.MostShoveShare, SS3D.Systems.Combat.Interactions.MeleeHitInteraction.HitPushShoveShare);
        }

        // Stepped as the body's step does it: a push must fit in what is counted as one, and be over by when that ends.
        [TestCase(1f, BodyPushStep.ShoveDecayRate, 1f / 30f)]
        [TestCase(0.3f, BodyPushStep.ShoveDecayRate, 1f / 30f)]
        [TestCase(1f, SeatRules.GlideDecayRate, 1f / 30f)]
        [TestCase(1f, BodyPushStep.ShoveDecayRate, 1f / 60f)]
        public void APush_IsCountedWhole_AndNotForLong(float speed, float decay, float tick)
        {
            BodyMoveState state = new() { Shove = Vector3.right * speed };
            float moved = 0f;
            float lasted = 0f;
            while (state.Shove != Vector3.zero)
            {
                moved += BodyPushStep.TakePush(ref state, false, tick, decay).x;
                lasted += tick;
            }

            float counted = ThrownHitRules.PushMetres(speed, decay);
            Assert.AreEqual(moved, ThrownHitRules.AlongPush(Vector3.right * moved, Vector3.right, counted), 1e-4f, "all of it is the push's");
            Assert.Less(counted, moved * 1.5f, "and little more would be");
            Assert.That(ThrownHitRules.PushSeconds(speed, decay), Is.InRange(lasted, lasted + 0.3f));
        }

        [Test]
        public void AStepOfTheirOwn_IsNotThePushes()
        {
            Assert.AreEqual(0f, ThrownHitRules.AlongPush(Vector3.left, Vector3.right, 0.2f), "against it");
            Assert.AreEqual(0f, ThrownHitRules.AlongPush(Vector3.forward, Vector3.right, 0.2f), "across it");
            Assert.AreEqual(0.2f, ThrownHitRules.AlongPush(Vector3.right, Vector3.right, 0.2f), 1e-4f, "further than it goes");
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
