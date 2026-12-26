using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>The seated part of a body's movement step (<see cref="HumanoidLivingController"/>): a seat's spin.</summary>
    internal static class SeatedStep
    {
        /// <summary>The walk's speed scale: a rolling seat rolls at <see cref="SeatRules.RollSpeedFactor"/> of it.</summary>
        public static float SpeedFactor(GameObject body) => SeatRegistry.IsRolling(body) ? SeatRules.RollSpeedFactor : 1f;

        /// <summary>How fast a shove dies away, a second: a rolling seat glides on (<see cref="SeatRules.GlideDecayRate"/>).</summary>
        public static float ShoveDecayRate(GameObject body) =>
            SeatRegistry.IsRolling(body) ? SeatRules.GlideDecayRate : BodyPushStep.ShoveDecayRate;

        /// <summary>
        /// The body sits in a fixed seat that spins this step. Out of any seat that spins or rolls, <paramref name="spin"/>
        /// stops.
        /// </summary>
        public static bool Spins(GameObject body, ref float spin)
        {
            bool spins = SeatRegistry.IsSpinning(body);
            if (!spins && !SeatRegistry.IsRolling(body))
            {
                spin = 0f;
            }

            return spins;
        }

        /// <summary>Seated in a fixed seat: the body stays put and spins (<see cref="SpinYaw"/>); the seat follows.</summary>
        public static void TakeSpin(Transform root, in BodyMoveReplicate input, ref BodyMoveState move, float deltaTime)
        {
            root.rotation = Quaternion.Euler(0f, SpinYaw(input, root.eulerAngles.y, ref move.SeatSpin, deltaTime), 0f);
            move.Rotation = root.rotation;
            move.Position = root.position;
            move.Movement = Vector3.zero;
        }

        /// <summary>
        /// A seat's spin this step (<see cref="SeatRules.Spin"/>): toward a held move key, else toward what the body looks or aims
        /// at, else coasting on. Returns the body's new yaw from <paramref name="yaw"/>.
        /// </summary>
        public static float SpinYaw(in BodyMoveReplicate input, float yaw, ref float spin, float deltaTime)
        {
            Vector3 keys = new(input.Intent.x, 0f, input.Intent.z);
            bool hasKeys = keys.sqrMagnitude > 0.01f;
            bool held = hasKeys || input.Facing is BodyFacing.Look or BodyFacing.Aim or BodyFacing.Held or BodyFacing.Throw;
            float heldYaw = hasKeys ? Quaternion.LookRotation(keys, Vector3.up).eulerAngles.y : input.FacingYaw;
            return SeatRules.Spin(yaw, ref spin, held, heldYaw, deltaTime);
        }
    }
}
