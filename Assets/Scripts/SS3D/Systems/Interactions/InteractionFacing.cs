using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>Where an interaction's hand goes, and turning the body toward it (Eiko's character controller port).</summary>
    internal static class InteractionFacing
    {
        /// <summary>Targets closer than this (flat) to the body are its own hands or tile: no turn.</summary>
        private const float MinFacingDistance = 0.15f;

        /// <summary>Where the hand goes: the drop point for a drop, else the target object, else the clicked point.</summary>
        public static Vector3 TargetPoint(IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (interaction.GetGenericName() != "Drop" && interactionEvent.Target is IGameObjectProvider provider
                && provider.GameObject != null)
            {
                return provider.GameObject.transform.position;
            }

            if (interactionEvent.HasPoint)
            {
                return interactionEvent.Point;
            }

            return interactionEvent.Source?.GameObject != null
                ? interactionEvent.Source.GameObject.transform.position
                : Vector3.zero;
        }

        public static float YawToward(Transform body, Vector3 targetPoint)
        {
            Vector3 heading = targetPoint - body.position;
            heading.y = 0f;
            return heading.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(heading).eulerAngles.y
                : body.eulerAngles.y;
        }

        /// <summary>
        /// Owner: holds the body facing <paramref name="targetPoint"/> until contact and a moment past it, unless it is
        /// walking (combat aside) or the point is in its own hands or on its own tile.
        /// </summary>
        public static void HoldToward(Component body, Vector3 targetPoint, float contactSeconds)
        {
            Vector3 flat = Vector3.ProjectOnPlane(targetPoint - body.transform.position, Vector3.up);
            if (flat.sqrMagnitude <= MinFacingDistance * MinFacingDistance || !body.TryGetComponent(out HumanoidController controller))
            {
                return;
            }

            bool combat = body.TryGetComponent(out HumanoidBodyStateMachine state) && state.CombatMode.IsCombat();
            if (!controller.HasMovementInput || combat)
            {
                controller.HoldFacing(YawToward(body.transform, targetPoint), contactSeconds + InteractionAnimation.FacingHoldSeconds);
            }
        }
    }
}
