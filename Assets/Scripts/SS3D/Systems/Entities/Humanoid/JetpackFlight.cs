using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A floating body flying on its jetpack, one tick at a time (<see cref="HumanoidLivingController"/> runs it in its float
    /// step). The keys thrust the coast their way and the stabilizers bleed off the rest (<see cref="BodyPushStep.Thrust"/>),
    /// up to the speed the body would walk or run at on the deck; with no keys it glides to a stop. The body still turns to an
    /// aim, a throw, a held facing or a look as a walk does; with none of those it turns to where it is thrusting. Nothing
    /// here publishes a walk, so no walking cycle plays: the body hovers (<see cref="LocomotionMode.Hovering"/>), upright with
    /// its arms its own.
    /// </summary>
    internal static class JetpackFlight
    {
        /// <summary>The keys as full throttle whichever gait they would walk at (a walk's intent is only half a run's long).</summary>
        public static Vector3 Throttle(Vector3 intent)
        {
            Vector3 keys = new(intent.x, 0f, intent.z);
            return keys.sqrMagnitude > 1e-6f ? keys.normalized : Vector3.zero;
        }

        /// <summary>This tick's motion, for the controller to move by.</summary>
        public static Vector3 Thrust(ref BodyMoveState move, Vector3 throttle, float topSpeed, float deltaTime) =>
            BodyPushStep.Thrust(ref move, throttle, topSpeed, ZeroGravityRules.JetpackThrust, deltaTime);

        /// <summary>A floating body with no other facing (<see cref="BodyFacing.Movement"/>) turns to where it thrusts, or drifts.</summary>
        public static void Face(ref BodyMoveState move, Transform body, BodyFacing facing, Vector3 heading, MovementFeel feel, float deltaTime)
        {
            if (facing != BodyFacing.Movement)
            {
                return;
            }

            move.Rotation = body.rotation;
            BodyMoveStep.FaceHeading(ref move, heading, feel, deltaTime);
            body.rotation = move.Rotation;
        }

        /// <summary>How far a move went over the ground, metres: what the tank pays for, as /tg/ pays for each thrusted move.</summary>
        public static float Flown(Vector3 from, Vector3 to) => new Vector2(to.x - from.x, to.z - from.z).magnitude;
    }
}
