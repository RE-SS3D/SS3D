using System;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Vehicles;
using UnityEngine;

namespace SS3D.Tests.EditMode.Vehicles
{
    /// <summary>How a vehicle drives (cleaning.md §4a, <see cref="DriveRules"/>): turning, backing out, stopping at people and coasting.</summary>
    public sealed class DriveRulesTests
    {
        private const float Tick = 1f / 30f;

        private static readonly DriveSpec Spec = new() { Speed = 3f, TurnRate = 180f, Acceleration = 6f, Coast = 8f, Brake = 15f, ReverseShare = 0.5f };

        [Test]
        public void AheadItReachesItsSpeedAndNoMore()
        {
            Cart cart = new();
            cart.Drive(0f, 2f);
            Assert.AreEqual(3f, cart.State.Speed, 0.01f);
            Assert.AreEqual(0f, cart.Position.x, 0.01f, "straight on");
            Assert.Greater(cart.Position.z, 4f);
        }

        [Test]
        public void ItTurnsAtItsRateBeforeItGoes()
        {
            Cart cart = new();
            cart.Drive(90f, 0.25f);
            Assert.AreEqual(45f, cart.Yaw, 7f, "a quarter second at 180 degrees a second");
            cart.Drive(90f, 1f);
            Assert.AreEqual(90f, cart.Yaw, 0.1f);
        }

        [Test]
        public void InTheOpenBackTurnsItRoundRatherThanReversing()
        {
            Cart cart = new();
            cart.Drive(180f, 2f);
            Assert.IsFalse(cart.State.Reversing);
            Assert.AreEqual(180f, cart.Yaw, 0.1f);
            Assert.Greater(cart.State.Speed, 0f);
        }

        [Test]
        public void WithNoRoomToTurnItBacksUpAtHalfSpeedAndStraight()
        {
            Cart cart = new(Corridor);
            cart.Drive(180f, 2f);
            Assert.IsTrue(cart.State.Reversing);
            Assert.AreEqual(-1.5f, cart.State.Speed, 0.05f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, cart.Yaw), 1f, "its back to the way it goes");
            Assert.Less(cart.Position.z, -1.5f);
        }

        [Test]
        public void BackingOutOfACorridorItGoesOnBackingUntilTheKeysChange()
        {
            Cart cart = new((position, yaw) => position.z > -2f && Corridor(position, yaw));
            cart.Drive(180f, 3f);
            Assert.Less(cart.Position.z, -2f, "out of the corridor");
            Assert.IsTrue(cart.State.Reversing, "the same key still held");

            cart.Release(Tick);
            Assert.IsFalse(cart.State.Reversing, "let go");
            cart.Drive(180f, 2f);
            Assert.IsFalse(cart.State.Reversing);
            Assert.AreEqual(180f, cart.Yaw, 0.1f, "now it turns round");
        }

        [Test]
        public void KeysPointingElsewhereEndTheReverse()
        {
            Cart cart = new(Corridor);
            cart.Drive(180f, 1f);
            cart.Drive(150f, Tick);
            Assert.IsTrue(cart.State.Reversing, "within the hold");
            cart.Drive(0f, 1f);
            Assert.IsFalse(cart.State.Reversing);
            Assert.Greater(cart.State.Speed, 0f);
        }

        [Test]
        public void SidewaysInACorridorItStaysPut()
        {
            Cart cart = new((position, yaw) => Mathf.Abs(position.x) > 0.2f || Corridor(position, yaw));
            cart.Drive(90f, 2f);
            Assert.IsFalse(cart.State.Reversing);
            Assert.Less(cart.Position.magnitude, 2f, "it only creeps along what little it turned");
        }

        [Test]
        public void LetGoItCoastsToAStopInUnderHalfASecondAndBrakesSooner()
        {
            Cart coasting = new();
            coasting.Drive(0f, 2f);
            coasting.Release(0.45f);
            Assert.AreEqual(0f, coasting.State.Speed, 0.001f);

            Cart braking = new();
            braking.Drive(0f, 2f);
            braking.Release(0.25f, true);
            Assert.AreEqual(0f, braking.State.Speed, 0.001f);
        }

        [Test]
        public void ARiderGetsOffOnlyOnceItHasStopped()
        {
            Assert.IsFalse(DriveRules.MayGetOff(3f));
            Assert.IsFalse(DriveRules.MayGetOff(-1.5f));
            Assert.IsTrue(DriveRules.MayGetOff(0.1f));
        }

        [Test]
        public void SomeoneAheadStopsItAndSomeoneBehindDoesNot()
        {
            Vector3 ahead = new(0f, 0f, 3f);
            Assert.AreEqual(0f, DriveRules.StopAt(ahead, Vector3.zero, new Vector3(0f, 0f, 0.7f), 0.75f).magnitude, 0.001f, "in front");
            Assert.AreEqual(ahead, DriveRules.StopAt(ahead, Vector3.zero, new Vector3(0f, 0f, 0.8f), 0.75f), "not there yet");
            Assert.AreEqual(ahead, DriveRules.StopAt(ahead, Vector3.zero, new Vector3(0f, 0f, -0.5f), 0.75f), "behind");
        }

        [Test]
        public void AWallTakesTheSpeedItDidNotMake()
        {
            DriveState state = new() { Speed = 3f };
            DriveRules.Settle(ref state, Vector3.zero, 0f, Tick);
            Assert.AreEqual(0f, state.Speed);

            state.Speed = 2f;
            DriveRules.Settle(ref state, new Vector3(0f, 0f, 3f * Tick), 0f, Tick);
            Assert.AreEqual(2f, state.Speed, 0.001f, "a push along doesn't speed it up");
        }

        [Test]
        public void StandingInSomethingItMayMoveOutButNotFurtherIn()
        {
            Room room = new((position, _) => position.z > 0f);
            Assert.IsFalse(DriveRules.MayStand(room, new Vector3(0f, 0f, -1f), 0f, new Vector3(0f, 0f, 1f), 0f), "into it");
            Assert.IsTrue(DriveRules.MayStand(room, new Vector3(0f, 0f, 1f), 0f, new Vector3(0f, 0f, -1f), 0f), "out of it");
            Assert.IsTrue(DriveRules.MayStand(null, Vector3.zero, 0f, Vector3.one, 90f), "nothing round it");
        }

        [Test]
        public void ParkingMovesItNoFurtherThanItsLimitAndNeverUp()
        {
            Assert.AreEqual(new Vector3(0.1f, 0f, 0f), VehicleParking.Add(Vector3.zero, new Vector3(0.1f, 0.4f, 0f)));
            Assert.AreEqual(VehicleParking.MaxNudge, VehicleParking.Add(new Vector3(0.2f, 0f, 0f), new Vector3(0.3f, 0f, 0f)).magnitude, 0.001f);
        }

        [Test]
        public void TheSteeringTurnsWithTheTurnUpToItsLimit()
        {
            Assert.AreEqual(17.5f, DriveRules.SteerAngle(90f, 180f, 35f), 0.01f);
            Assert.AreEqual(-35f, DriveRules.SteerAngle(-900f, 180f, 35f), 0.01f);
        }

        /// <summary>A corridor along z with room to turn 20 degrees either way.</summary>
        private static bool Corridor(Vector3 position, float yaw)
        {
            float off = Mathf.Abs(Mathf.DeltaAngle(0f, yaw));
            return Mathf.Min(off, 180f - off) > 20f;
        }

        private sealed class Room : IVehicleRoom
        {
            private readonly Func<Vector3, float, bool> _blocked;

            public Room(Func<Vector3, float, bool> blocked) => _blocked = blocked;

            public int Blocked(Vector3 position, float yaw) => _blocked(position, yaw) ? 1 : 0;

            public bool Clear(Vector3 position, float yaw) => !_blocked(position, yaw);
        }

        private sealed class Cart
        {
            public DriveState State;
            public float Yaw;
            public Vector3 Position;

            private readonly IVehicleRoom _room;

            public Cart(Func<Vector3, float, bool> blocked = null) => _room = blocked != null ? new Room(blocked) : null;

            public void Drive(float keys, float seconds) => Run(new DriveInput { HasKeys = true, Yaw = keys }, seconds);

            public void Release(float seconds, bool brakes = false) => Run(new DriveInput { Brakes = brakes }, seconds);

            private void Run(DriveInput input, float seconds)
            {
                for (int i = Mathf.CeilToInt((seconds / Tick) - 0.01f); i > 0; i--)
                {
                    Yaw = DriveRules.Step(ref State, Yaw, Position, input, Spec, _room, Tick, out Vector3 nudge);
                    Position += VehicleStep.WithRoom(_room, Position, Yaw, (DriveRules.Velocity(State, Yaw) * Tick) + nudge);
                }
            }
        }
    }
}
