using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Health.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Smoking;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>Where an interaction's hand goes, and turning the body toward it (Eiko's character controller port).</summary>
    internal static class InteractionFacing
    {
        /// <summary>Targets closer than this (flat) to the body are its own hands or tile: no turn.</summary>
        private const float MinFacingDistance = 0.15f;

        /// <summary>
        /// Where the hand goes: the drop point for a drop, the clicked spot for a shove or a helping touch, what the body drags for a placing,
        /// the end of someone's smoke for lighting it, else the target object, else the clicked point.
        /// </summary>
        public static Vector3 TargetPoint(IInteraction interaction, InteractionEvent interactionEvent)
        {
            // Placing what the body drags pushes it onto the tile: the hand goes to it, not to the tile clicked.
            if (interaction is DragPlaceInteraction)
            {
                return DragPlaceInteraction.ReachPoint(interactionEvent);
            }

            // A shove reaches the spot clicked on its target: a body's or a locker's root is at its feet, so aiming at the
            // root sent the hand to the floor (owner, 2026-12-12).
            if (interaction is ShoveInteraction && interactionEvent.HasPoint)
            {
                return interactionEvent.Point;
            }

            // So does a pat or a shake; a hug goes to their chest.
            if (interaction is HelpTouchInteraction touch)
            {
                return touch.TouchPoint(interactionEvent);
            }

            // A light held out to someone's smoke stops short of their face, wherever on them the click was.
            if (interaction is LightSmokeInteraction { HoldOutPoint: { } holdOut })
            {
                return holdOut;
            }

            if (interaction is not DropInteraction && interactionEvent.Target is IGameObjectProvider provider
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
        /// Whether the interaction acts on an item in the acting body's own hands (Use on a flashlight). That gives
        /// no direction to turn to, though a hand sits further out than <see cref="MinFacingDistance"/>.
        /// </summary>
        public static bool ActsOnHeldItem(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Source is not Hand hand || interactionEvent.Target is not IGameObjectProvider provider
                || provider.GameObject == null || !provider.GameObject.TryGetComponent(out Item item))
            {
                return false;
            }

            Hands hands = hand.GetComponentInParent<Hands>();
            if (hands == null)
            {
                return false;
            }

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate.ItemInHand == item)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the interaction acts on something the acting body carries: held, worn or packed. That turns as the body does,
        /// so it gives no direction to turn to: turning to a cigarette at each puff spun the smoker round (owner, 2026-12-26).
        /// </summary>
        public static bool ActsOnCarriedItem(InteractionEvent interactionEvent) =>
            interactionEvent.Target is IGameObjectProvider provider && provider.GameObject != null
            && provider.GameObject.TryGetComponent(out Item item)
            && HeldBy.IsCarriedBy(interactionEvent.Source.GetActorComponent<Hands>(), item);

        /// <summary>
        /// Owner: holds the body facing <paramref name="targetPoint"/> until contact and a moment past it, unless it is
        /// walking (with no gun aimed) or the point is in its own hands or on its own tile.
        /// </summary>
        public static void HoldToward(Component body, Vector3 targetPoint, float contactSeconds)
        {
            Vector3 flat = Vector3.ProjectOnPlane(targetPoint - body.transform.position, Vector3.up);
            if (flat.sqrMagnitude <= MinFacingDistance * MinFacingDistance || !body.TryGetComponent(out HumanoidController controller))
            {
                return;
            }

            if (!controller.HasMovementInput || controller.AimsStance)
            {
                controller.HoldFacing(YawToward(body.transform, targetPoint), contactSeconds + InteractionAnimation.FacingHoldSeconds);
            }
        }
    }
}
