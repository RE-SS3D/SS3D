using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>What stands beside a tile, one direction at a time: <see cref="TileMap.GetNeighbourPlacedObjects"/> without its array.</summary>
    public static class TileNeighbours
    {
        /// <summary>The object on <paramref name="layer"/> on the tile toward <paramref name="direction"/>, or null.</summary>
        public static PlacedTileObject Of(TileMap map, TileLayer layer, Vector3 worldPosition, Direction direction)
        {
            System.Tuple<int, int> step = TileHelper.ToCardinalVector(direction);
            Vector3 position = worldPosition + new Vector3(step.Item1, 0, step.Item2);
            if (map.GetChunk(position) == null)
            {
                return null;
            }

            map.TryGetTileLocation(layer, position, out ITileLocation location);
            location.TryGetPlacedObject(out PlacedTileObject placed, TileHelper.GetOpposite(direction));
            return placed;
        }
    }
}
