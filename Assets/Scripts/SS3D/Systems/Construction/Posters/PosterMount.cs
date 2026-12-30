using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction.Posters
{
    /// <summary>What a poster and a ripped poster share: who is working on them, from where, and taking them off the wall.</summary>
    internal static class PosterMount
    {
        /// <summary>
        /// Whether the player behind <paramref name="interactionEvent"/> stands on the cell in front of <paramref name="placed"/>
        /// (fov.md: wall-mounted things belong to the floor in front of them).
        /// </summary>
        public static bool InFront(PlacedTileObject placed, InteractionEvent interactionEvent, out NetworkObject actor)
        {
            actor = InteractionActor.Of(interactionEvent);
            return actor != null && placed != null
                && TileRelocation.CellAt(TileMaps.MapOf(placed), actor.transform.position) == PosterHangRules.FrontCell(placed.WorldOrigin, placed.Direction);
        }

        /// <summary>Server: takes <paramref name="placed"/> off its wall; false when it was already gone.</summary>
        public static bool ServerClear(PlacedTileObject placed) =>
            placed != null && SubSystems.TryGet(out TileSubSystem tiles)
            && tiles.Construction.On(placed.MapId).TryClearTile(ConstructionApply.GridWorld(placed), placed.Layer, placed.Direction).Success;

        /// <summary>The hand doing it, when the source is a hand or something held in one.</summary>
        public static Hand HandOf(InteractionEvent interactionEvent) => interactionEvent?.Source?.GetRootSource() as Hand;
    }
}
