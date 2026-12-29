using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>Lays the next belt of a line from the steel its first piece takes.</summary>
    internal static class NextInLine
    {
        /// <summary>Whether the hand holds the steel for one more.</summary>
        public static bool HoldsSteel(InteractionEvent use)
        {
            AssemblyInputInfo held = AssemblyToolCheck.Describe(HeldItems.GetHeldItem(use));
            return held.AssetName == AssemblyNames.SteelSheet && held.Count >= AssemblyFixtureRecipes.SheetsPerBelt;
        }

        /// <summary>
        /// Server: places a belt on the clear floor at <paramref name="cell"/> and takes the steel; null when it can't go there.
        /// Always a plain belt: <paramref name="first"/> may be a recycler, which has one under its wheel.
        /// </summary>
        public static PlacedTileObject ServerLay(TileSubSystem tiles, PlacedTileObject first, Vector2Int cell, Direction way,
            InteractionEvent use)
        {
            Vector3 grid = new(cell.x, 0f, cell.y);
            if (tiles.Construction == null || tiles.GetAsset(AssemblyNames.ConveyorBelt) is not TileObjectSo belt
                || !ConstructionCellRules.MatchesNode(TileMaps.MapOf(first), AssemblyNodes.ClearFloor, grid, tiles.HasWreckage))
            {
                return null;
            }

            PlaceResult laid = tiles.Construction.On(first.MapId).TryPlaceTile(belt, grid, way, replaceExisting: false);
            if (!laid.Success)
            {
                return null;
            }

            HeldItems.GetHeldItem(use).TryConsume(AssemblyFixtureRecipes.SheetsPerBelt);
            return laid.Instance.GetComponent<PlacedTileObject>();
        }
    }
}
