#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using SS3D.Systems.Tile.Connections.DualGrid;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Gives construction ghosts the joined shape they take once placed, so a dragged line of walls previews as one wall
    /// and not a row of posts (likewise pipes, cables and tables). A ghost counts the other ghosts of its set and what
    /// already stands beside it on its layer. Client-only and close to the server's rules, not identical: walls join
    /// walls and a door's sides (<see cref="WallConnectionRule"/>), anything else joins its own kind
    /// (<see cref="SimpleConnectionRule"/>); the rules' rarer cases (walls round a door, pipe ports) are left out.
    /// </summary>
    internal static class ConstructionGhostAdjacency
    {
        private static readonly HashSet<TileCoord> GhostCells = new();
        private static readonly AdjacencyMap Connections = new();

        /// <summary>Shapes every ghost in <paramref name="ghosts"/>, all of them showing <paramref name="asset"/>.</summary>
        /// <param name="cleared">Cells the placement empties first (the room tool's box): what stands there doesn't count.</param>
        public static void Apply(TileMap map, TileObjectSo asset, IReadOnlyList<ConstructionHologram> ghosts,
            ISet<Vector2Int> cleared = null)
        {
            if (asset == null || asset.IsMultiTile || ghosts == null || ghosts.Count == 0)
                return;

            if (asset.layer == TileLayer.GlassPane)
            {
                foreach (ConstructionHologram ghost in ghosts)
                    GlassPaneShape.ShapeGhost(map, ghost.Hologram, ghost.TargetPosition, ghost.Direction);
                return;
            }

            GhostCells.Clear();
            foreach (ConstructionHologram ghost in ghosts)
                GhostCells.Add(TileCoord.At(ghost.TargetPosition, TileMapRegistry.StationId));

            foreach (ConstructionHologram ghost in ghosts)
                Shape(map, asset, ghost, cleared);
        }

        private static void Shape(TileMap map, TileObjectSo asset, ConstructionHologram ghost, ISet<Vector2Int> cleared)
        {
            if (ghost?.Hologram == null)
                return;

            // The connector's Awake made the view when the ghost was instantiated; doors draw their own way and have none.
            TileAdjacencyView[] views = ghost.Hologram.GetComponentsInChildren<TileAdjacencyView>(true);
            if (views.Length == 0)
                return;

            Vector2Int cell = CellOf(ghost.TargetPosition);
            int mapId = TileMapRegistry.StationId;
            Vector3 cellPosition = new(cell.x, 0f, cell.y);
            PlacedTileObject[] standing = map != null ? map.GetNeighbourPlacedObjects(asset.layer, cellPosition) : null;

            // The grille joins grilles and, like a wall, the walls and door sides on the Turf beside it (GrilleConnectionRule).
            bool grille = GlassPanelRules.IsGrille(asset.NameString);
            PlacedTileObject[] turf = grille && map != null ? map.GetNeighbourPlacedObjects(TileLayer.Turf, cellPosition) : null;
            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction++)
            {
                System.Tuple<int, int> step = TileHelper.ToCardinalVector(direction);
                Vector2Int neighbour = cell + new Vector2Int(step.Item1, step.Item2);
                bool standsThere = cleared == null || !cleared.Contains(neighbour);
                bool joined = GhostCells.Contains(new TileCoord(mapId, neighbour))
                    ? Joins(asset, asset.genericType, asset.specificType)
                    : grille
                        ? standsThere && (IsGrille(standing?[(int)direction])
                            || (turf != null && JoinsWall(turf[(int)direction], cell - neighbour)))
                        : standing != null && standsThere && JoinsStanding(asset, standing[(int)direction], cell - neighbour);
                Connections.SetConnection(direction, new AdjacencyData(TileObjectGenericType.None, TileObjectSpecificType.None, joined));
            }

            byte connections = Connections.SerializeToByte();

            // A lone dual-grid wall or grille runs along its facing, which only the ghost knows.
            if (ghost.Hologram.TryGetComponent(out IDualGridGhostFacing dualGrid))
                dualGrid.SetGhostDirection(ghost.Direction);

            foreach (TileAdjacencyView view in views)
                view.ApplyConnections(connections);

            // A wall's connector turns the ghost's root to its shape; the cursor ghost must not ease back off it.
            if (ghost.Hologram.TryGetComponent(out TileAdjacencyView _))
                ghost.HoldShapeRotation();
        }

        /// <param name="fromStanding">The step from the standing object's cell to the ghost's.</param>
        private static bool JoinsStanding(TileObjectSo asset, PlacedTileObject standing, Vector2Int fromStanding)
        {
            if (standing == null || !standing.HasAdjacencyConnector)
                return false;

            if (asset.genericType == TileObjectGenericType.Wall)
            {
                bool apart = standing.GenericType == TileObjectGenericType.Wall
                    && ShuttleHullRules.IsHull(asset.NameString) != ShuttleHullRules.IsHull(standing.NameString);
                return !apart && JoinsWall(standing, fromStanding);
            }

            return Joins(asset, standing.GenericType, standing.SpecificType);
        }

        /// <summary>Whether a wall (or the grille, which joins as one) joins <paramref name="standing"/> on Turf: a wall, or a door's side.</summary>
        private static bool JoinsWall(PlacedTileObject standing, Vector2Int fromStanding)
        {
            if (standing == null || !standing.HasAdjacencyConnector)
                return false;

            if (standing.GenericType == TileObjectGenericType.Door)
            {
                // A wall joins a door at its sides, never in front of it or behind it.
                Vector2Int front = TileHelper.CoordinateDifferenceInFrontFacingDirection(standing.Direction);
                return Mathf.Abs(fromStanding.x) + Mathf.Abs(fromStanding.y) == 1
                    && fromStanding.x * front.x + fromStanding.y * front.y == 0;
            }

            return standing.GenericType == TileObjectGenericType.Wall;
        }

        private static bool IsGrille(PlacedTileObject standing) => standing != null && GlassPanelRules.IsGrille(standing.NameString);

        private static bool Joins(TileObjectSo asset, TileObjectGenericType generic, TileObjectSpecificType specific)
        {
            if (asset.genericType == TileObjectGenericType.Wall)
                return generic is TileObjectGenericType.Wall or TileObjectGenericType.Door;

            return (generic == asset.genericType || asset.genericType == TileObjectGenericType.None)
                && (specific == asset.specificType || asset.specificType == TileObjectSpecificType.None);
        }

        private static Vector2Int CellOf(Vector3 world) => new(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));
    }
}
