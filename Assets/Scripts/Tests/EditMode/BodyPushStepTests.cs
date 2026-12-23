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

        /// <summary>No friction in zero-g, beside a structure or not (owner, 2026-12-20; design gravity.md §2).</summary>
        [Test]
        public void Float_NoKeysWithinReach_CoastsOn()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 0f) };

            for (int i = 0; i < 30; i++)
            {
                BodyPushStep.Float(ref state, Vector3.zero, true, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
            }

            Assert.That(state.CoastVelocity, Is.EqualTo(new Vector3(1f, 0f, 0f)));
        }

        [Test]
        public void Float_KeysAgainstTheDriftWithinReach_SlowIt()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 0f) };

            BodyPushStep.Float(ref state, Vector3.left, true, WalkSpeed, WalkAcceleration, RunSpeed, Tick);

            Assert.That(state.CoastVelocity.x, Is.LessThan(1f));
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
        public void Thrust_HeldKeys_PushTheBodyTheirWay_WithNoNeedToReachAStructure()
        {
            BodyMoveState state = new() { Floating = true, CoastVelocity = new Vector3(0f, 0f, 1f) };
            Vector3 keys = new(1f, 0f, 0f);

            Vector3 travelled = Vector3.zero;
            for (int i = 0; i < 30; i++)
            {
                travelled += BodyPushStep.Thrust(ref state, keys, RunSpeed, ZeroGravityRules.JetpackThrust, Tick);
            }

            Assert.That(state.CoastVelocity.x, Is.EqualTo(ZeroGravityRules.JetpackThrust * 30 * Tick).Within(1e-3f), "a second of thrust");
            Assert.That(state.CoastVelocity.z, Is.EqualTo(0f).Within(1e-4f), "the old drift is bled off, not carried on");
            Assert.That(travelled.x, Is.GreaterThan(1.2f), "and the body goes where the keys point");
        }

        [Test]
        public void Thrust_ReleasedKeys_GlideTheBodyToAStop_Unlike_Float()
        {
            BodyMoveState thrust = new() { Floating = true, CoastVelocity = new Vector3(WalkSpeed, 0f, 0f) };
            BodyMoveState drift = thrust;

            Vector3 glide = Vector3.zero;
            for (int i = 0; i < 90; i++)
            {
                glide += BodyPushStep.Thrust(ref thrust, Vector3.zero, RunSpeed, ZeroGravityRules.JetpackThrust, Tick);
                BodyPushStep.Float(ref drift, Vector3.zero, false, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
            }

            Assert.That(thrust.CoastVelocity, Is.EqualTo(Vector3.zero), "the stabilizers stop it");
            Assert.That(glide.x, Is.EqualTo(WalkSpeed * WalkSpeed / (2f * ZeroGravityRules.JetpackStabilize)).Within(0.05f), "after a glide");
            Assert.That(drift.CoastVelocity.x, Is.EqualTo(WalkSpeed), "a body with none drifts on forever out of reach");
        }

        [Test]
        public void Thrust_AShove_StillMovesTheBodyAndDiesAway()
        {
            BodyMoveState state = new() { Floating = true, Shove = new Vector3(0f, 0f, 3f) };

            float way = 0f;
            for (int i = 0; i < 90; i++)
            {
                way += BodyPushStep.Thrust(ref state, Vector3.zero, RunSpeed, ZeroGravityRules.JetpackThrust, Tick).z;
            }

            Assert.That(way, Is.GreaterThan(0.3f), "a blast still shoves a jetpack wearer");
            Assert.That(state.Shove, Is.EqualTo(Vector3.zero), "and it dies away as everywhere");
        }

        [Test]
        public void Thrust_AWind_CarriesTheBody_SlowerThanTheAir()
        {
            BodyMoveState state = new() { Floating = true, Wind = new Vector3(3f, 0f, 0f) };
            BodyMoveState drift = state;

            for (int i = 0; i < 90; i++)
            {
                BodyPushStep.Thrust(ref state, Vector3.zero, RunSpeed, ZeroGravityRules.JetpackThrust, Tick);
                BodyPushStep.Float(ref drift, Vector3.zero, false, WalkSpeed, WalkAcceleration, RunSpeed, Tick);
            }

            Assert.That(state.CoastVelocity.x, Is.LessThan(drift.CoastVelocity.x), "the stabilizers hold back against a draught");
            Assert.That(state.CoastVelocity.x, Is.LessThan(3f), "slower than the air");
        }

        [Test]
        public void Thrust_IsDeterministic_FromTheSameStateAndInput()
        {
            BodyMoveState a = new() { Floating = true, CoastVelocity = new Vector3(1f, 0f, 1f), Wind = new Vector3(0.5f, 0f, 0f) };
            BodyMoveState b = a;

            Vector3 moveA = BodyPushStep.Thrust(ref a, new Vector3(0f, 0f, 1f), RunSpeed, ZeroGravityRules.JetpackThrust, Tick);
            Vector3 moveB = BodyPushStep.Thrust(ref b, new Vector3(0f, 0f, 1f), RunSpeed, ZeroGravityRules.JetpackThrust, Tick);

            Assert.That(moveA, Is.EqualTo(moveB));
            Assert.That(a.CoastVelocity, Is.EqualTo(b.CoastVelocity));
        }

        [Test]
        public void FaceHeading_TurnsTowardTheHeading_NoFasterThanTheFacingRate_AndKeepsTheWayWithNone()
        {
            MovementFeel feel = new();
            BodyMoveState state = new() { Rotation = Quaternion.identity };

            BodyMoveStep.FaceHeading(ref state, Vector3.zero, feel, Tick);
            Assert.That(state.Rotation, Is.EqualTo(Quaternion.identity), "no heading, no turn");

            BodyMoveStep.FaceHeading(ref state, Vector3.right, feel, Tick);
            float turned = Quaternion.Angle(Quaternion.identity, state.Rotation);
            Assert.That(turned, Is.GreaterThan(0f).And.LessThanOrEqualTo(feel.FacingTurnRate * Tick + 1e-3f));
            Assert.That((state.Rotation * Vector3.forward).x, Is.GreaterThan(0f), "turned toward +x");

            for (int i = 0; i < 90; i++)
            {
                BodyMoveStep.FaceHeading(ref state, new Vector3(1f, 5f, 0f), feel, Tick);
            }

            Assert.That(Vector3.Angle(state.Rotation * Vector3.forward, Vector3.right), Is.LessThan(0.1f), "it ends up facing it, height ignored");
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
