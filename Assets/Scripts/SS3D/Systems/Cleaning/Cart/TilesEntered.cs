using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// The floor tiles something comes onto as it moves (cleaning.md §4a): /tg/'s <c>COMSIG_MOVABLE_MOVED</c>, where a thing is
    /// always on one tile. Here it may stand between two, and then it is on both.
    /// </summary>
    public sealed class TilesEntered
    {
        /// <summary>This near a seam (m) it is on both sides of it.</summary>
        public const float SeamReach = 0.15f;

        private readonly List<TileCoord> _on = new();
        private readonly List<TileCoord> _now = new();
        private readonly List<TileCoord> _entered = new();

        /// <summary>It isn't followed any more: where it is next seen is where it starts.</summary>
        public void Forget() => _on.Clear();

        /// <summary>It is at <paramref name="position"/> of a map now. Gives the tiles it wasn't on before; none for where it starts. The list is reused by the next call.</summary>
        public IReadOnlyList<TileCoord> MoveTo(Vector3 position, int mapId = TileMapRegistry.StationId)
        {
            _now.Clear();
            _entered.Clear();
            int right = Mathf.RoundToInt(position.x + SeamReach);
            int ahead = Mathf.RoundToInt(position.z + SeamReach);
            for (int x = Mathf.RoundToInt(position.x - SeamReach); x <= right; x++)
            {
                for (int z = Mathf.RoundToInt(position.z - SeamReach); z <= ahead; z++)
                {
                    TileCoord tile = new(mapId, new Vector2Int(x, z));
                    _now.Add(tile);
                    if (_on.Count > 0 && !_on.Contains(tile))
                    {
                        _entered.Add(tile);
                    }
                }
            }

            _on.Clear();
            _on.AddRange(_now);
            return _entered;
        }
    }
}
