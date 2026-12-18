using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Put down the machine both hands carry (<see cref="CarriedMachine"/>): a click on a table, or on a free floor tile, next
    /// to the body. The hand offers it on whatever is clicked, as it does Place for a drag, and it is all the hands can do then.
    /// </summary>
    public sealed class PutDownMachineInteraction : IPutDownLoadInteraction, INarratedInteraction
    {
        private readonly CarriedMachine _machine;
        private bool _done;

        public PutDownMachineInteraction(CarriedMachine machine)
        {
            _machine = machine;
        }

        public int Priority => -10;

        public string GetName(InteractionEvent interactionEvent) => "Put down";

        public string GetGenericName() => "PutDownMachine";

        public Sprite GetIcon(InteractionEvent interactionEvent) => Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Drop);

        public bool CanInteract(InteractionEvent interactionEvent) => TryResolve(interactionEvent, out _);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _done = TryResolve(interactionEvent, out Vector2Int cell) && _machine.ServerPutDown(cell);
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (!_done)
            {
                return false;
            }

            narration = new InteractionNarration(ActionMessageKeys.PutMachineDown, (byte)ActionVisibility.Public,
                InteractionNarration.ActorOf(interactionEvent), _machine.NetworkObject, null);
            return narration.Actor != null;
        }

        private bool TryResolve(InteractionEvent interactionEvent, out Vector2Int cell)
        {
            cell = default;
            if (interactionEvent == null || !interactionEvent.HasPoint || interactionEvent.Source is not Hand hand || !hand.CanActNow()
                || !CarryHands.TryGet(hand, out ICarriedLoad load) || !ReferenceEquals(load, _machine) || _machine.Carrier == null || !SubSystems.TryGet(out TileSubSystem tiles))
            {
                return false;
            }

            Transform body = _machine.Carrier.transform;
            return CarryRules.TryGetClickedCell(body.position, interactionEvent.Point, out cell)
                && CarryRules.CanPutDown(tiles.CurrentMap, _machine.GetComponent<PlacedTileObject>(), body.position, cell,
                    FreeTile.Facing(body.eulerAngles.y + 180f, out _));
        }
    }
}
