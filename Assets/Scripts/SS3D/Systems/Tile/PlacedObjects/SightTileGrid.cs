using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The square of <see cref="ClientSightTiles"/> round the viewer, asked for every frame. A station has thousands of walls,
    /// so they are gone over again only when one comes or goes, or the square moves to another tile; in between, only the doors
    /// are, as each can open or shut without a word. Owned by <c>VisionSubSystem</c>.
    /// </summary>
    public sealed class SightTileGrid
    {
        // One entry for every tile of every wall and door, side by side: following each object's references cost more
        // than all the sight worked out from them.
        private readonly List<(TileCoord Cell, SightTileKind Kind)> _walls = new();
        private readonly List<(TileCoord Cell, ClientSightTiles.Member Door)> _doors = new();

        // The doors in the square, by its entry.
        private readonly List<(int Index, ClientSightTiles.Member Door)> _doorsHere = new();
        private SightTileKind[] _wallKinds = Array.Empty<SightTileKind>();
        private TileCoord _origin;
        private int _changes = -1;

        /// <summary>
        /// Fills <paramref name="kinds"/>, a <paramref name="size"/> square whose entry 0 is the world tile
        /// <paramref name="origin"/>, with what each tile does to sight. A tile with more than one wall or door (a firelock
        /// around an airlock) takes the one that blocks most.
        /// </summary>
        public void Fill(SightTileKind[] kinds, int size, TileCoord origin)
        {
            bool changed = _changes != ClientSightTiles.Changes;
            if (changed)
                Gather();

            if (changed || _wallKinds.Length != kinds.Length || _origin != origin)
            {
                _origin = origin;
                if (_wallKinds.Length != kinds.Length)
                    _wallKinds = new SightTileKind[kinds.Length];
                else
                    Array.Clear(_wallKinds, 0, _wallKinds.Length);

                foreach ((TileCoord cell, SightTileKind kind) in _walls)
                {
                    if (TryGetIndex(size, origin, cell, out int index) && kind > _wallKinds[index])
                        _wallKinds[index] = kind;
                }

                _doorsHere.Clear();
                foreach ((TileCoord cell, ClientSightTiles.Member door) in _doors)
                {
                    if (TryGetIndex(size, origin, cell, out int index))
                        _doorsHere.Add((index, door));
                }
            }

            _wallKinds.CopyTo(kinds, 0);
            foreach ((int index, ClientSightTiles.Member door) in _doorsHere)
            {
                if (door.Placed == null)
                    continue;

                SightTileKind kind = door.Kind;
                if (kind > kinds[index])
                    kinds[index] = kind;
            }
        }

        private static bool TryGetIndex(int size, TileCoord origin, TileCoord cell, out int index)
        {
            int x = cell.Grid.x - origin.Grid.x;
            int y = cell.Grid.y - origin.Grid.y;
            index = x + (y * size);
            return cell.MapId == origin.MapId && x >= 0 && y >= 0 && x < size && y < size;
        }

        private void Gather()
        {
            _changes = ClientSightTiles.Changes;
            _walls.Clear();
            _doors.Clear();
            foreach (ClientSightTiles.Member member in ClientSightTiles.All)
            {
                PlacedTileObject placed = member.Placed;
                if (placed == null)
                    continue;

                TileObjectSo tile = placed.tileObjectSO;
                TileCoord tileCoord = new(placed.MapId, placed.WorldOrigin);
                if (tile.width == 1 && tile.height == 1)
                {
                    Add(tileCoord, member);
                    continue;
                }

                foreach (Vector2Int offset in placed.GridOffsetList)
                    Add(tileCoord.Offset(offset), member);
            }
        }

        private void Add(TileCoord cell, ClientSightTiles.Member member)
        {
            // A door's kind is asked for when the grid is filled; a wall's never changes.
            if (member.Door != null)
                _doors.Add((cell, member));
            else
                _walls.Add((cell, member.Kind));
        }
    }
}
