using System;
using FishNet.Object.Prediction;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>What one tick's <see cref="BodyMoveReplicate"/> asks of the step.</summary>
    [Flags]
    public enum BodyMoveFlags : byte
    {
        None = 0,

        /// <summary>The body walks this tick: gravity, then <see cref="BodyMoveStep"/> with the controller.</summary>
        Walks = 1 << 0,

        /// <summary>The run toggle is on; the step still asks the body's state whether it may run.</summary>
        Run = 1 << 1,

        /// <summary>The body faces its aim (an aimed gun or a throw), so it strafes at the combat speeds.</summary>
        FacesAim = 1 << 2,

        /// <summary>The body faces what it swings at, so it strafes, at the everyday speeds.</summary>
        FacesSwing = 1 << 3,

        /// <summary>The owner has no floor colliders under it yet (its map is still arriving): it walks without gravity.</summary>
        NoGravity = 1 << 4,

        /// <summary>The body can't move (it lies ragdolled): the movement stops dead.</summary>
        Halt = 1 << 5,

        /// <summary>The run key is held: a ridden vehicle brakes (<see cref="VehicleStep"/>).</summary>
        Brake = 1 << 6,
    }

    /// <summary>
    /// One tick of an owner's movement input, replicated with FishNet's prediction v2 (body network state Phase 4, P4.2). The
    /// owner and the server both step the body with it, and the server's result wins (<see cref="BodyMoveReconcile"/>).
    /// </summary>
    public struct BodyMoveReplicate : IReplicateData
    {
        /// <summary>The oldest <see cref="SeenTick"/> the server believes, in ticks back: half a second.</summary>
        public const uint MaxTicksBack = 16;

        /// <summary>Where the body means to go, planar world, in gait units (walk 0.3, run 1.0).</summary>
        public Vector3 Intent;

        public BodyMoveFlags Flags;
        public BodyFacing Facing;

        /// <summary>The yaw an aim, a throw, a held facing or a look turns to, degrees.</summary>
        public float FacingYaw;

        /// <summary>The owner's <c>TimeManager.Tick</c> when it made this input: its motion sample of the same tick has it too.</summary>
        public uint MotionTick;

        /// <summary>
        /// The latest server tick the owner had heard when it made this input: the world it ran into was the server's at that
        /// tick. Its step, its replays and the server's step hold opening doors shut as they were then (<see cref="BodyStepHolds"/>).
        /// </summary>
        public uint SeenTick;

        /// <summary>The moving grid <see cref="Intent"/> and <see cref="FacingYaw"/> are relative to (<see cref="BodyGridFrame"/>); 0 is the world.</summary>
        public ushort Grid;

        private uint _tick;

        public readonly bool Has(BodyMoveFlags flag) => (Flags & flag) != 0;

        /// <summary>
        /// Server: a <see cref="SeenTick"/> it believes at <paramref name="tick"/>. An owner can only have seen the past: a later
        /// claim would let it through leaves still shut here. An old one would let it stand still on a running belt or put off
        /// its hunger's slowdown, so it counts for at most <see cref="MaxTicksBack"/>.
        /// </summary>
        public static uint BoundSeenTick(uint claimed, uint tick) =>
            Math.Min(tick > MaxTicksBack ? Math.Max(claimed, tick - MaxTicksBack) : claimed, tick);

        public void Dispose()
        {
        }

        public uint GetTick() => _tick;

        public void SetTick(uint value) => _tick = value;

        /// <summary>Server: the input made safe to step (finite, at most a run, a known facing); false drops it.</summary>
        public bool Sanitize()
        {
            if (!RpcInput.IsFinite(Intent) || !RpcInput.IsFinite(FacingYaw))
            {
                return false;
            }

            Intent = Vector3.ClampMagnitude(new Vector3(Intent.x, 0f, Intent.z), 1f);
            if (Facing > BodyFacing.Look)
            {
                Facing = BodyFacing.Keep;
            }

            return true;
        }
    }

    /// <summary>What the server's step left at a tick, everything the owner's replay from there needs (<see cref="BodyMoveState"/>).</summary>
    public struct BodyMoveReconcile : IReconcileData
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Movement;
        public MovementInertia.State Inertia;
        public float ThrowTurnRate;
        public float LookTurnRate;
        public float MovedShare;

        /// <summary>A fixed seat's spin (<see cref="BodyMoveState.SeatSpin"/>), so a replay coasts on as the server's step did.</summary>
        public float SeatSpin;

        /// <summary>A ridden vehicle's driving (<see cref="BodyMoveState.Drive"/>).</summary>
        public DriveState Drive;

        /// <summary>How long the body still stands where a climb put it (<see cref="BodyMoveState.Hold"/>).</summary>
        public float Hold;

        /// <summary>The float and the outside pushes at the tick (P4.4): the owner never decides floating itself.</summary>
        public bool Floating;

        public Vector3 CoastVelocity;
        public Vector3 Wind;
        public Vector3 Shove;

        /// <summary>The server's stamina at the tick, so the owner's replay drains and reads it as the server did (P4.3).</summary>
        public PredictedExertion Exertion;

        /// <summary>The server's teleport count (<see cref="BodyMover"/>): a new one makes the owner snap, not ease (P4.6).</summary>
        public byte Teleports;

        /// <summary>
        /// The body lies ragdolled on the server at the tick. The owner shows its collapse only at its render tick (Decision 27),
        /// so until then it stands where the first such reconcile put it, not sliding along under the falling hips (P5.2).
        /// </summary>
        public bool Down;

        /// <summary>The moving grid the pose and the vectors are relative to (<see cref="BodyGridFrame"/>); 0 is the world.</summary>
        public ushort Grid;
        private uint _tick;

        /// <summary>
        /// The step state a reconcile carries, taken from <paramref name="move"/>. The caller adds the root's pose, the
        /// stamina, the teleport count and <see cref="Down"/>.
        /// </summary>
        public static BodyMoveReconcile FromMove(in BodyMoveState move) => new()
        {
            Movement = move.Movement,
            Inertia = move.Inertia,
            ThrowTurnRate = move.ThrowTurnRate,
            LookTurnRate = move.LookTurnRate,
            MovedShare = move.MovedShare,
            SeatSpin = move.SeatSpin,
            Drive = move.Drive,
            Hold = move.Hold,
            Floating = move.Floating,
            CoastVelocity = move.CoastVelocity,
            Wind = move.Wind,
            Shove = move.Shove,
        };

        /// <summary>Puts the carried step state back into <paramref name="move"/>, where the owner's replay starts.</summary>
        public readonly void RestoreMove(ref BodyMoveState move)
        {
            move.Movement = Movement;
            move.Inertia = Inertia;
            move.ThrowTurnRate = ThrowTurnRate;
            move.LookTurnRate = LookTurnRate;
            move.MovedShare = MovedShare;
            move.SeatSpin = SeatSpin;
            move.Drive = Drive;
            move.Hold = Hold;
            move.Floating = Floating;
            move.CoastVelocity = CoastVelocity;
            move.Wind = Wind;
            move.Shove = Shove;
        }

        public void Dispose()
        {
        }

        public uint GetTick() => _tick;

        public void SetTick(uint value) => _tick = value;
    }
}
