using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.4 (Documents/architecture/systems/body-network.md): the float and the outside
    /// pushes in the movement step. Entering the float coasts with the walk (or a get-up's drift), wind eases in and moves
    /// the body, a shove dies away, and the server's queued pushes land at its next step (<see cref="BodyPushStep"/>,
    /// <see cref="ServerBodyPushes"/>). The owner holds the wind the reconcile brought, so a steady gust replays exactly.
    /// </summary>
    public class BodyPushStepTests
    {
        private const float Tick = 1f / 30f;
        private const float WalkSpeed = 1.2f;
        private const float WalkAcceleration = 40f;
        private const float RunSpeed = 4f;

        [Test]
        public void SetFloating_EnteringTheFloat_CoastsWithTheWalk()
        {
            BodyMoveState state = new() { CoastVelocity = new Vector3(0f, 0f, 5f) };

            BodyPushStep.SetFloating(ref state, true, new Vector3(3f, 0f, 0f));

            Assert.IsTrue(state.Floating);
            Assert.That(state.CoastVelocity, Is.EqualTo(new Vector3(3f, 0f, 0f)), "the walk it left the floor with wins");
        }

        [Test]
        public void SetFloating_EnteringStill_KeepsAGetUpsDrift()
        {
            BodyMoveState state = new() { CoastVelocity = new Vector3(0f, 0f, 1.5f) };

            BodyPushStep.SetFloating(ref state, true, Vector3.zero);

            Assert.That(state.CoastVelocity, Is.EqualTo(new Vector3(0f, 0f, 1.5f)));
        }

        [Test]
        public void SetFloating_StillFloating_KeepsItsCoast()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 0f) };

            BodyPushStep.SetFloating(ref state, true, new Vector3(0f, 0f, 3f));

            Assert.That(state.CoastVelocity, Is.EqualTo(new Vector3(1f, 0f, 0f)), "only entering the float takes the walk");
        }

        [Test]
        public void SetFloating_OnSupport_StopsTheCoast()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 0f) };

            BodyPushStep.SetFloating(ref state, false, Vector3.zero);

            Assert.IsFalse(state.Floating);
            Assert.That(state.CoastVelocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ResolveCoastVelocity_StandingStill_CoastsAtRest()
        {
            Assert.That(BodyPushStep.ResolveCoastVelocity(Vector3.zero, Vector3.zero), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void FollowWind_EasesIn_AndRestsOnceTheAirIsStill()
        {
            BodyMoveState state = default;
            Vector3 air = new(3f, 0f, 0f);

            BodyPushStep.FollowWind(ref state, air, Tick);
            Assert.That(state.Wind.x, Is.GreaterThan(0f).And.LessThan(air.x), "it eases in, not one jump");

            for (int i = 0; i < 60; i++)
            {
                BodyPushStep.FollowWind(ref state, Vector3.zero, Tick);
            }

            Assert.That(state.Wind, Is.EqualTo(Vector3.zero), "a passed gust stops dead, not forever small");
        }

        [Test]
        public void TakePush_MovesByItsShareOfTheWindAndShove_AndTheShoveDiesAway()
        {
            BodyMoveState state = new() { Wind = new Vector3(3f, 0f, 0f), Shove = new Vector3(0f, 0f, 2f) };

            Vector3 push = BodyPushStep.TakePush(ref state, true, Tick);

            Assert.That(push.x, Is.EqualTo(AtmosWind.UprightPush(state.Wind).x * Tick).Within(1e-6f), "feet grip the deck");
            Assert.That(push.z, Is.EqualTo(2f * Tick).Within(1e-6f));
            Assert.That(state.Shove.z, Is.LessThan(2f), "the shove dies away");
            for (int i = 0; i < 30; i++)
            {
                BodyPushStep.TakePush(ref state, true, Tick);
            }

            Assert.That(state.Shove, Is.EqualTo(Vector3.zero), "within a second");
            Assert.That(state.Wind, Is.EqualTo(new Vector3(3f, 0f, 0f)), "the wind is the air's, not used up");
        }

        [Test]
        public void UprightWind_ATugCanBeWalked_ButARunCantBeatTheHoleEdge()
        {
            Assert.That(AtmosWind.UprightPush(Vector3.left).magnitude, Is.LessThan(WalkSpeed), "walking beats the mid-room tug");
            Assert.That(AtmosWind.UprightPush(Vector3.left * 3.7f).magnitude, Is.LessThan(RunSpeed), "a run gets clear two tiles out");

            BodyMoveState state = new() { Wind = Vector3.left * AtmosWind.MaxSpeed };
            Vector3 push = BodyPushStep.TakePush(ref state, true, Tick);
            float runAway = RunSpeed * Tick;
            Assert.That(runAway + push.x, Is.LessThan(0f), "beside a hole a run makes no headway (design §2)");
        }

        [Test]
        public void TakePush_Floating_LeavesTheWindToTheCoast()
        {
            BodyMoveState state = new() { Wind = new Vector3(3f, 0f, 0f) };

            Assert.That(BodyPushStep.TakePush(ref state, false, Tick), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Float_WindDragsTheCoastAlong_NoFasterThanARun()
        {
            BodyMoveState state = new() { Floating = true, Wind = new Vector3(30f, 0f, 0f) };

            for (int i = 0; i < 300; i++)
            {
                BodyPushStep.Float(ref state, Vector3.zero, false, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
            }

            Assert.That(state.CoastVelocity.x, Is.GreaterThan(1f), "the gust carries the body");
            Assert.That(state.CoastVelocity.magnitude, Is.LessThanOrEqualTo(RunSpeed + 1e-4f));
        }

        [Test]
        public void Float_NoKeysWithinReach_Brakes()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 0f) };

            for (int i = 0; i < 30; i++)
            {
                BodyPushStep.Float(ref state, Vector3.zero, true, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
            }

            Assert.That(state.CoastVelocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Float_OutOfReach_CoastsOn_AndMovesByTheCoast()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 0f) };

            Vector3 move = BodyPushStep.Float(ref state, Vector3.forward, false, WalkSpeed, WalkAcceleration, RunSpeed, Tick);

            Assert.That(state.CoastVelocity, Is.EqualTo(new Vector3(1f, 0f, 0f)), "keys out of reach push nothing");
            Assert.That(move.x, Is.EqualTo(Tick).Within(1e-6f));
        }

        /// <summary>
        /// The owner replays from a reconcile holding the wind it carried; the server eases toward the air. Under a steady
        /// gust the body already feels, the two are the same step, so a steady wind costs no correction.
        /// </summary>
        [Test]
        public void SteadyWind_OwnerHoldingIt_StepsAsTheServer()
        {
            Vector3 air = new(2f, 0f, 1f);
            BodyMoveState server = new() { Floating = true, Wind = air };
            BodyMoveState owner = server;

            for (int i = 0; i < 20; i++)
            {
                BodyPushStep.FollowWind(ref server, air, Tick);
                BodyPushStep.FollowWind(ref owner, owner.Wind, Tick);
                BodyPushStep.Float(ref server, Vector3.zero, false, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
                BodyPushStep.Float(ref owner, Vector3.zero, false, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
            }

            Assert.That(owner.Wind, Is.EqualTo(server.Wind));
            Assert.That(owner.CoastVelocity, Is.EqualTo(server.CoastVelocity));
        }

        [Test]
        public void ServerPushes_AShoveReplacesTheLast()
        {
            ServerBodyPushes pushes = new();
            BodyMoveState state = new() { Shove = new Vector3(1f, 0f, 0f) };

            pushes.Shove(new Vector3(0f, 0f, 3f));
            pushes.ApplyTo(ref state, RunSpeed);

            Assert.That(state.Shove, Is.EqualTo(new Vector3(0f, 0f, 3f)));
        }

        [Test]
        public void ServerPushes_ACoastImpulse_LandsOnlyWhileFloating_AndOnce()
        {
            ServerBodyPushes pushes = new();
            BodyMoveState standing = default;
            BodyMoveState floating = new() { Floating = true };

            pushes.CoastImpulse(new Vector3(-2f, 0f, 0f));
            pushes.ApplyTo(ref standing, RunSpeed);
            pushes.CoastImpulse(new Vector3(-2f, 0f, 0f));
            pushes.ApplyTo(ref floating, RunSpeed);
            pushes.ApplyTo(ref floating, RunSpeed);

            Assert.That(standing.CoastVelocity, Is.EqualTo(Vector3.zero), "on the deck there is no coast");
            Assert.That(floating.CoastVelocity, Is.EqualTo(new Vector3(-2f, 0f, 0f)), "a throw's recoil, taken once");
        }

        [Test]
        public void ServerPushes_ACoastImpulse_IsCappedAtARun()
        {
            ServerBodyPushes pushes = new();
            BodyMoveState floating = new() { Floating = true, CoastVelocity = new Vector3(RunSpeed, 0f, 0f) };

            pushes.CoastImpulse(new Vector3(2f, 0f, 0f));
            pushes.ApplyTo(ref floating, RunSpeed);

            Assert.That(floating.CoastVelocity.magnitude, Is.EqualTo(RunSpeed).Within(1e-5f));
        }

        [Test]
        public void AddedShoves_SumOnTheShoveTheBodyHas_UpToTheCap()
        {
            BodyMoveState state = new() { Shove = new Vector3(1f, 0f, 0f) };
            ServerBodyPushes pushes = new();

            pushes.AddSeatPush(new Vector3(1.5f, 0f, 0f), SeatRules.MaxGlide, 0f);
            pushes.ApplyTo(ref state, RunSpeed);
            Assert.That(state.Shove.x, Is.EqualTo(2.5f).Within(1e-5f), "a second spray adds to the glide");

            for (int i = 0; i < 5; i++)
            {
                pushes.AddSeatPush(new Vector3(SeatRules.SprayPush, 0f, 0f), SeatRules.MaxGlide, 0f);
            }

            pushes.ApplyTo(ref state, RunSpeed);
            Assert.That(state.Shove.magnitude, Is.EqualTo(SeatRules.MaxGlide).Within(1e-5f));
        }

        [Test]
        public void ASeatSpinKick_AddsToTheSpin_NoFasterThanTheFastest()
        {
            BodyMoveState state = new() { SeatSpin = 100f };
            ServerBodyPushes pushes = new();

            pushes.AddSeatPush(Vector3.zero, 0f, SeatRules.SpraySpin);
            pushes.ApplyTo(ref state, RunSpeed);
            Assert.That(state.SeatSpin, Is.EqualTo(100f + SeatRules.SpraySpin).Within(1e-3f));

            pushes.AddSeatPush(Vector3.zero, 0f, 10f * SeatRules.SpraySpin);
            pushes.ApplyTo(ref state, RunSpeed);
            Assert.That(state.SeatSpin, Is.EqualTo(SeatRules.SpinMaxRate).Within(1e-3f));
        }

        [Test]
        public void ARollingSeatsGlide_GoesFurtherThanAStandingShove()
        {
            BodyMoveState standing = new() { Shove = new Vector3(SeatRules.SprayPush, 0f, 0f) };
            BodyMoveState rolling = standing;
            float standingWay = 0f;
            float rollingWay = 0f;
            for (int i = 0; i < 300; i++)
            {
                standingWay += BodyPushStep.TakePush(ref standing, false, Tick).x;
                rollingWay += BodyPushStep.TakePush(ref rolling, false, Tick, SeatRules.GlideDecayRate).x;
            }

            Assert.That(standingWay, Is.LessThan(rollingWay / 3f), "a standing body moves far less");
            Assert.That(rollingWay, Is.GreaterThan(2f), "a spray glides the chair two tiles or more");
            Assert.That(rolling.Shove, Is.EqualTo(Vector3.zero), "and it comes to rest");
        }
    }
}
