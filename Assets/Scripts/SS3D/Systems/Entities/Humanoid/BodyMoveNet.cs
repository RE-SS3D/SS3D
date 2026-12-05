using System;
using FishNet.Object.Prediction;
using SS3D.Core;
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

        /// <summary>The body faces its aim (a combat stance or a throw), so it strafes at the combat speeds.</summary>
        FacesAim = 1 << 2,

        /// <summary>
        /// A ragdoll's get-up or lie-down blend just gave the root back to the step: <see cref="BodyMoveReplicate.GetUpRoot"/>
        /// is where the owner's left it (<see cref="GetUpWindow"/>).
        /// </summary>
        GetUp = 1 << 3,

        /// <summary>The owner has no floor colliders under it yet (its map is still arriving): it walks without gravity.</summary>
        NoGravity = 1 << 4,

        /// <summary>The body can't move (it lies ragdolled): the movement stops dead.</summary>
        Halt = 1 << 5,

        /// <summary>The body just got up from a ragdoll that drifted: <see cref="BodyMoveReplicate.Drift"/> joins its coast.</summary>
        Drift = 1 << 6,
    }

    /// <summary>
    /// One tick of an owner's movement input, replicated with FishNet's prediction v2 (body network state Phase 4, P4.2). The
    /// owner and the server both step the body with it, and the server's result wins (<see cref="BodyMoveReconcile"/>).
    /// </summary>
    public struct BodyMoveReplicate : IReplicateData
    {
        /// <summary>Where the body means to go, planar world, in gait units (walk 0.3, run 1.0).</summary>
        public Vector3 Intent;

        public BodyMoveFlags Flags;
        public BodyFacing Facing;

        /// <summary>The yaw an aim, a throw or a held facing turns to, degrees.</summary>
        public float FacingYaw;

        /// <summary>
        /// With <see cref="BodyMoveFlags.Drift"/>: the ragdoll's velocity at the get-up, m/s, so a body standing up over open
        /// space keeps drifting (M15 R2). The owner simulates the ragdoll until Phase 5; the server takes it only while it
        /// knows the body lay ragdolled (<see cref="GetUpWindow"/>), capped at run speed.
        /// </summary>
        public Vector3 Drift;

        /// <summary>With <see cref="BodyMoveFlags.GetUp"/>: the root and its yaw (degrees) where the owner's get-up left them.</summary>
        public Vector3 GetUpRoot;

        public float GetUpYaw;

        /// <summary>The owner's <c>TimeManager.Tick</c> when it made this input: its motion sample of the same tick has it too.</summary>
        public uint MotionTick;

        private uint _tick;

        public readonly bool Has(BodyMoveFlags flag) => (Flags & flag) != 0;

        public void Dispose()
        {
        }

        public uint GetTick() => _tick;

        public void SetTick(uint value) => _tick = value;

        /// <summary>Server: the input made safe to step (finite, at most a run, a known facing); false drops it.</summary>
        public bool Sanitize()
        {
            if (!RpcInput.IsFinite(Intent) || !RpcInput.IsFinite(FacingYaw) || !RpcInput.IsFinite(Drift)
                || !RpcInput.IsFinite(GetUpRoot) || !RpcInput.IsFinite(GetUpYaw))
            {
                return false;
            }

            Intent = Vector3.ClampMagnitude(new Vector3(Intent.x, 0f, Intent.z), 1f);
            if (Facing > BodyFacing.Held)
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
        public float MovedShare;

        /// <summary>The float and the outside pushes at the tick (P4.4): the owner never decides floating itself.</summary>
        public bool Floating;

        public Vector3 CoastVelocity;
        public Vector3 Wind;
        public Vector3 Shove;

        /// <summary>The server's stamina at the tick, so the owner's replay drains and reads it as the server did (P4.3).</summary>
        public PredictedExertion Exertion;

        /// <summary>The server's teleport count (<see cref="BodyMover"/>): a new one makes the owner snap, not ease (P4.6).</summary>
        public byte Teleports;
        private uint _tick;

        public void Dispose()
        {
        }

        public uint GetTick() => _tick;

        public void SetTick(uint value) => _tick = value;
    }
}
