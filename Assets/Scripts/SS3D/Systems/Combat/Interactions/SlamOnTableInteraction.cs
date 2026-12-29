using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// Slam whoever the body holds on a table next to it, after /tg/'s <c>table_smash</c> (combat.md §5): a click on the table, in
    /// harm and with an empty hand, in place of that click's swing. The hand offers it on whatever is clicked, as it does Place for a
    /// drag. A machine on the table is in the way.
    /// </summary>
    public sealed class SlamOnTableInteraction : IInteraction, IAnyIntentInteraction
    {
        public int Priority => -10;

        public InteractionClip Clip => InteractionClip.Shove;

        public string GetName(InteractionEvent interactionEvent) => "Slam";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Throw);

        /// <summary>Whether <paramref name="hand"/>'s body holds someone: an empty hand offers it only then.</summary>
        public static bool IsOfferedBy(Hand hand) => TryGetHeld(hand, out _, out _);

        public bool CanInteract(InteractionEvent interactionEvent) => TryResolve(interactionEvent, out _, out _, out _);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryResolve(interactionEvent, out Entity holder, out BodyDraggable held, out PlacedTileObject table))
            {
                InteractionNarration.Raise(new InteractionNarration(GrabLines.Slammed, GrabLines.Public, holder.NetworkObject, held.NetworkObject, null));
                TableSlam.ServerSlam(held, holder, table);
            }

            return false;
        }

        private static bool TryResolve(InteractionEvent interactionEvent, out Entity holder, out BodyDraggable held, out PlacedTileObject table)
        {
            holder = null;
            held = null;
            table = null;
            if (interactionEvent == null || !interactionEvent.HasPoint || interactionEvent.Source is not Hand hand || !hand.CanActNow()
                || !TryGetHeld(hand, out holder, out held) || !BodyGrab.MeansHarm(holder))
            {
                return false;
            }

            TileMap map = TileMaps.MapWithId(TileMaps.TileUnder(holder.transform.position).MapId);
            if (map == null)
            {
                return false;
            }

            Vector3 feet = map.Frame.ToMap(holder.transform.position);
            if (!CarryRules.TryGetClickedCell(feet, map.Frame.ToMap(interactionEvent.Point), out Vector2Int cell) || !CarryRules.CanReach(map, feet, cell))
            {
                return false;
            }

            Vector3 at = new(cell.x, 0f, cell.y);
            return map.TryGetTileLocation(TileLayer.FurnitureBase, at, out ITileLocation location)
                && location.TryGetPlacedObject(out table)
                && table != null && table.tileObjectSO != null && table.tileObjectSO.surfaceHeight > 0f
                && !FurnitureStacking.TryGetTabletop(map, at, out _);
        }

        private static bool TryGetHeld(Hand hand, out Entity holder, out BodyDraggable held)
        {
            held = null;
            holder = hand != null ? hand.GetComponentInParent<Entity>() : null;
            return holder != null && BodyGrab.TryGetHeld(holder.NetworkObject, out held) && held.Grab.Stage != GrabStage.Drag;
        }
    }
}
