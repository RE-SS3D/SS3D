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
    /// The hand verbs of a machine a vessel sits in: put one in (swapping one already there) and take it out. What the machine
    /// does with it is its panel's (liquid-transfer-foundation PR 3b), never the radial.
    /// </summary>
    public static class VesselMachineVerbs
    {
        private static readonly IInteraction[] Verbs = { new PutVesselInInteraction(), new TakeVesselOutInteraction() };

        public static IInteraction[] For(VesselMachine machine) => Verbs;

        /// <summary>The hand an event came through.</summary>
        public static Hand HandOf(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            return source is Hand hand ? hand : source?.GetComponentInTree<Hand>();
        }

        /// <summary>The machine an event targets and the vessel in it, if there is one.</summary>
        public static bool TryGetVessel(InteractionEvent interactionEvent, out VesselMachine machine, out SubstanceContainer vessel)
        {
            vessel = null;
            machine = interactionEvent?.Target as VesselMachine;
            if (machine != null)
            {
                vessel = machine.Vessel;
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
            interactionEvent?.Target is VesselMachine { Vessel: not null } ? "Swap vessel" : "Put in";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = VesselMachineVerbs.HandOf(interactionEvent);
            return interactionEvent?.Target is VesselMachine machine && interactionEvent.Source is Item held && machine.Fits(held)
                   && held.TryGetComponent(out SubstanceContainer vessel) && VesselMachine.Accepts(vessel)
                   && hand != null && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is VesselMachine machine && interactionEvent.Source is Item held)
            {
                machine.ServerPutIn(held, VesselMachineVerbs.HandOf(interactionEvent));
            }

            return false;
        }
    }

    /// <summary>Takes the vessel out into the empty hand. Below the panel's Open (60), so an empty-handed click opens the panel.</summary>
    public sealed class TakeVesselOutInteraction : IInteraction
    {
        public int Priority => 59;

        public string GetName(InteractionEvent interactionEvent) => "Take out";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            VesselMachineVerbs.TryGetVessel(interactionEvent, out _, out _) && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is VesselMachine machine && interactionEvent.Source is Hand hand)
            {
                machine.ServerTakeOut(hand);
            }

            return false;
        }
    }
}
