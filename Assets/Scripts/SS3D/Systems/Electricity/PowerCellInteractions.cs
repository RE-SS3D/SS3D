using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>What the cell interactions read from an event: the hand it came through, and whether that hand can act.</summary>
    public static class PowerCellInteractionContext
    {
        public static Hand HandOf(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            return source is Hand hand ? hand : source?.GetComponentInTree<Hand>();
        }

        public static bool ActorCanAct(InteractionEvent interactionEvent)
        {
            Hand hand = HandOf(interactionEvent);
            return hand != null && hand.CanActNow();
        }
    }

    /// <summary>Puts the held power cell into an open APC's slot or a charger's (/tg/ <c>cell_act</c>, <c>attackby</c>).</summary>
    public sealed class InsertPowerCellInteraction : IInteraction, IClientInteractionSource
    {
        public int Priority => 61;

        public string GetName(InteractionEvent interactionEvent) => "Insert power cell";

        public string GetGenericName() => "InsertPowerCell";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Target is not IPowerCellSocket socket)
            {
                return false;
            }

            Item held = interactionEvent.Source as Item;
            return PowerCellRules.CanInsertCell(
                       socket.AcceptsCell,
                       held != null && held.TryGetComponent(out PowerCellItem cell) && socket.Fits(cell),
                       PowerCellInteractionContext.ActorCanAct(interactionEvent))
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is IPowerCellSocket socket && interactionEvent.Source is Item held)
            {
                socket.ServerInsertCell(held);
            }

            return false;
        }
    }

    /// <summary>Takes the power cell out of an open APC's slot or a charger's into the empty hand.</summary>
    public sealed class TakePowerCellInteraction : IInteraction, IClientInteractionSource
    {
        public int Priority => 61;

        public string GetName(InteractionEvent interactionEvent) => "Take power cell";

        public string GetGenericName() => "TakePowerCell";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Target is not IPowerCellSocket socket || interactionEvent.Source is not Hand hand)
            {
                return false;
            }

            return PowerCellRules.CanTakeCell(socket.ReleasesCell, hand.IsEmpty(), hand.CanActNow())
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is IPowerCellSocket socket && interactionEvent.Source is Hand hand)
            {
                socket.ServerTakeCellInto(hand);
            }

            return false;
        }
    }
}
