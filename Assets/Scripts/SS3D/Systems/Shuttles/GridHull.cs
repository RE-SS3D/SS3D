using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// A grid's floor in its own coordinates: the plating on its map, and the solid deck of a grid built without tiles. A hole
    /// in the plating is no floor, but still lies within <see cref="Bounds"/>.
    /// </summary>
    public sealed class GridHull
    {
        private readonly Rect _solid;
        private TileMap _map;
        private Rect _bounds;
        private int _boundsVersion = -1;

        public GridHull(Rect solid)
        {
            _solid = solid;
            _bounds = solid;
        }

        /// <summary>The rectangle around all of the floor (x and z, metres).</summary>
        public Rect Bounds
        {
            get
            {
                if (_map != null && _map.StructureVersion != _boundsVersion)
                {
                    _boundsVersion = _map.StructureVersion;
                    _bounds = Measure();
                }

                return _bounds;
            }
        }

        public void SetMap(TileMap map)
        {
            _map = map;
            _boundsVersion = -1;
        }

        public bool HasFloor(Vector3 local) =>
            _solid.Contains(new Vector2(local.x, local.z)) || (_map != null && TileMapRegistry.HasFloor(_map, local));

        /// <summary>How far <paramref name="local"/> is from <see cref="Bounds"/> in the plane; 0 within (metres).</summary>
        public float DistanceTo(Vector3 local)
        {
            Rect bounds = Bounds;
            float x = Mathf.Max(bounds.xMin - local.x, 0f, local.x - bounds.xMax);
            float z = Mathf.Max(bounds.yMin - local.z, 0f, local.z - bounds.yMax);
            return new Vector2(x, z).magnitude;
        }

        private Rect Measure()
        {
            bool any = _solid.width > 0f;
            Rect bounds = _solid;
            foreach (TileChunk chunk in _map.GetAllChunks())
            {
                for (int x = 0; x < TileChunk.ChunkSize; x++)
                {
                    for (int y = 0; y < TileChunk.ChunkSize; y++)
                    {
                        Vector3 tile = chunk.GetWorldPosition(x, y);
                        if (!TileMapRegistry.HasFloor(_map, tile))
                        {
                            continue;
                        }

                        // A tile's position is its middle.
                        Rect cell = new(tile.x - 0.5f, tile.z - 0.5f, 1f, 1f);
                        bounds = any
                            ? Rect.MinMaxRect(Mathf.Min(bounds.xMin, cell.xMin), Mathf.Min(bounds.yMin, cell.yMin),
                                Mathf.Max(bounds.xMax, cell.xMax), Mathf.Max(bounds.yMax, cell.yMax))
                            : cell;
                        any = true;
                    }
                }
            }

            return bounds;
        }
    }
}
