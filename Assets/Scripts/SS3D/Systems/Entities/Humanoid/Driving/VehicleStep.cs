using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>
    /// The driving part of a body's movement step (cleaning.md §4a): the rider's root is the vehicle's centre, so its own
    /// controller, made as wide as the vehicle for the move, is what walls stop. Owner, server and replays all run it, and what
    /// it carries (<see cref="BodyMoveState.Drive"/>) comes back in the reconcile.
    /// </summary>
    internal static class VehicleStep
    {
        /// <summary>A walking body's half of the distance bodies are kept at, metres (its controller's radius).</summary>
        private const float BodyRadius = 0.25f;

        /// <summary>How much further out than a walker <paramref name="body"/> reaches, metres: what it rides is wider than it is.</summary>
        public static float ExtraRadius(GameObject body) =>
            SeatRegistry.TryGetVehicle(body, out IVehicle vehicle) ? Mathf.Max(0f, vehicle.Profile.Radius - BodyRadius) : 0f;

        /// <summary>Steps <paramref name="body"/> and the <paramref name="vehicle"/> it rides.</summary>
        public static void Take(HumanoidLivingController body, IVehicle vehicle, CharacterController controller, in BodyMoveReplicate input, ref BodyMoveState move, float deltaTime)
        {
            Transform root = body.transform;
            float yaw = root.eulerAngles.y;
            move.Movement = Vector3.zero;
            move.Inertia = default;
            if (move.Floating)
            {
                Drift(vehicle, controller, ref move, yaw, deltaTime);
                Leave(root, ref move);
                return;
            }

            // It stands on its wheels: a draught or a push doesn't move it.
            move.Wind = Vector3.zero;
            move.Shove = Vector3.zero;

            DriveInput drive = InputOf(input);
            if (drive.HasKeys && !vehicle.MayDrive)
            {
                vehicle.ServerWarnNoKey();
                drive.HasKeys = false;
            }

            VehicleProfile profile = vehicle.Profile;
            DriveSpec spec = Slowed(profile.Drive, body.WadeSpeedFactor);
            float turned = DriveRules.Step(ref move.Drive, yaw, root.position, drive, spec, vehicle.Room, deltaTime, out Vector3 nudge);
            Vector3 from = root.position;
            root.rotation = Quaternion.Euler(0f, turned, 0f);
            Vector3 velocity = StopAtOthers(body, vehicle, root.position, turned, DriveRules.Velocity(move.Drive, turned) + (nudge / deltaTime));
            Vector3 motion = WithRoom(vehicle.Room, root.position, turned, velocity * deltaTime);
            bool falls = body.IsServerInitialized || !input.Has(BodyMoveFlags.NoGravity);
            DriveRules.Settle(ref move.Drive, Slide(controller, profile.Radius, motion, falls, deltaTime), turned, deltaTime);
            if (nudge != Vector3.zero && !DriveRules.MayStand(vehicle.Room, from, yaw, root.position, turned))
            {
                // It turned where the nudge would have taken it, but didn't get there.
                root.rotation = Quaternion.Euler(0f, yaw, 0f);
            }

            Leave(root, ref move);
        }

        /// <summary><paramref name="spec"/> in liquid that leaves a body <paramref name="share"/> of its speed: a vehicle keeps as much of its own.</summary>
        internal static DriveSpec Slowed(DriveSpec spec, float share)
        {
            spec.Speed *= share;
            return spec;
        }

        /// <summary>The controls of one step's input: the move keys, camera-relative as for a walk, and the run key.</summary>
        internal static DriveInput InputOf(in BodyMoveReplicate input)
        {
            Vector3 keys = new(input.Intent.x, 0f, input.Intent.z);
            bool hasKeys = input.Has(BodyMoveFlags.Walks) && keys.sqrMagnitude > 0.01f;
            return new DriveInput
            {
                HasKeys = hasKeys,
                Yaw = hasKeys ? Quaternion.LookRotation(keys, Vector3.up).eulerAngles.y : 0f,
                Brakes = input.Has(BodyMoveFlags.Brake),
            };
        }

        /// <summary>
        /// The part of <paramref name="motion"/> the rider and the front corners have room for: all of it, else what goes along
        /// one of the walls, which run along the axes, else none.
        /// </summary>
        internal static Vector3 WithRoom(IVehicleRoom room, Vector3 from, float yaw, Vector3 motion)
        {
            if (motion.sqrMagnitude < 1e-10f || DriveRules.MayStand(room, from, yaw, from + motion, yaw))
            {
                return motion;
            }

            Vector3 alongX = new(motion.x, 0f, 0f);
            Vector3 alongZ = new(0f, 0f, motion.z);
            bool xFirst = Mathf.Abs(motion.x) >= Mathf.Abs(motion.z);
            Vector3 first = xFirst ? alongX : alongZ;
            Vector3 second = xFirst ? alongZ : alongX;
            return DriveRules.MayStand(room, from, yaw, from + first, yaw) ? first
                : DriveRules.MayStand(room, from, yaw, from + second, yaw) ? second : Vector3.zero;
        }

        /// <summary>
        /// Without gravity nobody drives: it goes on at the speed it left the floor with, its rider on it, as far as both have
        /// room.
        /// </summary>
        private static void Drift(IVehicle vehicle, CharacterController controller, ref BodyMoveState move, float yaw, float deltaTime)
        {
            if (move.Drive.Speed != 0f)
            {
                move.CoastVelocity = DriveRules.Velocity(move.Drive, yaw);
            }

            move.Drive = default;
            Vector3 motion = move.CoastVelocity * deltaTime;
            Vector3 room = WithRoom(vehicle.Room, controller.transform.position, yaw, motion);
            move.CoastVelocity = ZeroGravityRules.CoastAfterBlock(move.CoastVelocity, motion, Slide(controller, vehicle.Profile.Radius, room, false, deltaTime));
        }

        /// <summary><paramref name="velocity"/> held back by whoever stands in the way of the vehicle or of its rider.</summary>
        private static Vector3 StopAtOthers(HumanoidLivingController body, IVehicle vehicle, Vector3 position, float yaw, Vector3 velocity)
        {
            if (velocity == Vector3.zero)
            {
                return velocity;
            }

            VehicleProfile profile = vehicle.Profile;
            Vector3 rider = position + (Quaternion.Euler(0f, yaw, 0f) * vehicle.RiderOffset);
            foreach (HumanoidLivingController other in BodySoftContact.Bodies)
            {
                if (other == body || other == null || !other.StandsForContact)
                {
                    continue;
                }

                Vector3 at = other.transform.position;
                if (SeatRegistry.TryGetVehicle(other.gameObject, out IVehicle ridden))
                {
                    velocity = DriveRules.StopAt(velocity, position, at, profile.Radius + ridden.Profile.Radius);
                    velocity = DriveRules.StopAt(velocity, rider, at, BodyRadius + ridden.Profile.Radius);
                    at += other.transform.rotation * ridden.RiderOffset;
                }

                velocity = DriveRules.StopAt(velocity, position, at, profile.StopDistance);
                velocity = DriveRules.StopAt(velocity, rider, at, 2f * BodyRadius);
            }

            IReadOnlyList<ICreatureHealth> creatures = SceneRegistry<ICreatureHealth>.All;
            for (int i = 0; i < creatures.Count; i++)
            {
                if (BodySoftContact.IsSolid(creatures[i]))
                {
                    velocity = DriveRules.StopAt(velocity, position, creatures[i].Root.position, profile.Radius + BodySoftContact.CreatureRadius);
                }
            }

            return velocity;
        }

        /// <summary>
        /// One controller move at the vehicle's width, and how far it got. It comes down first when it <paramref name="falls"/>,
        /// or a vent it climbed would leave its rider in the air behind it.
        /// </summary>
        private static Vector3 Slide(CharacterController controller, float radius, Vector3 motion, bool falls, float deltaTime)
        {
            if (controller == null || motion == Vector3.zero)
            {
                return Vector3.zero;
            }

            float bodyRadius = controller.radius;
            controller.radius = radius;
            try
            {
                if (falls)
                {
                    using (CharacterControllerOwnership.On(controller))
                    {
                        BodyGround.Step(controller, controller.transform, deltaTime);
                    }
                }

                return BodyMover.Slide(controller, motion);
            }
            finally
            {
                controller.radius = bodyRadius;
            }
        }

        private static void Leave(Transform root, ref BodyMoveState move)
        {
            move.Position = root.position;
            move.Rotation = root.rotation;
        }
    }
}
