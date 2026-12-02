using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>The torso's turn toward a throw's or a standing reach's target, as the game's throw twist.</summary>
    public sealed class ThrowTwistLayer
    {
        private float _throwTwistBlend;
        private float _throwTwistApplied;

        /// <summary>The twist on the spine and chest this frame, degrees (positive turns toward +yaw).</summary>
        internal float Applied => _throwTwistApplied;

        /// <summary>
        /// The game's throw twist target (<c>HumanoidIkController.ApplyThrowTwist</c>): what the body's facing leaves of the
        /// turn to the target, capped at <paramref name="maxTwist"/>, scaled by the blend.
        /// </summary>
        public static float ThrowTwistTarget(float bodyYaw, float targetYaw, float maxTwist, float blend)
        {
            return Mathf.Clamp(Mathf.DeltaAngle(bodyYaw, targetYaw), -maxTwist, maxTwist) * blend;
        }

        /// <summary>
        /// While a throw or a standing reach plays (blend in and out included) the spine and chest turn toward its target by
        /// whatever the body's facing leaves, up to <see cref="ProceduralBodySettings.ThrowMaxTwist"/>, as the game's throw
        /// twist does: walking in Peaceful the legs keep the walk and the torso throws (or reaches) sideways. Zero when the
        /// body faces the target, and never for a floor bend (the game twists only its Upper Body states).
        /// Unlike the game's, the twist eases all the way back after the throw: the game drops its smoothed twist to zero
        /// once the blend is out, while the smoothing still lags 30–40° behind, so its torso snaps back in one frame.
        /// </summary>
        internal void Apply(ProceduralFrame frame, ActionPlayer actions, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            PreparedAction action = actions.Current;
            bool throwing = action != null && actions.HasTargetYaw && !action.WholeBody
                && (actions.Kind == ProceduralAction.Throw || actions.Kind == ProceduralAction.Interact);
            _throwTwistBlend = Mathf.MoveTowards(_throwTwistBlend, throwing ? 1f : 0f, dt * body.ThrowTwistBlendRate);
            float target = _throwTwistBlend > 0f
                ? ThrowTwistTarget(frame.Root.eulerAngles.y, actions.TargetYaw, body.ThrowMaxTwist, _throwTwistBlend)
                : 0f;
            _throwTwistApplied = Mathf.Lerp(_throwTwistApplied, target, 1f - Mathf.Exp(-body.ThrowTwistSmoothing * dt));
            if (_throwTwistBlend <= 0.001f && Mathf.Abs(_throwTwistApplied) < 0.05f)
            {
                _throwTwistApplied = 0f;
                return;
            }

            Transform spine = frame.Rig.Spine;
            Transform chest = frame.Rig.Chest;
            spine.rotation = Quaternion.AngleAxis(_throwTwistApplied * body.ThrowTwistSpineShare, Vector3.up) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(_throwTwistApplied * (1f - body.ThrowTwistSpineShare), Vector3.up) * chest.rotation;
        }
    }
}
