using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A body's state between the world and the moving grid it is on (Documents/plans/shuttle-grids.plan.md, Phase 1). Peers
    /// show a grid at different ticks, so everything sent about a body aboard is relative to the grid it names, and each peer
    /// puts it on the grid as that peer shows it. The step itself runs in world terms, on the hull where it is drawn.
    /// <see cref="ShuttleGrid.NoGrid"/> leaves everything as it is.
    /// </summary>
    public static class BodyGridFrame
    {
        /// <summary>
        /// Before a step: the body takes the grid under it, and its coast is kept against that. Floating beside a grid that
        /// turns, it drifts as it would in the world.
        /// </summary>
        public static void Follow(GridRider rider, ref BodyMoveState move, Vector3 position, float deltaTime)
        {
            float yaw = rider.Frame.Yaw;
            ShuttleGrid before = rider.Grid;
            Vector3 change = rider.Follow(position);
            if (!ReferenceEquals(before, rider.Grid))
            {
                // What it drives by is kept in its grid's terms.
                move.Drive.ReverseYaw += yaw - rider.Frame.Yaw;
                move.Drive.LinesUp = false;
            }

            if (move.Floating)
            {
                move.CoastVelocity += change;
                move.CoastVelocity += rider.Frame.DriftAcceleration(position, move.CoastVelocity) * deltaTime;
            }
        }

        /// <summary>
        /// Owner: floating or not on or beside a grid, whose deck it knows whole; null away from any, where only the server's
        /// map can tell open space from floor that hasn't arrived. Waiting for the server's word here would walk the body
        /// straight on past the edge of a turning deck for a round trip, and then correct it.
        /// </summary>
        public static bool? OwnerFloats(GridRider rider, Component body, Vector3 position, bool magbootsGrip) =>
            rider.Grid == null ? null : HumanoidSpaceSupport.GetSupportFor(body, position, magbootsGrip) != HumanoidSupportState.Supported;

        /// <summary>The grid moved the body: the step state kept in world terms moves with it.</summary>
        public static void Carry(ref BodyMoveState move, in GridShift shift)
        {
            move.Position = shift.Point(move.Position);
            move.Rotation = shift.Rotation(move.Rotation);
            move.Movement = shift.Direction(move.Movement);
            move.Inertia.Rate = shift.Direction(move.Inertia.Rate);
            move.CoastVelocity = shift.Direction(move.CoastVelocity);
            move.Wind = shift.Direction(move.Wind);
            move.Shove = shift.Direction(move.Shove);
            move.Brace = shift.Direction(move.Brace);
        }

        public static void ToGrid(ref BodyMoveReplicate input, GridRider rider)
        {
            input.Grid = rider.GridId;
            if (input.Grid != ShuttleGrid.NoGrid)
            {
                input.Intent = rider.Frame.DirectionToLocal(input.Intent);
                input.FacingYaw -= rider.Frame.Yaw;
            }
        }

        public static void ToWorld(ref BodyMoveReplicate input)
        {
            if (ShuttleGrid.TryGet(input.Grid, out ShuttleGrid grid))
            {
                input.Intent = grid.Shown.DirectionToWorld(input.Intent);
                input.FacingYaw += grid.Shown.Yaw;
            }

            input.Grid = ShuttleGrid.NoGrid;
        }

        public static void ToGrid(ref BodyMoveReconcile data, GridRider rider)
        {
            data.Grid = rider.GridId;
            if (data.Grid == ShuttleGrid.NoGrid)
            {
                return;
            }

            GridFrame frame = rider.Frame;
            data.Position = frame.PointToLocal(data.Position);
            data.Rotation = frame.RotationToLocal(data.Rotation);
            data.Movement = frame.DirectionToLocal(data.Movement);
            data.Inertia.Rate = frame.DirectionToLocal(data.Inertia.Rate);
            data.CoastVelocity = frame.DirectionToLocal(data.CoastVelocity);
            data.Wind = frame.DirectionToLocal(data.Wind);
            data.Shove = frame.DirectionToLocal(data.Shove);
        }

        /// <summary>Owner: takes the grid the server's step had the body on; false when that isn't here (yet).</summary>
        public static bool ToWorld(ref BodyMoveReconcile data, GridRider rider)
        {
            if (!rider.Adopt(data.Grid))
            {
                return false;
            }

            if (data.Grid != ShuttleGrid.NoGrid)
            {
                GridFrame frame = rider.Frame;
                data.Position = frame.PointToWorld(data.Position);
                data.Rotation = frame.RotationToWorld(data.Rotation);
                data.Movement = frame.DirectionToWorld(data.Movement);
                data.Inertia.Rate = frame.DirectionToWorld(data.Inertia.Rate);
                data.CoastVelocity = frame.DirectionToWorld(data.CoastVelocity);
                data.Wind = frame.DirectionToWorld(data.Wind);
                data.Shove = frame.DirectionToWorld(data.Shove);
                data.Grid = ShuttleGrid.NoGrid;
            }

            return true;
        }

        public static void ToGrid(ref BodyMotionSample sample, GridRider rider)
        {
            sample.Grid = rider.GridId;
            if (sample.Grid != ShuttleGrid.NoGrid)
            {
                GridFrame frame = rider.Frame;
                sample.RootPosition = frame.PointToLocal(sample.RootPosition);
                sample.RootRotation = frame.RotationToLocal(sample.RootRotation);
                sample.AimYaw = Mathf.DeltaAngle(frame.Yaw, sample.AimYaw);
                sample.Intent = MovementIntentCode.Turn(sample.Intent, -frame.Yaw);
            }
        }

        /// <summary>False, with the sample as it was, when its grid isn't here (yet).</summary>
        public static bool ToWorld(ref BodyMotionSample sample)
        {
            if (sample.Grid == ShuttleGrid.NoGrid)
            {
                return true;
            }

            if (!ShuttleGrid.TryGet(sample.Grid, out ShuttleGrid grid))
            {
                return false;
            }

            GridFrame frame = grid.Shown;
            sample.RootPosition = frame.PointToWorld(sample.RootPosition);
            sample.RootRotation = frame.RotationToWorld(sample.RootRotation);
            sample.AimYaw = Mathf.DeltaAngle(0f, sample.AimYaw + frame.Yaw);
            sample.Intent = MovementIntentCode.Turn(sample.Intent, frame.Yaw);
            sample.Grid = ShuttleGrid.NoGrid;
            return true;
        }

        public static void ToGrid(ref RagdollPoseSnapshot pose, GridRider rider)
        {
            pose.Grid = rider.GridId;
            if (pose.Grid != ShuttleGrid.NoGrid)
            {
                pose.RootPosition = rider.Frame.PointToLocal(pose.RootPosition);
                pose.RootRotation = rider.Frame.RotationToLocal(pose.RootRotation);
            }
        }

        /// <summary>False, with the pose as it was, when its grid isn't here (yet).</summary>
        public static bool ToWorld(ref RagdollPoseSnapshot pose)
        {
            if (pose.Grid == ShuttleGrid.NoGrid)
            {
                return true;
            }

            if (!ShuttleGrid.TryGet(pose.Grid, out ShuttleGrid grid))
            {
                return false;
            }

            pose.RootPosition = grid.Shown.PointToWorld(pose.RootPosition);
            pose.RootRotation = grid.Shown.RotationToWorld(pose.RootRotation);
            pose.Grid = ShuttleGrid.NoGrid;
            return true;
        }
    }
}
