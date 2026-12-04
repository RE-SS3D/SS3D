using System;
using System.Collections.Generic;
using FishNet.Managing.Timing;
using FishNet.Object.Prediction;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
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

    /// <summary>
    /// The sprint in the movement step (P4.3): the server's step drains the pool, the owner predicts the drain, and the
    /// reconcile carries the server's stamina back. Bodies without a <see cref="StaminaController"/> skip it.
    /// </summary>
    public static class BodyExertion
    {
        /// <summary>
        /// How hard a step sprinted: the gait toward <paramref name="intent"/> scaled by the share of it the body really moved,
        /// so walking, standing and running into a wall don't drain (<see cref="SprintExertion.DrainFraction"/>).
        /// </summary>
        public static float DrainFraction(Vector3 intent, bool running, float movedShare, float walkGait, float runGait) =>
            intent.sqrMagnitude > 1e-8f ? SprintExertion.DrainFraction((running ? runGait : walkGait) * movedShare, walkGait, runGait) : 0f;

        public static void Step(StaminaController stamina, float drainFraction, float deltaTime)
        {
            if (stamina != null)
            {
                stamina.StepSprint(drainFraction, deltaTime);
            }
        }

        public static PredictedExertion Save(StaminaController stamina) => stamina != null ? stamina.ExertionForReconcile() : default;

        public static void Load(StaminaController stamina, PredictedExertion exertion)
        {
            if (stamina != null)
            {
                stamina.ReconcileExertion(exertion);
            }
        }
    }

    /// <summary>
    /// Server: when it takes what an owner reports at a get-up. The owner simulates the ragdoll until Phase 5, so only it knows
    /// how fast the body drifted (<see cref="BodyMoveFlags.Drift"/>) and where its get-up left the root
    /// (<see cref="BodyMoveFlags.GetUp"/>): the server starts its own get-up from its copy of the pose, which the owner's
    /// ragdoll has moved on from by the time the owner hears of it (0.2 m in <c>mppm:ragdoll-observer</c>). The server takes
    /// either while the body lies ragdolled or gets up, or for <see cref="GraceSeconds"/> after, and the root once a window,
    /// at most <see cref="MaxRootMetres"/> from its own. No other root the owner reports is taken: since P4.5 the server's
    /// step alone moves an owned body. Pure, so EditMode tests it (<c>BodyMoveNetTests</c>).
    /// </summary>
    public sealed class GetUpWindow
    {
        /// <summary>How long after the ragdoll and its get-up the server still takes a drift: the owner hears of the get-up late.</summary>
        public const float GraceSeconds = 1.5f;

        /// <summary>The furthest an owner's get-up root may be from the server's (metres).</summary>
        public const float MaxRootMetres = 1.5f;

        private float _until = float.NegativeInfinity;
        private bool _rootTaken;

        /// <summary>The body lies ragdolled or is getting up now (<paramref name="now"/>, seconds).</summary>
        public void Open(float now)
        {
            if (!IsOpen(now))
            {
                _rootTaken = false;
            }

            _until = Mathf.Max(_until, now + GraceSeconds);
        }

        public void Reset()
        {
            _until = float.NegativeInfinity;
            _rootTaken = false;
        }

        /// <summary>Whether the body lay ragdolled, or got up, within <see cref="GraceSeconds"/>.</summary>
        public bool IsOpen(float now) => now < _until;

        /// <summary>Whether the server takes the owner's get-up root <paramref name="reported"/> over its own <paramref name="server"/>.</summary>
        public bool TakeRoot(Vector3 reported, Vector3 server, float now)
        {
            if (_rootTaken || !IsOpen(now) || (reported - server).magnitude > MaxRootMetres)
            {
                return false;
            }

            _rootTaken = true;
            return true;
        }
    }

    /// <summary>
    /// Server: the Downed fall's root motion for a body an owner steps (P4.5, Decision 23). The server's animator plays the
    /// fall, each frame's travel adds up here, and the body's next step moves its controller by it, so walls stop it and the
    /// reconcile brings the owner the result.
    /// </summary>
    public sealed class ServerRootMotion
    {
        private Vector3 _pending;

        public void Add(Vector3 delta) => _pending += delta;

        /// <summary>The travel since the last step, cleared.</summary>
        public Vector3 Take()
        {
            Vector3 taken = _pending;
            _pending = Vector3.zero;
            return taken;
        }
    }

    /// <summary>
    /// Soft contact between walking bodies (Decision 21): their controllers ignore each other, and overlapping bodies drift
    /// apart at up to <see cref="Speed"/>, scaled by the overlap. Each peer pushes with the others where it sees them, so a
    /// stale copy costs a small correction, not a pop through. Pure, so EditMode tests it (<c>BodySoftContactTests</c>).
    /// </summary>
    public static class BodySoftContact
    {
        /// <summary>The drift apart at full overlap, m/s: above the run speed, so running into someone stops short of them.</summary>
        public const float Speed = 4.5f;

        /// <summary>Every spawned living body.</summary>
        public static readonly List<HumanoidLivingController> Bodies = new();

        /// <summary>The layers a walking controller never collides with: other bodies' capsules and bones (Characters, BodyParts).</summary>
        public static int ExcludedLayers => LayerMask.GetMask("Characters", "BodyParts");

        /// <summary>
        /// The push on a body at <paramref name="self"/> away from one at <paramref name="other"/>, m/s, for capsules that touch
        /// at <paramref name="contact"/> metres apart. Two on one spot split by <paramref name="selfFirst"/>.
        /// </summary>
        public static Vector3 Push(Vector3 self, Vector3 other, float contact, bool selfFirst)
        {
            Vector3 away = self - other;
            away.y = 0f;
            float distance = away.magnitude;
            if (distance >= contact || contact <= 0f)
            {
                return Vector3.zero;
            }

            Vector3 direction = distance > 0.001f ? away / distance : (selfFirst ? Vector3.right : Vector3.left);
            return direction * (Speed * (contact - distance) / contact);
        }

        /// <summary>The push on <paramref name="self"/> at <paramref name="position"/>, m/s, away from every other standing body it overlaps.</summary>
        public static Vector3 PushOn(HumanoidLivingController self, Vector3 position, float contact)
        {
            Vector3 push = Vector3.zero;
            foreach (HumanoidLivingController other in Bodies)
            {
                if (other != self && other != null && other.StandsForContact)
                {
                    push += Push(position, other.transform.position, contact, self.ObjectId < other.ObjectId);
                }
            }

            return Vector3.ClampMagnitude(push, Speed);
        }
    }

    /// <summary>
    /// Server: an owner's inputs as the step uses them. One that is late (or unusable) is stood in for by the last, without
    /// its drift and get-up, so a lost packet costs a small correction rather than a stop.
    /// </summary>
    public sealed class ServerMoveInputs
    {
        private BodyMoveReplicate _last;

        /// <summary>Whether any input came from the owner yet.</summary>
        public bool HasInput { get; private set; }

        public void Reset()
        {
            _last = default;
            HasInput = false;
        }

        /// <summary>The input to step: <paramref name="input"/> made safe when the owner sent it, else the last one again.</summary>
        public BodyMoveReplicate Take(BodyMoveReplicate input, bool created)
        {
            if (created && input.Sanitize())
            {
                _last = input;
                HasInput = true;
                return input;
            }

            input = _last;
            input.Flags &= ~(BodyMoveFlags.Drift | BodyMoveFlags.GetUp);
            input.MotionTick = ++_last.MotionTick;
            return input;
        }
    }

    /// <summary>The body's gravity in a step: a snap onto the floor collider under it, or a drop back to the deck.</summary>
    public static class BodyGround
    {
        /// <summary>
        /// True when a non-trigger collider sits under the capsule (tile meshes mirrored even if
        /// <see cref="HumanoidSpaceSupport"/> is still Unknown).
        /// </summary>
        public static bool HasFloorUnder(CharacterController controller, Vector3 root)
        {
            if (controller == null)
            {
                return false;
            }

            float probe = (controller.height * 0.5f) + controller.skinWidth + 0.2f;
            Vector3 origin = root + Vector3.up * 0.05f;
            return Physics.Raycast(origin, Vector3.down, probe, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Gravity only snaps onto a floor collider. Tile support ignores height, so a body that fell below the deck (plenum
        /// known, floor collider not mirrored yet) would otherwise read as Supported and fall forever. Invincible walkers also
        /// cross open space this way.
        /// </summary>
        public static void Step(CharacterController controller, Transform root, float deltaTime)
        {
            if (HasFloorUnder(controller, root.position))
            {
                // A snap, not a fall: the controller stops on the floor, so the distance needs no scaling by the tick.
                controller.Move(Physics.gravity);
                return;
            }

            // Stranded above the deck (e.g. recovered from a ragdoll over the station): fall back down.
            float drop = HumanoidSpaceSupport.GetDropToDeck(root.position, -Physics.gravity.y * deltaTime);
            if (drop > 0f)
            {
                controller.Move(Vector3.down * drop);
            }
        }
    }

    /// <summary>
    /// Server, for a body its owner steps: the motion sample watchers get. The root is where the server's step left it; the
    /// aim, gait and intent are what the owner sent for the tick it made that input on, so both show at one tick
    /// (<see cref="BodyMoveReplicate.MotionTick"/>), mapped onto the server's ticks like the owner's motion.
    /// </summary>
    public static class ServerStepMotion
    {
        public static bool TryCapture(HumanoidLivingController living, OwnerTickOffset offset, BodyMotionBuffer ownerMotion,
            HumanoidBodyStateMachine body, uint serverTick, out BodyMotionSample sample)
        {
            sample = default;
            if (living == null || !living.TakeServerStep(out uint ownerTick))
            {
                return false;
            }

            offset.TryMap(ownerTick, serverTick, out uint tick);
            if (!ownerMotion.Sample(tick, out sample))
            {
                sample = body.MotionNow(tick);
            }

            sample.Tick = tick;
            sample.RootPosition = living.transform.position;
            sample.RootRotation = living.transform.rotation;
            return true;
        }

        /// <summary>
        /// Shows the body's root at the render tick: written on a watcher; on the server drawn over the stepped root, which the
        /// next step starts from again (<see cref="HumanoidLivingController.DrawServerRoot"/>).
        /// </summary>
        public static void ShowRoot(Component body, bool server, Vector3 position, Quaternion rotation)
        {
            if (!server)
            {
                body.transform.SetPositionAndRotation(position, rotation);
            }
            else if (body.TryGetComponent(out HumanoidLivingController living))
            {
                living.DrawServerRoot(position, rotation);
            }
        }
    }

    /// <summary>
    /// A component's pre-tick, tick and post-tick handlers on the one <see cref="TimeManager"/> it subscribed them to. Off
    /// always leaves that source, even once the component's own <c>TimeManager</c> is gone: a handler left on a destroyed
    /// component throws inside FishNet's tick, which skips every later tick handler.
    /// </summary>
    public sealed class TickHandlers
    {
        private readonly Action _preTick;
        private readonly Action _tick;
        private readonly Action _postTick;
        private TimeManager _source;

        public TickHandlers(Action preTick, Action tick, Action postTick)
        {
            _preTick = preTick;
            _tick = tick;
            _postTick = postTick;
        }

        /// <summary>Moves the handlers to <paramref name="source"/>, or off with null. True when subscribed.</summary>
        public bool Set(TimeManager source)
        {
            if (_source != null)
            {
                _source.OnPreTick -= _preTick;
                _source.OnTick -= _tick;
                _source.OnPostTick -= _postTick;
            }

            _source = source;
            if (_source == null)
            {
                return false;
            }

            _source.OnPreTick += _preTick;
            _source.OnTick += _tick;
            _source.OnPostTick += _postTick;
            return true;
        }
    }
}
