using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Server: the tile side of building disposals: what stands in the way of a piece, and the floor tile that comes up
    /// off a cell.
    /// </summary>
    internal static class DisposalBuilding
    {
        public static Vector2Int CellOf(Vector3 position) =>
            new(Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));

        public static Vector3 World(Vector2Int cell) => new(cell.x, 0f, cell.y);

        public static bool TryGet(Vector2Int cell, TileLayer layer, out PlacedTileObject placed)
        {
            placed = null;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return false;
            }

            TileCoord coord = new(tiles.CurrentMap.MapId, cell.x, cell.y);
            if (tiles.QueryService.TryGetOccupant(coord, layer, Direction.North, out ITileOccupant occupant))
            {
                placed = occupant as PlacedTileObject;
            }

            return placed != null;
        }

        public static bool IsFloored(Vector2Int cell) =>
            TryGet(cell, TileLayer.Turf, out PlacedTileObject turf)
            && turf.tileObjectSO.genericType == TileObjectGenericType.Floor;

        /// <summary>
        /// The message key of what stops <paramref name="piece"/> being attached on <paramref name="cell"/>, or null
        /// (/tg/ <c>disposalconstruct/wrench_act</c>). The floor tile is checked apart, as a crowbar lifts it.
        /// </summary>
        public static string Obstacle(DisposalPiece piece, Vector2Int cell)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || !TryGet(cell, TileLayer.Plenum, out _))
            {
                return ActionMessageKeys.DisposalNoPlating;
            }

            bool pipe = DisposalPieces.IsPipe(piece);
            if (!pipe && TryGet(cell, TileLayer.Turf, out PlacedTileObject turf)
                && turf.tileObjectSO.genericType != TileObjectGenericType.Floor)
            {
                return ActionMessageKeys.DisposalNotOnWalls;
            }

            bool hasPipe = TryGet(cell, TileLayer.Disposal, out PlacedTileObject below);
            if (pipe)
            {
                return hasPipe ? ActionMessageKeys.DisposalPipeThere : null;
            }

            if (!hasPipe || !below.TryGetComponent(out DisposalPipeAdjacencyConnector trunk)
                || !trunk.CanCarryMachine(tiles.CurrentMap))
            {
                return ActionMessageKeys.DisposalNeedsTrunk;
            }

            return TryGet(cell, TileLayer.FurnitureBase, out _) ? ActionMessageKeys.DisposalMachineThere : null;
        }

        /// <summary>
        /// The floor tile on <paramref name="cell"/> comes up and lies there, leaving bare plating. False when there is no
        /// floor tile that lifts.
        /// </summary>
        public static bool TryPopFloor(Vector2Int cell)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || !TryGet(cell, TileLayer.Turf, out PlacedTileObject turf)
                || turf.tileObjectSO.genericType != TileObjectGenericType.Floor)
            {
                return false;
            }

            string item = ConstructionFloorTiles.ItemFor(turf.NameString);
            if (item == null || !tiles.Construction.TryClearTile(World(cell), TileLayer.Turf, turf.Direction).Success)
            {
                return false;
            }

            ConstructionDrops.SpawnDropped(item, World(cell), Random.value * 360f);
            return true;
        }

        /// <summary>
        /// A line only <paramref name="actor"/> gets about a loose piece, naming what it will become as <c>{0}</c>, as /tg/'s
        /// <c>pipename</c> does: the item itself is just a "Disposal Pipe Segment".
        /// </summary>
        public static void Tell(string key, FishNet.Object.NetworkObject actor, DisposalPiece piece)
        {
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Tell(key, actor, DisposalPieces.Name(piece));
            }
        }

        /// <summary>Warns <paramref name="actor"/> why it didn't work, naming the piece as <c>{0}</c> if one is given.</summary>
        public static void Warn(string key, FishNet.Object.NetworkObject actor, DisposalPiece? piece = null)
        {
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, piece.HasValue ? DisposalPieces.Name(piece.Value) : null);
            }
        }

        /// <summary>A line only <paramref name="actor"/> gets.</summary>
        public static void Tell(string key, FishNet.Object.NetworkObject actor, Item item = null)
        {
            if (actor != null && actor.IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, actor, item != null ? item.NetworkObject : null, ActionVisibility.TargetOnly);
            }
        }
    }
}
