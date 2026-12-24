using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A click with a mop or a broom, which work on the floor (cleaning.md §3): the floor itself, or the floor under a loose
    /// item lying on it, so clutter never gets in the way of the tool.
    /// </summary>
    public static class FloorClick
    {
        /// <summary>Over what a floor item offers a full hand (View, Store, Pour), under dipping a mop in a bucket.</summary>
        public const int Priority = 40;

        /// <summary>How far (m) an item's underside may be from the floor and still lie on it, not on a chair or a table.</summary>
        private const float OnFloor = 0.25f;

        /// <summary>Adds <paramref name="interaction"/> for the loose item clicked, or for the bare floor when there is none.</summary>
        public static void Add(IInteraction interaction, IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                if (target is Item && TryGetSpot(context.WithTarget(target), out _))
                {
                    interactions.Add(new InteractionEntry(target, interaction));
                    return;
                }
            }

            interactions.Add(InteractionEntry.SourceOnly(interaction));
        }

        /// <summary>The spot on the floor a hand's click works on; false when it isn't on the floor or is out of reach.</summary>
        public static bool TryGetSpot(InteractionEvent interactionEvent, out Vector3 spot)
        {
            spot = interactionEvent.Point;
            if (!interactionEvent.HasPoint || interactionEvent.Source.GetRootSource() is not Hand
                || !InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true))
            {
                return false;
            }

            if (interactionEvent.Target is not Item item)
            {
                return FloorLiquidGround.IsFloorAt(spot, interactionEvent.Normal);
            }

            if (item.Container != null || item.Holder.Kind != HolderKind.None || item.GetComponentInChildren<Collider>() is not { } shape
                || !FloorLiquidGround.TryFloorUnder(spot, out float floor) || shape.bounds.min.y - floor > OnFloor)
            {
                return false;
            }

            spot.y = floor;
            return true;
        }
    }
}
