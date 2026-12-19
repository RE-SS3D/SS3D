using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// A dispenser's hand verbs: put a vessel in (swapping one already there) and take it out. Dispensing and the amount are
    /// its panel's (liquid-transfer-foundation PR 3b), never the radial.
    /// </summary>
    public static class DispenserVerbs
    {
        private static readonly IInteraction[] Verbs = { new PutVesselInInteraction(), new TakeVesselOutInteraction() };

        public static IInteraction[] For(ReagentDispenser dispenser) => Verbs;

        /// <summary>The hand an event came through.</summary>
        public static Hand HandOf(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            return source is Hand hand ? hand : source?.GetComponentInTree<Hand>();
        }

        /// <summary>The dispenser an event targets and the vessel in it, if there is one.</summary>
        public static bool TryGetVessel(InteractionEvent interactionEvent, out ReagentDispenser dispenser, out SubstanceContainer vessel)
        {
            vessel = null;
            dispenser = interactionEvent?.Target as ReagentDispenser;
            if (dispenser != null)
            {
                vessel = dispenser.Vessel;
            }

            return vessel != null;
        }
    }

    /// <summary>Puts the held open vessel in; one already there comes back to the hand (/tg/ <c>replace_beaker</c>).</summary>
    public sealed class PutVesselInInteraction : IInteraction
    {
        // Over a plain use of the machine, as the charger's insert.
        public int Priority => 61;

        public string GetName(InteractionEvent interactionEvent) =>
            interactionEvent?.Target is ReagentDispenser { Vessel: not null } ? "Swap vessel" : "Put in";

        public string GetGenericName() => "PutVesselIn";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = DispenserVerbs.HandOf(interactionEvent);
            return interactionEvent?.Target is ReagentDispenser dispenser && interactionEvent.Source is Item held && dispenser.Fits(held)
                   && held.TryGetComponent(out SubstanceContainer vessel) && ReagentDispenser.Accepts(vessel)
                   && hand != null && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is ReagentDispenser dispenser && interactionEvent.Source is Item held)
            {
                dispenser.ServerPutIn(held, DispenserVerbs.HandOf(interactionEvent));
            }

            return false;
        }
    }

    /// <summary>Takes the vessel out into the empty hand. Below the panel's Open (60), so an empty-handed click opens the panel.</summary>
    public sealed class TakeVesselOutInteraction : IInteraction
    {
        public int Priority => 59;

        public string GetName(InteractionEvent interactionEvent) => "Take out";

        public string GetGenericName() => "TakeVesselOut";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            DispenserVerbs.TryGetVessel(interactionEvent, out _, out _) && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is ReagentDispenser dispenser && interactionEvent.Source is Hand hand)
            {
                dispenser.ServerTakeOut(hand);
            }

            return false;
        }
    }
}
