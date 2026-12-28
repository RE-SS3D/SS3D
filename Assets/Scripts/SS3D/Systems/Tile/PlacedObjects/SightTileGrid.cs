using System;
using System.Collections.Generic;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The square of <see cref="ClientSightTiles"/> round the viewer, asked for every frame. A station has thousands of walls,
    /// so they are gone over again only when one comes or goes, or the square moves to another tile; in between, only the doors
    /// are, as each can open or shut without a word. The square lies along the viewer's own map; the walls of another map, turned
    /// as it may be, are put on the tiles they lie over. Owned by <c>VisionSubSystem</c>.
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

        // Where each map lay from the viewer's when the walls were last gone over.
        private readonly List<(int Map, Vector3 At, float Turn)> _places = new();
        private readonly List<Vector2Int> _covered = new();
        private int _changes = -1;

        /// <summary>
        /// Fills <paramref name="kinds"/>, a <paramref name="size"/> square whose entry 0 is the tile
        /// <paramref name="origin"/>, with what each tile does to sight. A tile with more than one wall or door (a firelock
        /// around an airlock) takes the one that blocks most.
        /// </summary>
        public void Fill(SightTileKind[] kinds, int size, TileCoord origin)
        {
            bool changed = _changes != ClientSightTiles.Changes;
            if (changed)
                Gather();

            // Asked first: the walls below are placed by its answer.
            bool moved = HaveMapsMoved(origin.MapId);
            if (changed || moved || _wallKinds.Length != kinds.Length || _origin != origin)
            {
                _origin = origin;
                if (_wallKinds.Length != kinds.Length)
                    _wallKinds = new SightTileKind[kinds.Length];
                else
                    Array.Clear(_wallKinds, 0, _wallKinds.Length);

                foreach ((TileCoord cell, SightTileKind kind) in _walls)
                {
                    FindCovered(size, origin, cell);
                    foreach (Vector2Int at in _covered)
                    {
                        if (TryGetIndex(size, at, out int index) && kind > _wallKinds[index])
                            _wallKinds[index] = kind;
                    }
                }

                _doorsHere.Clear();
                foreach ((TileCoord cell, ClientSightTiles.Member door) in _doors)
                {
                    FindCovered(size, origin, cell);
                    foreach (Vector2Int at in _covered)
                    {
                        if (TryGetIndex(size, at, out int index))
                            _doorsHere.Add((index, door));
                    }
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

        /// <summary>
        /// Adds the tiles whose middle lies on a tile of another map: its middle is at <paramref name="centre"/> and it is
        /// turned <paramref name="turn"/> degrees. A row of its walls leaves no gap to walk or look through.
        /// </summary>
        public static void Cover(Vector2 centre, float turn, List<Vector2Int> tiles)
        {
            // A little over, so a middle right on the edge between two walls isn't on neither.
            const float half = 0.5001f;
            float cos = Mathf.Cos(turn * Mathf.Deg2Rad);
            float sin = Mathf.Sin(turn * Mathf.Deg2Rad);
            Vector2Int nearest = Vector2Int.RoundToInt(centre);
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    Vector2Int tile = nearest + new Vector2Int(x, y);
                    Vector2 from = tile - centre;
                    if (Mathf.Abs((from.x * cos) - (from.y * sin)) <= half && Mathf.Abs((from.x * sin) + (from.y * cos)) <= half)
                        tiles.Add(tile);
                }
            }
        }

        private static bool TryGetIndex(int size, Vector2Int at, out int index)
        {
            index = at.x + (at.y * size);
            return at.x >= 0 && at.y >= 0 && at.x < size && at.y < size;
        }

        /// <summary>The tiles of the square that <paramref name="cell"/> lies on, some maybe outside it.</summary>
        private void FindCovered(int size, TileCoord origin, TileCoord cell)
        {
            _covered.Clear();
            if (cell.MapId == origin.MapId)
            {
                _covered.Add(cell.Grid - origin.Grid);
                return;
            }

            foreach ((int map, Vector3 at, float turn) in _places)
            {
                if (map != cell.MapId)
                    continue;

                Vector3 centre = at + (Quaternion.Euler(0f, turn, 0f) * cell.Centre);
                Vector2 inSquare = new(centre.x - origin.Grid.x, centre.z - origin.Grid.y);
                if (inSquare.x > -1f && inSquare.y > -1f && inSquare.x < size && inSquare.y < size)
                    Cover(inSquare, turn, _covered);
                return;
            }
        }

        private bool HaveMapsMoved(int viewersMap)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles))
                return false;

            MapFrame own = TileMaps.FrameOf(viewersMap);
            int count = 0;
            bool moved = false;
            foreach (TileMap map in tiles.Maps.All)
            {
                var place = (map.MapId, own.ToMap(map.Frame.ToWorld(Vector3.zero)), own.HeadingToMap(map.Frame.Heading));
                if (count == _places.Count)
                    _places.Add(default);

                moved |= !_places[count].Equals(place);
                _places[count++] = place;
            }

            moved |= count != _places.Count;
            _places.RemoveRange(count, _places.Count - count);
            return moved;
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
