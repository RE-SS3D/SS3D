using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>One wet tile as the server sends it (<see cref="FloorLiquidSubSystem"/>).</summary>
    public struct FloorLiquidTileSnapshot
    {
        public Vector2Int Tile;
        public float Litres;

        /// <summary>Metres: the floor the liquid lies on.</summary>
        public float FloorY;

        /// <summary>Where the liquid came into the tile, from its middle, in 127ths of half a metre.</summary>
        public sbyte EntryX;
        public sbyte EntryZ;

        /// <summary>Bit per side (0 +Z, 1 +X, 2 −Z, 3 −X): liquid here may reach the floor tile that way.</summary>
        public byte Open;
    }

    /// <summary>
    /// The liquid on the station's floor tiles, as the server keeps it: litres a tile, running to the tiles beside it like
    /// air through atmos's open edges. A tile keeps a film (<see cref="FilmLitres"/>) and gives what it holds over that to
    /// neighbours holding less over theirs, faster the bigger the difference, each edge at its own fixed pace so a pool
    /// spreads unevenly rather than in a plus. A tile with no floor takes what runs into it and keeps none. Once every
    /// wet tile is down to its film nothing moves, and quiet tiles cost nothing until liquid is poured on them, a neighbour
    /// runs into them, or a door or wall beside them changes (<see cref="Recheck"/>).
    /// </summary>
    public sealed class FloorLiquidTiles
    {
        /// <summary>A tile with less than this is dry, and liquid this little doesn't start a new tile.</summary>
        public const float DryLitres = 0.01f;

        // A tile that changes less than this in a step is quiet; quiet this many steps in a row, it sleeps.
        private const float StillLitres = 0.0005f;
        private const int QuietSteps = 5;

        // Where liquid that runs in comes to lie: this far from the tile's middle toward the side it came from.
        private const float EntryInset = 0.3f;

        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly IFloorLiquidTerrain _terrain;
        private readonly float _flow;
        private readonly Dictionary<TileCoord, Tile> _tiles = new();
        private readonly HashSet<TileCoord> _awake = new();
        private readonly List<TileCoord> _order = new();
        private readonly List<TileCoord> _gone = new();
        private readonly Dictionary<TileCoord, float> _change = new();
        private readonly Dictionary<TileCoord, (float FloorY, int Side)> _arrivals = new();

        private struct Tile
        {
            public float Litres;
            public float FloorY;
            public Vector2 Entry;

            // Bit per side: an open edge to a floor (liquid lies there), or to space (liquid falls away).
            public byte Floors;
            public byte Spills;
            public byte Quiet;
        }

        public FloorLiquidTiles(IFloorLiquidTerrain terrain, float filmLitres, float flow)
        {
            _terrain = terrain;
            FilmLitres = Mathf.Max(filmLitres, DryLitres);
            _flow = Mathf.Clamp(flow, 0f, 0.16f);
        }

        public float FilmLitres { get; }

        public int Count => _tiles.Count;

        public bool IsSettled => _awake.Count == 0;

        public float TotalLitres
        {
            get
            {
                float total = 0f;
                foreach (Tile tile in _tiles.Values)
                {
                    total += tile.Litres;
                }

                return total;
            }
        }

        public static TileCoord Beside(TileCoord tile, int side)
        {
            Vector2Int step = Sides[side];
            return new TileCoord(tile.MapId, tile.Grid + step);
        }

        /// <summary>How readily liquid crosses the edge between two tiles: fixed per edge, 0.5 to 1.5.</summary>
        public static float Pace(TileCoord a, TileCoord b)
        {
            if (a.Grid.x > b.Grid.x || (a.Grid.x == b.Grid.x && a.Grid.y > b.Grid.y))
            {
                (a, b) = (b, a);
            }

            uint hash = (uint)a.Grid.x * 73856093u ^ (uint)a.Grid.y * 19349663u ^ (uint)b.Grid.x * 83492791u
                        ^ (uint)b.Grid.y * 2654435761u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            return 0.5f + (hash % 1001u) / 1000f;
        }

        public float LitresAt(TileCoord tile)
        {
            return _tiles.TryGetValue(tile, out Tile wet) ? wet.Litres : 0f;
        }

        /// <summary>
        /// Puts <paramref name="litres"/> on a floor tile, lying round <paramref name="at"/> (metres from the tile's middle).
        /// False where there is no floor to hold it.
        /// </summary>
        public bool Pour(TileCoord tile, Vector2 at, float floorY, float litres)
        {
            if (litres < DryLitres || _terrain.KindAt(tile) != FloorLiquidTileKind.Floor)
            {
                return false;
            }

            at = new Vector2(Mathf.Clamp(at.x, -0.45f, 0.45f), Mathf.Clamp(at.y, -0.45f, 0.45f));
            if (_tiles.TryGetValue(tile, out Tile wet))
            {
                // It lies between where the old and the new liquid went in, by how much of each there is.
                wet.Entry = (wet.Entry * wet.Litres + at * litres) / (wet.Litres + litres);
                wet.Litres += litres;
            }
            else
            {
                wet = NewTile(tile, floorY, at);
                wet.Litres = litres;
            }

            wet.Quiet = 0;
            _tiles[tile] = wet;
            WakeAround(tile);
            return true;
        }

        /// <summary>One step: every awake tile gives what it holds over its film to its lower neighbours. True if any changed.</summary>
        public bool Step()
        {
            if (_awake.Count == 0)
            {
                return false;
            }

            _order.Clear();
            _order.AddRange(_awake);
            _change.Clear();
            _arrivals.Clear();

            foreach (TileCoord coord in _order)
            {
                if (!_tiles.TryGetValue(coord, out Tile tile))
                {
                    continue;
                }

                float head = tile.Litres - FilmLitres;
                if (head <= 0f)
                {
                    continue;
                }

                for (int side = 0; side < 4; side++)
                {
                    int bit = 1 << side;
                    bool toFloor = (tile.Floors & bit) != 0;
                    if (!toFloor && (tile.Spills & bit) == 0)
                    {
                        continue;
                    }

                    TileCoord next = Beside(coord, side);
                    bool nextWet = _tiles.TryGetValue(next, out Tile other);
                    float nextHead = toFloor && nextWet ? Mathf.Max(other.Litres - FilmLitres, 0f) : 0f;
                    float flow = _flow * Pace(coord, next) * (head - nextHead);

                    // Too little to wet a dry tile: it stays where it is, and the tile can settle.
                    if (flow <= 0f || (toFloor && !nextWet && flow < DryLitres))
                    {
                        continue;
                    }

                    Add(coord, -flow);
                    if (!toFloor)
                    {
                        continue;
                    }

                    Add(next, flow);
                    if (!nextWet && !_arrivals.ContainsKey(next))
                    {
                        _arrivals[next] = (tile.FloorY, (side + 2) % 4);
                    }
                }
            }

            bool changed = false;
            foreach (KeyValuePair<TileCoord, float> change in _change)
            {
                TileCoord coord = change.Key;
                if (!_tiles.TryGetValue(coord, out Tile tile))
                {
                    (float floorY, int fromSide) = _arrivals[coord];
                    Vector2 entry = (Vector2)Sides[fromSide] * EntryInset;
                    tile = NewTile(coord, floorY, entry);
                }

                tile.Litres += change.Value;
                bool moved = Mathf.Abs(change.Value) > StillLitres;
                if (moved)
                {
                    tile.Quiet = 0;
                    changed = true;
                }

                _tiles[coord] = tile;
                if (moved)
                {
                    WakeAround(coord);
                }
            }

            // Quiet tiles sleep; dried-up ones go.
            _gone.Clear();
            foreach (TileCoord coord in _order)
            {
                if (!_tiles.TryGetValue(coord, out Tile tile))
                {
                    _awake.Remove(coord);
                    continue;
                }

                if (tile.Litres < DryLitres)
                {
                    _gone.Add(coord);
                    continue;
                }

                if (_change.TryGetValue(coord, out float delta) && Mathf.Abs(delta) > StillLitres)
                {
                    continue;
                }

                tile.Quiet++;
                _tiles[coord] = tile;
                if (tile.Quiet >= QuietSteps)
                {
                    _awake.Remove(coord);
                }
            }

            foreach (TileCoord coord in _gone)
            {
                _tiles.Remove(coord);
                _awake.Remove(coord);
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Looks at every wet tile's floor and edges again (a door shut or opened, a wall built or knocked down, a floor
        /// torn up): liquid on a tile that lost its floor is gone, and a tile whose edges changed wakes. True if any changed.
        /// </summary>
        public bool Recheck()
        {
            bool changed = false;
            _order.Clear();
            _order.AddRange(_tiles.Keys);
            foreach (TileCoord coord in _order)
            {
                Tile tile = _tiles[coord];
                if (_terrain.KindAt(coord) != FloorLiquidTileKind.Floor)
                {
                    _tiles.Remove(coord);
                    _awake.Remove(coord);
                    WakeAround(coord);
                    changed = true;
                    continue;
                }

                (byte floors, byte spills) = Edges(coord);
                if (floors == tile.Floors && spills == tile.Spills)
                {
                    continue;
                }

                tile.Floors = floors;
                tile.Spills = spills;
                tile.Quiet = 0;
                _tiles[coord] = tile;
                WakeAround(coord);
                changed = true;
            }

            return changed;
        }

        public void Clear()
        {
            _tiles.Clear();
            _awake.Clear();
        }

        public FloorLiquidTileSnapshot[] Snapshot()
        {
            FloorLiquidTileSnapshot[] snapshot = new FloorLiquidTileSnapshot[_tiles.Count];
            int i = 0;
            foreach (KeyValuePair<TileCoord, Tile> pair in _tiles)
            {
                Tile tile = pair.Value;
                snapshot[i++] = new FloorLiquidTileSnapshot
                {
                    Tile = pair.Key.Grid,
                    Litres = tile.Litres,
                    FloorY = tile.FloorY,
                    EntryX = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Entry.x * 2f, -1f, 1f) * 127f),
                    EntryZ = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Entry.y * 2f, -1f, 1f) * 127f),
                    Open = tile.Floors,
                };
            }

            return snapshot;
        }

        private Tile NewTile(TileCoord coord, float floorY, Vector2 entry)
        {
            (byte floors, byte spills) = Edges(coord);
            return new Tile { FloorY = floorY, Entry = entry, Floors = floors, Spills = spills };
        }

        private (byte Floors, byte Spills) Edges(TileCoord coord)
        {
            byte floors = 0;
            byte spills = 0;
            for (int side = 0; side < 4; side++)
            {
                if (!_terrain.IsOpen(coord, side))
                {
                    continue;
                }

                FloorLiquidTileKind next = _terrain.KindAt(Beside(coord, side));
                if (next == FloorLiquidTileKind.Floor)
                {
                    floors |= (byte)(1 << side);
                }
                else if (next == FloorLiquidTileKind.Space)
                {
                    spills |= (byte)(1 << side);
                }
            }

            return (floors, spills);
        }

        private void Add(TileCoord coord, float litres)
        {
            _change[coord] = _change.TryGetValue(coord, out float sum) ? sum + litres : litres;
        }

        private void WakeAround(TileCoord coord)
        {
            if (_tiles.ContainsKey(coord))
            {
                _awake.Add(coord);
            }

            for (int side = 0; side < 4; side++)
            {
                TileCoord next = Beside(coord, side);
                if (_tiles.ContainsKey(next))
                {
                    _awake.Add(next);
                }
            }
        }
    }
}
