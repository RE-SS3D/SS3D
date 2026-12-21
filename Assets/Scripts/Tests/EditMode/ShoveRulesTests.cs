using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Shoving;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The shove's rules (catalog U33, /tg/ <c>/mob/living/proc/disarm</c>): which way it pushes, how far a slide goes,
    /// when a body falls or drops what it holds, and that the entry works in either intent and is never a plain click.
    /// </summary>
    public sealed class ShoveRulesTests
    {
        [Test]
        public void Direction_PointsFromShoverToTarget_FlatOnTheDeck()
        {
            Vector3 direction = ShoveRules.Direction(Vector3.zero, new Vector3(3f, 1.2f, 4f), Vector3.right);

            Assert.AreEqual(0f, direction.y, 1e-5f);
            Assert.AreEqual(0.6f, direction.x, 1e-4f);
            Assert.AreEqual(0.8f, direction.z, 1e-4f);
        }

        [Test]
        public void Direction_ForATargetOnTopOfTheShover_IsTheWayTheShoverFaces()
        {
            Vector3 direction = ShoveRules.Direction(Vector3.one, Vector3.one + (Vector3.up * 0.5f), new Vector3(0f, 0.3f, -2f));

            Assert.AreEqual(Vector3.back, direction);
        }

        [TestCase(false, false, ShoveOutcome.Push)]
        [TestCase(false, true, ShoveOutcome.KnockDown)]
        [TestCase(true, false, ShoveOutcome.PushAndDisarm)]
        [TestCase(true, true, ShoveOutcome.PushAndDisarm)]
        public void BodyOutcome_FollowsTg(bool lying, bool blocked, ShoveOutcome expected)
        {
            Assert.AreEqual(expected, ShoveRules.BodyOutcome(lying, blocked));
        }

        [Test]
        public void Blocked_OnlyBySomethingWithinTheTileTheShoveCarries()
        {
            Assert.IsTrue(ShoveRules.IsBlocked(true, 0.05f), "a wall the body is against");
            Assert.IsTrue(ShoveRules.IsBlocked(true, ShoveRules.Distance * 0.9f));
            Assert.IsFalse(ShoveRules.IsBlocked(true, ShoveRules.Distance), "just past the tile");
            Assert.IsFalse(ShoveRules.IsBlocked(false, 0f), "nothing hit");
        }

        [Test]
        public void Slide_CarriesAboutOneTile_ThenStops()
        {
            Vector3 velocity = Vector3.forward * ShoveRules.Speed;
            float travelled = 0f;
            for (int frame = 0; frame < 600 && velocity != Vector3.zero; frame++)
            {
                travelled += ShoveRules.SlideStep(ref velocity, 1f / 60f).magnitude;
            }

            Assert.AreEqual(Vector3.zero, velocity, "the slide comes to rest");
            Assert.AreEqual(ShoveRules.Distance, travelled, 0.1f);
        }

        [Test]
        public void Slide_DoesNotMoveAtRestOrWithoutTime()
        {
            Vector3 resting = Vector3.zero;
            Vector3 moving = Vector3.right * ShoveRules.Speed;

            Assert.AreEqual(Vector3.zero, ShoveRules.SlideStep(ref resting, 0.02f));
            Assert.AreEqual(Vector3.zero, ShoveRules.SlideStep(ref moving, 0f));
        }

        [Test]
        public void ItemSpeed_IsFullUpToOneKilogram_AndFallsWithMass()
        {
            Assert.AreEqual(ShoveRules.ItemSpeedAtOneKilogram, ShoveRules.ItemSpeed(0.2f), 1e-5f);
            Assert.AreEqual(ShoveRules.ItemSpeedAtOneKilogram, ShoveRules.ItemSpeed(1f), 1e-5f);
            Assert.AreEqual(ShoveRules.ItemSpeedAtOneKilogram / 4f, ShoveRules.ItemSpeed(4f), 1e-5f);
        }

        [Test]
        public void Entry_WorksInEitherIntent_AndNeverAPlainClick()
        {
            ShoveInteraction shove = new(null);

            Assert.IsTrue(InteractionPipeline.MatchesIntent(shove, IntentType.Help), "F shoves in Help (owner, 2026-12-12)");
            Assert.IsTrue(InteractionPipeline.MatchesIntent(shove, IntentType.Harm));
            Assert.IsInstanceOf<IMenuOnlyInteraction>(shove);
            Assert.AreEqual(InteractionClip.Shove, shove.Clip, "the body plays the shove");
            Assert.IsFalse(shove.CanInteract(null), "no target, no shove");
        }
    }
}
