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
        public static TileCoord CellOf(Vector3 position) => TileMaps.TileUnder(position);

        public static Vector3 World(TileCoord cell) => TileMaps.CentreOf(cell);

        public static bool TryGet(TileCoord cell, TileLayer layer, out PlacedTileObject placed)
        {
            placed = null;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null)
            {
                return false;
            }

            if (tiles.QueryService.TryGetOccupant(cell, layer, Direction.North, out ITileOccupant occupant))
            {
                placed = occupant as PlacedTileObject;
            }

            return placed != null;
        }

        /// <summary>Takes what is on <paramref name="cell"/> off its own map. False when that map is gone.</summary>
        public static bool TryClear(TileCoord cell, TileLayer layer, Direction direction)
        {
            TileMap map = TileMaps.MapWithId(cell.MapId);
            if (map == null)
            {
                return false;
            }

            map.ClearTileObject(new Vector3(cell.Grid.x, 0f, cell.Grid.y), layer, direction);
            return true;
        }

        public static bool IsFloored(TileCoord cell) =>
            TryGet(cell, TileLayer.Turf, out PlacedTileObject turf)
            && turf.tileObjectSO.genericType == TileObjectGenericType.Floor;

        /// <summary>
        /// The message key of what stops <paramref name="piece"/> being attached on <paramref name="cell"/>, or null
        /// (/tg/ <c>disposalconstruct/wrench_act</c>). The floor tile is checked apart, as a crowbar lifts it.
        /// </summary>
        public static string Obstacle(DisposalPiece piece, TileCoord cell)
        {
            if (!TryGet(cell, TileLayer.Plenum, out _))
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
                || !trunk.CanCarryMachine(TileMaps.MapWithId(cell.MapId)))
            {
                return ActionMessageKeys.DisposalNeedsTrunk;
            }

            return TryGet(cell, TileLayer.FurnitureBase, out _) ? ActionMessageKeys.DisposalMachineThere : null;
        }

        /// <summary>
        /// The floor tile on <paramref name="cell"/> comes up and lies there, leaving bare plating. False when there is no
        /// floor tile that lifts.
        /// </summary>
        public static bool TryPopFloor(TileCoord cell)
        {
            if (!TryGet(cell, TileLayer.Turf, out PlacedTileObject turf)
                || turf.tileObjectSO.genericType != TileObjectGenericType.Floor)
            {
                return false;
            }

            string item = ConstructionFloorTiles.ItemFor(turf.NameString);
            if (item == null || !TryClear(cell, TileLayer.Turf, turf.Direction))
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
