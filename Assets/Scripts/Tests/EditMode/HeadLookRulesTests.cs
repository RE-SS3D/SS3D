using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The head following the mouse (owner's request 2026-12-05: hold the right button in Help intent and the head, and a lit
    /// flashlight, turn toward the cursor): when a press becomes a look, when the body may look and turn after it, and which way
    /// a held light points. What the cursor reads as is <see cref="CursorSpotTests"/>.
    /// </summary>
    public sealed class HeadLookRulesTests
    {
        [Test]
        public void Press_IsALookOnlyOnceHeldLongEnough()
        {
            Assert.IsFalse(HeadLookRules.IsHold(0f));
            Assert.IsFalse(HeadLookRules.IsHold(HeadLookRules.HoldSeconds - 0.01f), "a click for the menu");
            Assert.IsTrue(HeadLookRules.IsHold(HeadLookRules.HoldSeconds));
        }

        [Test]
        public void Hold_IsTheLineTheMenuAndTheGunsAimHoldDraw()
        {
            // One line between a click and a hold on the right button; the gun's aim takes Harm and the look is Help-only.
            Assert.AreEqual(RadialWheelRules.ClickSeconds, HeadLookRules.HoldSeconds, "the menu closes on release as the look starts");
            Assert.AreEqual(AimHold.HoldSeconds, HeadLookRules.HoldSeconds, "a click feels the same with a gun or without");
        }

        [Test]
        public void CanLook_NeedsHelpIntent_AStandingBody_AndNoAimHold()
        {
            Assert.IsTrue(HeadLookRules.CanLook(true, true, false));
            Assert.IsFalse(HeadLookRules.CanLook(false, true, false), "Harm's aim turns the head itself");
            Assert.IsFalse(HeadLookRules.CanLook(true, false, false), "knocked down or downed");
            Assert.IsFalse(HeadLookRules.CanLook(true, true, true), "the press is the gun's aim hold");
        }

        [Test]
        public void APressTheGunsAimHolds_NeverLooks_WhicheverTicksFirst()
        {
            // The aim takes Harm and the look's wait ends on the same frame, HoldSeconds after the press.
            AimHold aim = default;
            aim.Press(0f);
            float held = HeadLookRules.HoldSeconds;
            Assert.IsTrue(HeadLookRules.IsHold(held), "the look's wait is over");
            Assert.IsFalse(HeadLookRules.CanLook(true, true, aim.HoldsButton), "the look ticks first: the aim is still pending");

            Assert.AreEqual(AimHoldEvent.Begin, aim.Tick(true, true, held));
            Assert.IsFalse(HeadLookRules.CanLook(true, true, aim.HoldsButton), "the look ticks second: the aim is up");

            Assert.AreEqual(AimHoldEvent.End, aim.Tick(false, true, held + 1f));
            Assert.IsFalse(aim.HoldsButton, "let go: the next press is free");

            aim.Press(0f);
            Assert.AreEqual(AimHoldEvent.None, aim.Tick(true, false, held * 0.5f));
            Assert.IsTrue(HeadLookRules.CanLook(true, true, aim.HoldsButton), "the gun left the hand while it waited: a hold may look");
        }

        [Test]
        public void KeepSideBehind_TakesTheSideOfASpotInFront_AndKeepsItWhileTheSpotIsBehind()
        {
            float side = 0f;
            Assert.AreEqual(90f, HeadLookRules.KeepSideBehind(90f, ref side));
            Assert.AreEqual(1f, side, "the first spot sets the side");

            Assert.AreEqual(170f, HeadLookRules.KeepSideBehind(170f, ref side), "behind, same side");
            Assert.AreEqual(170f, HeadLookRules.KeepSideBehind(-170f, ref side), "crossing straight back keeps the right side, no flip");
            Assert.AreEqual(1f, side);

            Assert.AreEqual(-150f, HeadLookRules.KeepSideBehind(-150f, ref side), "round enough to the left, it follows");
            Assert.AreEqual(-1f, side);
            Assert.AreEqual(-175f, HeadLookRules.KeepSideBehind(175f, ref side), "and now keeps the left");
        }

        [Test]
        public void KeepSideBehind_TheBehindLimitItselfIsStillInFront()
        {
            float side = 1f;
            Assert.AreEqual(-HeadLookRules.BehindYaw, HeadLookRules.KeepSideBehind(-HeadLookRules.BehindYaw, ref side));
            Assert.AreEqual(-1f, side);
        }

        [Test]
        public void KeepSideBehind_ASpotBehindWithNoSideYetTakesItsOwn()
        {
            float side = 0f;
            Assert.AreEqual(-170f, HeadLookRules.KeepSideBehind(-170f, ref side));
            Assert.AreEqual(-1f, side);
        }

        [Test]
        public void Follow_ClosesTheGap_WithoutOvershoot()
        {
            float angle = 0f;
            for (int i = 0; i < 600; i++)
            {
                float next = HeadLookRules.Follow(angle, 40f, 12f, 1000f, 1f / 60f);
                Assert.LessOrEqual(next, 40f, "never past the target");
                Assert.GreaterOrEqual(next, angle, "always toward it");
                angle = next;
            }

            Assert.AreEqual(40f, angle, 0.01f);
        }

        [Test]
        public void Follow_NeverTurnsFasterThanTheCap_WhenTheTargetJumpsToTheOtherLimit()
        {
            const float dt = 1f / 60f;
            const float cap = 240f;
            float angle = 70f;
            float travelled = 0f;
            for (int i = 0; i < 20; i++)
            {
                float next = HeadLookRules.Follow(angle, -70f, 50f, cap, dt);
                Assert.LessOrEqual(Mathf.Abs(next - angle), (cap * dt) + 1e-4f, "a snap from limit to limit is a capped turn");
                travelled += angle - next;
                angle = next;
            }

            Assert.AreEqual(cap * dt * 20f, travelled, 0.01f, "it keeps turning at the cap until it arrives");
        }

        [Test]
        public void ForearmTurn_IsAShareOfTheTurn_UpToItsCap()
        {
            Assert.AreEqual(10f, HeadLookRules.ForearmTurn(40f, 0.25f, 18f), 1e-4f, "a share of a small turn");
            Assert.AreEqual(18f, HeadLookRules.ForearmTurn(160f, 0.25f, 18f), 1e-4f, "never more than its cap, however far the barrel has to go");
            Assert.AreEqual(0f, HeadLookRules.ForearmTurn(0f, 0.25f, 18f));
            Assert.AreEqual(0f, HeadLookRules.ForearmTurn(-5f, 0.25f, 18f), "no negative turn");
        }

        [Test]
        public void LimitTurn_KeepsATurnWithinTheLimit_AsItIs()
        {
            Quaternion turn = Quaternion.AngleAxis(40f, Vector3.up);
            Assert.AreEqual(0f, Quaternion.Angle(turn, HeadLookRules.LimitTurn(turn, 110f)), 1e-3f);
        }

        [Test]
        public void LimitTurn_CutsALongerTurnToTheLimit_AboutTheSameAxis()
        {
            Quaternion turn = Quaternion.AngleAxis(150f, Vector3.right);
            Quaternion limited = HeadLookRules.LimitTurn(turn, 110f);
            Assert.AreEqual(110f, Quaternion.Angle(Quaternion.identity, limited), 1e-2f);
            Vector3 turned = limited * Vector3.forward;
            Vector3 expected = Quaternion.AngleAxis(110f, Vector3.right) * Vector3.forward;
            Assert.That(Vector3.Distance(turned, expected), Is.LessThan(1e-4f));
        }

        [Test]
        public void LimitTurn_TakesTheShortWayRound()
        {
            // 300 degrees about up is 60 the other way: within the limit, so it stays the short turn.
            Quaternion turn = Quaternion.AngleAxis(300f, Vector3.up);
            Quaternion limited = HeadLookRules.LimitTurn(turn, 110f);
            Assert.AreEqual(60f, Quaternion.Angle(Quaternion.identity, limited), 1e-2f);
        }

        [Test]
        public void LimitTurn_OfNoTurn_IsNoTurn()
        {
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, HeadLookRules.LimitTurn(Quaternion.identity, 110f)), 1e-4f);
        }

        [Test]
        public void Follow_AtNoTimePasses_DoesNotMove()
        {
            Assert.AreEqual(12f, HeadLookRules.Follow(12f, 90f, 12f, 240f, 0f));
        }

        [Test]
        public void TorsoTwist_IsAShareOfTheBearing_UpToItsCap_EitherSide()
        {
            Assert.AreEqual(12f, HeadLookRules.TorsoTwist(30f, 0.4f, 28f), 1e-4f, "a share of a small bearing");
            Assert.AreEqual(-12f, HeadLookRules.TorsoTwist(-30f, 0.4f, 28f), 1e-4f, "to the left too");
            Assert.AreEqual(28f, HeadLookRules.TorsoTwist(170f, 0.4f, 28f), 1e-4f, "never more than the cap");
            Assert.AreEqual(-28f, HeadLookRules.TorsoTwist(-170f, 0.4f, 28f), 1e-4f);
            Assert.AreEqual(0f, HeadLookRules.TorsoTwist(0f, 0.4f, 28f));
        }

        [Test]
        public void TorsoTwist_NoShareOrNoCap_IsNoTwist()
        {
            Assert.AreEqual(0f, HeadLookRules.TorsoTwist(90f, 0f, 28f));
            Assert.AreEqual(0f, HeadLookRules.TorsoTwist(90f, 0.4f, 0f));
            Assert.AreEqual(0f, HeadLookRules.TorsoTwist(90f, 0.4f, -5f), "a negative cap is none");
        }

        [Test]
        public void BodyTurn_IsNothingInsideTheLeash_AndTheExcessPastIt()
        {
            Assert.AreEqual(0f, HeadLookRules.BodyTurn(0f, 55f));
            Assert.AreEqual(0f, HeadLookRules.BodyTurn(55f, 55f), "right at the leash");
            Assert.AreEqual(0f, HeadLookRules.BodyTurn(-40f, 55f));
            Assert.AreEqual(35f, HeadLookRules.BodyTurn(90f, 55f), 1e-4f, "turns right for the part past it");
            Assert.AreEqual(-35f, HeadLookRules.BodyTurn(-90f, 55f), 1e-4f, "and left");
        }

        [Test]
        public void BodyTurn_BringsTheCursorBackToTheLeash_NotToTheMiddle()
        {
            // After the body has turned by the excess, the cursor sits at the leash: the head and torso keep looking a little aside.
            float bearing = 130f;
            float after = bearing - HeadLookRules.BodyTurn(bearing, HeadLookRules.BodyTurnBearing);
            Assert.AreEqual(HeadLookRules.BodyTurnBearing, after, 1e-4f);
        }

        [Test]
        public void BodyTurn_WithKeepSideBehind_CrossingStraightBackKeepsTurningTheSameWay()
        {
            float side = 0f;
            float first = HeadLookRules.BodyTurn(HeadLookRules.KeepSideBehind(120f, ref side), HeadLookRules.BodyTurnBearing);
            float behind = HeadLookRules.BodyTurn(HeadLookRules.KeepSideBehind(170f, ref side), HeadLookRules.BodyTurnBearing);
            float across = HeadLookRules.BodyTurn(HeadLookRules.KeepSideBehind(-170f, ref side), HeadLookRules.BodyTurnBearing);
            Assert.Greater(first, 0f);
            Assert.Greater(behind, first);
            Assert.AreEqual(behind, across, 1e-4f, "the cursor crossing behind the body does not turn it back the other way");
        }

        [Test]
        public void BodyTurnBearing_LeavesTheHeadRoomToTurn()
        {
            // The torso takes its share of the leash's bearing, so the head is short of its own limit when the body follows.
            float twist = HeadLookRules.TorsoTwist(HeadLookRules.BodyTurnBearing, 0.4f, 28f);
            Assert.Less(HeadLookRules.BodyTurnBearing - twist, 70f);
            Assert.Greater(HeadLookRules.BodyTurnBearing, 0f);
        }

        [Test]
        public void CanTurnBody_OnlyStandingStill_WithNothingElseTurningOrHoldingIt()
        {
            Assert.IsTrue(HeadLookRules.CanTurnBody(false, false, false));
            Assert.IsFalse(HeadLookRules.CanTurnBody(true, false, false), "a walking body faces where it goes");
            Assert.IsFalse(HeadLookRules.CanTurnBody(false, true, false), "a stance or a throw has the facing");
            Assert.IsFalse(HeadLookRules.CanTurnBody(false, false, true), "a kneeling body stays on its work");
        }

        [Test]
        public void DirectionAt_IsTheAnglesTurnedBack_IntoADirection()
        {
            Vector3 from = new(0f, 1f, 0f);
            Vector3 spot = new(3f, 0f, 3f);
            HeadLookRules.LightAngles(from, spot, Vector3.forward, out float yaw, out float pitch);
            Assert.AreEqual(45f, yaw, 1e-3f);
            Assert.AreEqual(-Mathf.Atan2(1f, 3f * Mathf.Sqrt(2f)) * Mathf.Rad2Deg, pitch, 1e-3f);

            Vector3 direction = HeadLookRules.DirectionAt(Vector3.forward, yaw, pitch);
            Vector3 expected = (spot - from).normalized;
            Assert.That(Vector3.Distance(direction, expected), Is.LessThan(1e-4f));
        }

        [Test]
        public void FollowTurn_ClosesTheGap_WithoutOvershoot()
        {
            Quaternion wanted = Quaternion.AngleAxis(100f, Vector3.right);
            Quaternion current = Quaternion.identity;
            for (int i = 0; i < 600; i++)
            {
                Quaternion next = HeadLookRules.FollowTurn(current, wanted, 14f, 1000f, 1f / 60f);
                // Quaternion.Angle is only good to a few hundredths of a degree near zero.
                Assert.LessOrEqual(Quaternion.Angle(next, wanted), Quaternion.Angle(current, wanted) + 0.2f, "always toward it");
                current = next;
            }

            Assert.AreEqual(0f, Quaternion.Angle(current, wanted), 0.2f);
        }

        [Test]
        public void FollowTurn_WhenTheTurnsAxisFlips_SweepsAtTheCap_NotInAJump()
        {
            // A wrist turn of 110 degrees about one axis, then about the opposite one: 140 degrees apart the short way.
            const float dt = 1f / 60f;
            const float cap = 540f;
            Quaternion current = Quaternion.AngleAxis(110f, Vector3.right);
            Quaternion wanted = Quaternion.AngleAxis(110f, Vector3.left);
            for (int i = 0; i < 60; i++)
            {
                Quaternion next = HeadLookRules.FollowTurn(current, wanted, 14f, cap, dt);
                Assert.LessOrEqual(Quaternion.Angle(current, next), (cap * dt) + 0.01f, "never faster than the cap");
                current = next;
            }

            Assert.AreEqual(0f, Quaternion.Angle(current, wanted), 1f, "and it arrives");
        }

        [Test]
        public void FollowTurn_AtNoTimePasses_DoesNotMove()
        {
            Quaternion current = Quaternion.AngleAxis(30f, Vector3.up);
            Quaternion next = HeadLookRules.FollowTurn(current, Quaternion.AngleAxis(120f, Vector3.up), 14f, 540f, 0f);
            Assert.AreEqual(0f, Quaternion.Angle(current, next), 1e-4f);
        }

        [Test]
        public void LightAimFollower_FirstFollowIsTheSpotsOwnDirection()
        {
            Vector3 lamp = new(0f, 1f, 0f);
            Assert.That(Vector3.Distance(FirstAim(lamp, new Vector3(0f, 1f, 4f)), Vector3.forward), Is.LessThan(1e-4f), "ahead");
            Assert.That(Vector3.Distance(FirstAim(lamp, new Vector3(5f, 1f, 0f)), Vector3.right), Is.LessThan(1e-4f), "beside the body");
            Assert.That(Vector3.Distance(FirstAim(lamp, lamp), Vector3.forward), Is.LessThan(1e-4f), "right at the light: forward");

            Vector3 floor = FirstAim(lamp, new Vector3(0f, 0f, 1f));
            Assert.AreEqual(-45f, Mathf.Asin(floor.y) * Mathf.Rad2Deg, 0.01f, "down to the floor");
            Assert.Greater(floor.z, 0f);
        }

        [Test]
        public void LightAimFollower_KeepsWithinThePitchLimits()
        {
            Vector3 steepDown = FirstAim(new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 0.01f));
            Assert.AreEqual(-80f, Mathf.Asin(steepDown.y) * Mathf.Rad2Deg, 0.01f);

            Vector3 steepUp = FirstAim(Vector3.zero, new Vector3(0f, 9f, 0.01f));
            Assert.AreEqual(60f, Mathf.Asin(steepUp.y) * Mathf.Rad2Deg, 0.01f);
        }

        /// <summary>Where a light that was not aiming yet points: the spot's own direction, within the limits.</summary>
        private static Vector3 FirstAim(Vector3 lamp, Vector3 spot) =>
            new LightAimFollower().Follow(lamp, spot, Vector3.forward, 100f, 80f, 60f, 10f, 220f, 1f / 60f);

        [Test]
        public void LightAimFollower_ASpotGoingRoundTheBack_IsNeverASnap()
        {
            // The cursor circles the body 3 m out, one degree a frame, all the way round and on to the front again: the
            // light's direction never turns faster than the cap, which the old clamped yaw (+100 to -100 across the back) did.
            const float dt = 1f / 60f;
            const float cap = 220f;
            LightAimFollower follower = new();
            Vector3 from = new(0f, 1f, 0f);
            Vector3 previous = Vector3.zero;
            float worst = 0f;
            for (int degrees = 0; degrees <= 720; degrees++)
            {
                Vector3 spot = new(Mathf.Sin(degrees * Mathf.Deg2Rad) * 3f, 0f, Mathf.Cos(degrees * Mathf.Deg2Rad) * 3f);
                Vector3 direction = follower.Follow(from, spot, Vector3.forward, 100f, 80f, 60f, 10f, cap, dt);
                if (degrees > 0)
                {
                    worst = Mathf.Max(worst, Vector3.Angle(previous, direction));
                }

                previous = direction;
            }

            Assert.LessOrEqual(worst, (cap * dt) + 0.05f, "the turn round the back stays a capped turn");
        }

        [Test]
        public void LightAimFollower_StaysWithinTheArmsReach_RoundTheBody()
        {
            LightAimFollower follower = new();
            Vector3 direction = Vector3.zero;
            for (int i = 0; i < 300; i++)
            {
                direction = follower.Follow(Vector3.zero, new Vector3(0f, 0f, -5f), Vector3.forward, 100f, 80f, 60f, 10f, 220f, 1f / 60f);
            }

            float yaw = Vector3.SignedAngle(Vector3.forward, new Vector3(direction.x, 0f, direction.z), Vector3.up);
            Assert.AreEqual(100f, Mathf.Abs(yaw), 0.05f, "the light does not turn further than the arm reaches");
        }

        [Test]
        public void LightAimFollower_ASpotRightByTheLight_LeavesTheYawWhereItWas()
        {
            LightAimFollower follower = new();
            Vector3 from = new(0f, 1f, 0f);
            Vector3 first = follower.Follow(from, new Vector3(3f, 1f, 0f), Vector3.forward, 100f, 80f, 60f, 10f, 220f, 1f / 60f);
            Vector3 near = follower.Follow(from, new Vector3(0.01f, 0f, 0.02f), Vector3.forward, 100f, 80f, 60f, 1000f, 100000f, 1f);
            float firstYaw = Vector3.SignedAngle(Vector3.forward, new Vector3(first.x, 0f, first.z), Vector3.up);
            float nearYaw = Vector3.SignedAngle(Vector3.forward, new Vector3(near.x, 0f, near.z), Vector3.up);
            Assert.AreEqual(firstYaw, nearYaw, 0.01f, "a spot under the hand has no bearing: the yaw stays, only the pitch goes down");
            Assert.Less(near.y, first.y);
        }

        [Test]
        public void LightAimFollower_ResetStartsFromTheSpotAgain()
        {
            LightAimFollower follower = new();
            Vector3 from = Vector3.zero;
            follower.Follow(from, new Vector3(4f, 0f, 0f), Vector3.forward, 100f, 80f, 60f, 10f, 220f, 1f / 60f);
            follower.Reset();
            Vector3 direction = follower.Follow(from, new Vector3(-4f, 0f, 0f), Vector3.forward, 100f, 80f, 60f, 10f, 220f, 1f / 60f);
            Assert.That(Vector3.Distance(direction, Vector3.left), Is.LessThan(1e-4f), "no sweep from the old spot");
        }
    }
}
