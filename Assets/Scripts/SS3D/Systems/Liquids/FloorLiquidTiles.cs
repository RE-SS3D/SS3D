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

        /// <summary>How fast the wind drives the liquid here, in 127ths of <see cref="FloorLiquidTiles.MostRun"/>.</summary>
        public sbyte RunX;
        public sbyte RunZ;
    }

    /// <summary>
    /// The liquid on the station's floor tiles, as the server keeps it: litres a tile, running to the tiles beside it like
    /// air through atmos's open edges. A tile keeps a film (<see cref="FilmLitres"/>) and gives what it holds over that to
    /// neighbours holding less over theirs, faster the bigger the difference, each edge at its own fixed pace so a pool
    /// spreads unevenly rather than in a plus. A tile with no floor takes what runs into it and keeps none. Wind drives all
    /// of it, the film too, from tile to tile downwind, so a pool near a breach streams out of it. Once every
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

        /// <summary>Seconds a step stands for.</summary>
        public const float StepSeconds = 0.2f;

        /// <summary>Metres per second: the fastest wind drives liquid.</summary>
        public const float MostRun = 2f;

        // Wind-driven liquid comes in this far from the middle, at the edge it crossed, and what runs against a wall
        // piles up this far from the middle.
        private const float BlownInset = 0.45f;
        private const float PiledInset = 0.35f;

        // Litres wind takes over an edge for each metre run, besides its share: the last of a pool goes too, in a moment
        // rather than ever more slowly.
        private const float LeastBlown = 0.25f;

        // A tile's liquid changing speed by less than this, in metres per second, isn't news.
        private const float SameRun = 0.04f;

        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly IFloorLiquidTerrain _terrain;
        private readonly float _flow;
        private readonly Dictionary<TileCoord, Tile> _tiles = new();
        private readonly HashSet<TileCoord> _awake = new();
        private readonly List<TileCoord> _order = new();
        private readonly List<TileCoord> _gone = new();
        private readonly Dictionary<TileCoord, float> _change = new();
        private readonly Dictionary<TileCoord, Arrival> _arrivals = new();
        private readonly HashSet<TileCoord> _blown = new();
        private readonly float _windFrom;
        private readonly float _windPull;

        private struct Tile
        {
            public float Litres;
            public float FloorY;
            public Vector2 Entry;

            // Bit per side: an open edge to a floor (liquid lies there), or to space (liquid falls away).
            public byte Floors;
            public byte Spills;
            public byte Quiet;

            // Metres per second the wind drives it at.
            public Vector2 Run;
        }

        // What ran into a tile in a step: where it first came in, and the litres the wind drove in and where, by litres.
        private struct Arrival
        {
            public float FloorY;
            public Vector2 First;
            public float BlownLitres;
            public Vector2 BlownAt;
        }

        /// <param name="windFrom">Wind slower than this, in metres per second, leaves liquid where it lies.</param>
        /// <param name="windPull">Metres per second liquid runs at in wind 1 m/s over that; it grows with the root of the wind.</param>
        public FloorLiquidTiles(IFloorLiquidTerrain terrain, float filmLitres, float flow, float windFrom = 0.4f, float windPull = 0.5f)
        {
            _windFrom = windFrom;
            _windPull = windPull;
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

        /// <summary>
        /// One step: every awake tile gives what it holds over its film to its lower neighbours, then wind drives a share of
        /// the rest on downwind. True if any changed.
        /// </summary>
        public bool Step()
        {
            bool changed = FeelWind();
            if (_awake.Count == 0)
            {
                return changed;
            }

            _order.Clear();
            _order.AddRange(_awake);
            _change.Clear();
            _arrivals.Clear();
            _blown.Clear();

            foreach (TileCoord coord in _order)
            {
                if (!_tiles.TryGetValue(coord, out Tile tile))
                {
                    continue;
                }

                float rest = tile.Litres;
                float head = tile.Litres - FilmLitres;
                for (int side = 0; side < 4 && head > 0f; side++)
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
                    rest -= flow;
                    if (!toFloor)
                    {
                        continue;
                    }

                    Add(next, flow);
                    if (!nextWet && !_arrivals.ContainsKey(next))
                    {
                        _arrivals[next] = new Arrival { FloorY = tile.FloorY, First = (Vector2)Sides[(side + 2) % 4] * EntryInset };
                    }
                }

                if (tile.Run != Vector2.zero)
                {
                    Blow(coord, tile, rest);
                }
            }

            foreach (KeyValuePair<TileCoord, float> change in _change)
            {
                TileCoord coord = change.Key;
                bool arrived = _arrivals.TryGetValue(coord, out Arrival arrival);
                if (!_tiles.TryGetValue(coord, out Tile tile))
                {
                    tile = NewTile(coord, arrival.FloorY, arrival.BlownLitres > 0f ? arrival.BlownAt / arrival.BlownLitres : arrival.First);
                }
                else if (arrived && arrival.BlownLitres > 0f)
                {
                    // It lies between what was there and what the wind brought.
                    tile.Entry = (tile.Entry * tile.Litres + arrival.BlownAt) / (tile.Litres + arrival.BlownLitres);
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

                // Wind may drive as much into a tile as out of it.
                if (_blown.Contains(coord))
                {
                    changed = true;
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
                    RunX = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Run.x / MostRun, -1f, 1f) * 127f),
                    RunZ = (sbyte)Mathf.RoundToInt(Mathf.Clamp(tile.Run.y / MostRun, -1f, 1f) * 127f),
                };
            }

            return snapshot;
        }

        private Tile NewTile(TileCoord coord, float floorY, Vector2 entry)
        {
            (byte floors, byte spills) = Edges(coord);
            return new Tile { FloorY = floorY, Entry = entry, Floors = floors, Spills = spills, Run = RunAt(coord) };
        }

        // How fast the wind over a tile drives liquid: none in a breeze, and never over MostRun.
        private Vector2 RunAt(TileCoord coord)
        {
            Vector2 wind = _terrain.WindAt(coord);
            float speed = wind.magnitude;
            return speed <= _windFrom ? Vector2.zero : wind / speed * Mathf.Min(Mathf.Sqrt(speed - _windFrom) * _windPull, MostRun);
        }

        // The wind over every wet tile, sleeping ones too: one whose wind rose, fell or turned wakes. True if any did.
        private bool FeelWind()
        {
            bool changed = false;
            _order.Clear();
            _order.AddRange(_tiles.Keys);
            foreach (TileCoord coord in _order)
            {
                Tile tile = _tiles[coord];
                Vector2 run = RunAt(coord);
                if (run == tile.Run || (run != Vector2.zero && (run - tile.Run).sqrMagnitude < SameRun * SameRun))
                {
                    continue;
                }

                tile.Run = run;
                tile.Quiet = 0;
                _tiles[coord] = tile;
                _awake.Add(coord);
                changed = true;
            }

            return changed;
        }

        // Wind drives a share of a tile's liquid over its downwind edges, and slides what stays toward them. It piles up
        // against an edge that is shut.
        private void Blow(TileCoord coord, Tile tile, float rest)
        {
            float left = rest;
            Vector2 at = tile.Entry + tile.Run * StepSeconds;
            for (int side = 0; side < 4; side++)
            {
                Vector2 toward = Sides[side];
                float along = Vector2.Dot(tile.Run, toward);
                if (along <= 0f)
                {
                    continue;
                }

                int bit = 1 << side;
                bool toFloor = (tile.Floors & bit) != 0;
                if (!toFloor && (tile.Spills & bit) == 0)
                {
                    float most = Mathf.Max(PiledInset, Vector2.Dot(tile.Entry, toward));
                    at -= toward * Mathf.Max(Vector2.Dot(at, toward) - most, 0f);
                    continue;
                }

                TileCoord next = Beside(coord, side);
                float run = along * StepSeconds;
                float flow = Mathf.Min(rest * Mathf.Min(run * Pace(coord, next), 0.45f) + LeastBlown * run, left);
                bool nextWet = _tiles.ContainsKey(next);
                if (flow <= 0f || (toFloor && !nextWet && flow < DryLitres))
                {
                    continue;
                }

                Add(coord, -flow);
                left -= flow;
                if (flow > StillLitres)
                {
                    _blown.Add(coord);
                }

                if (!toFloor)
                {
                    continue;
                }

                // It comes in at the edge, in line with where it lay.
                Vector2 across = new(Mathf.Abs(toward.y), Mathf.Abs(toward.x));
                Vector2 arriveAt = -toward * BlownInset + tile.Entry * across;
                Add(next, flow);
                if (!_arrivals.TryGetValue(next, out Arrival arrival))
                {
                    arrival = new Arrival { FloorY = tile.FloorY, First = arriveAt };
                }

                arrival.BlownLitres += flow;
                arrival.BlownAt += arriveAt * flow;
                _arrivals[next] = arrival;
            }

            at = new Vector2(Mathf.Clamp(at.x, -0.5f, 0.5f), Mathf.Clamp(at.y, -0.5f, 0.5f));
            if ((at - tile.Entry).sqrMagnitude < 1e-6f)
            {
                return;
            }

            tile.Entry = at;
            _tiles[coord] = tile;
            _blown.Add(coord);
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
