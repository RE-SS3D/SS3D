using System.Collections.Generic;
using SS3D.Data;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Interactions
{
    // A pickup interaction is when you pick an item and
    // add it into a container (in this case, the hands)
    // you can only pick things that are not in a container
    public class PickupInteraction : IInteraction, IGrabInteraction, IClientInteractionSource
    {
        /// <summary>
        /// Grabbing reaches this fraction of the hand's horizontal reach (owner's decision 2026-12-05: half). SS13's one
        /// tile fits a body that stands on a tile's centre; here a body stands anywhere on the tile and its arm can't
        /// reach a full tile away. Other hand verbs (doors, containers, drag) keep the full reach. Pick up and Add to stack
        /// share it, and the game cursor's open hand reads the same <c>CanInteract</c>, so it follows.
        /// </summary>
        public const float ReachScale = 0.5f;

        /// <summary>Above an item's own verbs, such as arming a C4 (15) or switching a flashlight (20), so a click on a loose item picks it up.</summary>
        public const int PickupPriority = 30;

        public string Name;
        public Sprite Icon;

        public int Priority => PickupPriority;

        public string GetName(InteractionEvent interactionEvent)
        {
            return "Pick up";
        }

        public string GetGenericName() => "Pickup";

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Icon ? Icon : Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Take);
        }

        public bool CanInteract(InteractionEvent interactionEvent) =>
            CouldPickUp(interactionEvent) && InteractionExtensions.RangeCheck(interactionEvent, ReachScale);

        /// <summary>
        /// The entry a plain click runs (<see cref="InteractionPipeline.DefaultIndex"/>), or -1 when the click does nothing.
        /// It does nothing on an item just out of pickup reach (inside the hand's full reach, outside
        /// <see cref="ReachScale"/>) when the verb it would run ranks below picking up: that click picked the item up
        /// before the reach was halved, and it must not fall through to arming a C4 or switching a flashlight now. The
        /// radial menu still offers those verbs.
        /// </summary>
        /// <param name="viable">The viable entries, highest priority first.</param>
        /// <param name="interactionEvent">The click's event; its source is the active hand or what it holds.</param>
        public static int PlainClickIndex(List<InteractionEntry> viable, InteractionEvent interactionEvent)
        {
            int index = InteractionPipeline.DefaultIndex(viable);
            if (index < 0 || viable[index].Interaction.Priority >= PickupPriority || viable[index].Target == null)
            {
                return index;
            }

            InteractionEvent onTarget = interactionEvent.WithTarget(viable[index].Target);
            return IsJustOutOfReach(onTarget) || StackPickupInteraction.IsJustOutOfReach(onTarget) ? -1 : index;
        }

        /// <summary>The hand could pick the target up at its full reach, but not at <see cref="ReachScale"/>.</summary>
        public static bool IsJustOutOfReach(InteractionEvent interactionEvent) =>
            CouldPickUp(interactionEvent)
            && InteractionExtensions.RangeCheck(interactionEvent)
            && !InteractionExtensions.RangeCheck(interactionEvent, ReachScale);

        /// <summary>Everything picking up asks but reach: an empty hand (or one a two-hand gun routes around) and a loose item it can lift.</summary>
        private static bool CouldPickUp(InteractionEvent interactionEvent)
        {
            IInteractionTarget target = interactionEvent.Target;
            IInteractionSource source = interactionEvent.Source;

            // if the target is whatever the hell Alain did
            // and the part that matters, if the interaction source is a hand
            if (target is IGameObjectProvider targetBehaviour && source is Hand hand)
            {
                // check that our hand is empty (two-hand rifles may still route to the other hand)
                Hands hands = hand.HandsController;
                if (hands == null)
                {
                    hands = hand.GetComponentInParent<Hands>();
                }

                // try to get the Item component from the GameObject we just interacted with
                // you can only pickup items (for now, TODO: we have to consider people too), which makes sense
                Item item = targetBehaviour.GameObject.GetComponent<Item>();

                if (item == null || item.TooHeavyToLift)
                {
                    return false;
                }

                // check the item is not in a container
                if (item.IsInContainer())
                {
                    return false;
                }

                // Active left + empty right still offers Pick up for an M4 (auto-routes to right).
                return TwoHandedWeaponRules.TryResolveHandForItem(hands, item, hand, out _);
            }

            return false;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // remember that when we call this Start, we are starting the interaction per se
            // so we check if the source of the interaction is a Hand, and if the target is an Item
            if (interactionEvent.Source is Hand hand && interactionEvent.Target is Item target)
            {
                // and then we run the function that adds it to the container
                // (Hand.Pickup auto-routes two-hand rifles to RequiredHand)
                hand.Pickup(target);
            }

            return false;
        }
    }
}
