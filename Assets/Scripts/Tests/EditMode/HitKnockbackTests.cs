using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// combat.md §5 Knockback: a hit that leaves a body standing pushes it flat away from where the hit came from, by its
    /// share of a shove (<see cref="HitKnockback"/>); nothing for a body that is down, a hit with no origin or no share.
    /// </summary>
    public class HitKnockbackTests
    {
        private static readonly Vector3 Body = new(2f, 0f, 0f);

        [Test]
        public void TryGetPush_StandingBody_PushesFlatAwayByItsShare()
        {
            Assert.IsTrue(HitKnockback.TryGetPush(Body, new Vector3(0f, 1.5f, 0f), 0.5f, true, out Vector3 push));

            Assert.That(push.y, Is.EqualTo(0f), "the push is flat, whatever height the hit came from");
            Assert.That(push.x, Is.EqualTo(BodyPushStep.ShoveDecayRate * 0.5f).Within(1e-4f), "away from the hit, by half a shove");
            Assert.That(push.z, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void TryGetPush_NoOrigin_DoesNothing()
        {
            Assert.IsFalse(HitKnockback.TryGetPush(Body, null, 0.5f, true, out Vector3 push));
            Assert.That(push, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void TryGetPush_BodyNotStanding_DoesNothing()
        {
            Assert.IsFalse(HitKnockback.TryGetPush(Body, Vector3.zero, 0.5f, false, out Vector3 push));
            Assert.That(push, Is.EqualTo(Vector3.zero));
        }

        [TestCase(0f)]
        [TestCase(-0.2f)]
        public void TryGetPush_NoShare_DoesNothing(float share)
        {
            Assert.IsFalse(HitKnockback.TryGetPush(Body, Vector3.zero, share, true, out Vector3 push));
            Assert.That(push, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void TryGetPush_HitFromRightAbove_DoesNothing()
        {
            Assert.IsFalse(HitKnockback.TryGetPush(Body, Body + Vector3.up, 0.5f, true, out _), "no flat direction to push in");
        }
    }
}
