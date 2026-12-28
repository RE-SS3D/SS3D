using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Tests.EditMode.Vehicles
{
    /// <summary>The driving part of the body's step: its controls, what it carries over the network and the room it keeps.</summary>
    public sealed class VehicleStepTests
    {
        [Test]
        public void DeepLiquid_SlowsItAsItSlowsAWalker()
        {
            DriveSpec spec = new() { Speed = 3f, TurnRate = 180f, Brake = 15f };

            DriveSpec slowed = VehicleStep.Slowed(spec, 0.75f);

            Assert.AreEqual(2.25f, slowed.Speed, 0.001f);
            Assert.AreEqual((spec.TurnRate, spec.Brake), (slowed.TurnRate, slowed.Brake), "It turns and stops as before");
            Assert.AreEqual(spec.Speed, VehicleStep.Slowed(spec, 1f).Speed);
        }

        [Test]
        public void TheKeysSteerOnlyWhileTheBodyMayMove()
        {
            BodyMoveReplicate input = new() { Intent = new Vector3(1f, 0f, 0f), Flags = BodyMoveFlags.Walks };
            DriveInput drive = VehicleStep.InputOf(input);
            Assert.IsTrue(drive.HasKeys);
            Assert.AreEqual(90f, drive.Yaw, 0.01f);
            Assert.IsFalse(drive.Brakes);

            input.Flags = BodyMoveFlags.None;
            Assert.IsFalse(VehicleStep.InputOf(input).HasKeys);
        }

        [Test]
        public void TheHeldRunKeyBrakesAndTheRunToggleDoesNot()
        {
            Assert.IsTrue(VehicleStep.InputOf(new BodyMoveReplicate { Flags = BodyMoveFlags.Walks | BodyMoveFlags.Brake }).Brakes);
            Assert.IsFalse(VehicleStep.InputOf(new BodyMoveReplicate { Flags = BodyMoveFlags.Walks | BodyMoveFlags.Run }).Brakes);
        }

        [Test]
        public void AReconcileCarriesTheDrivingToTheReplay()
        {
            BodyMoveState server = new() { Drive = new DriveState { Speed = -1.2f, Reversing = true, ReverseYaw = 200f, LinesUp = true, Axis = 90f } };
            BodyMoveState owner = new() { Drive = new DriveState { Speed = 3f } };
            BodyMoveReconcile.FromMove(server).RestoreMove(ref owner);
            Assert.AreEqual(-1.2f, owner.Drive.Speed);
            Assert.IsTrue(owner.Drive.Reversing);
            Assert.AreEqual(200f, owner.Drive.ReverseYaw);
            Assert.IsTrue(owner.Drive.LinesUp);
            Assert.AreEqual(90f, owner.Drive.Axis);
        }

        [Test]
        public void ACollapseStopsTheDriving()
        {
            BodyMoveState state = new() { Drive = new DriveState { Speed = 3f } };
            BodyMoveStep.Stop(ref state);
            Assert.AreEqual(0f, state.Drive.Speed);
        }

        [Test]
        public void ACornerAtAWallSlidesAlongIt()
        {
            // A wall past x = 1: only the way along it is left of a slanted move.
            Vector3 left = VehicleStep.WithRoom(new WallAt(1f), new Vector3(0.95f, 0f, 0f), 45f, new Vector3(0.1f, 0f, 0.1f));
            Assert.AreEqual(new Vector3(0f, 0f, 0.1f), left);
            Assert.AreEqual(Vector3.zero, VehicleStep.WithRoom(new WallAt(1f), new Vector3(0.95f, 0f, 0f), 90f, new Vector3(0.1f, 0f, 0f)));
        }

        [Test]
        public void AboardATurnedShuttle_ItSlidesAlongTheHullsWall()
        {
            GridFrame hull = new(new Vector3(40f, 0f, 25f), 30f);
            Vector3 left = VehicleStep.WithRoom(new WallAt(1f, hull), hull, hull.PointToWorld(new Vector3(0.95f, 0f, 0f)), 75f,
                hull.DirectionToWorld(new Vector3(0.1f, 0f, 0.1f)));
            Assert.Less(Vector3.Distance(hull.DirectionToWorld(new Vector3(0f, 0f, 0.1f)), left), 0.0001f);
        }

        [Test]
        public void AboardATurnedShuttle_TheRoomIsAskedInTheWorldsTerms()
        {
            GridFrame hull = new(new Vector3(40f, 0f, 25f), 30f);
            IVehicleRoom room = GridRoom.On(new WallAt(1f, hull), hull);
            Assert.AreEqual((0, 1), (room.Blocked(new Vector3(0.9f, 0f, 3f), 0f), room.Blocked(new Vector3(1.1f, 0f, 3f), 0f)));
            IVehicleRoom station = new WallAt(1f);
            Assert.AreSame(station, GridRoom.On(station, default), "On the station nothing is put between");
        }

        [Test]
        public void AFreeMoveIsLeftWhole()
        {
            Vector3 motion = new(0.02f, 0f, 0.1f);
            Assert.AreEqual(motion, VehicleStep.WithRoom(new WallAt(1f), Vector3.zero, 0f, motion));
        }

        private sealed class WallAt : IVehicleRoom
        {
            private readonly float _x;

            private readonly GridFrame _frame;

            public WallAt(float x, GridFrame frame = default)
            {
                _x = x;
                _frame = frame;
            }

            public int Blocked(Vector3 position, float yaw) => _frame.PointToLocal(position).x > _x ? 1 : 0;

            public bool Clear(Vector3 position, float yaw) => Blocked(position, yaw) == 0;
        }
    }
}
