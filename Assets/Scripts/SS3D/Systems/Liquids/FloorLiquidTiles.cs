using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquid on the station's floor tiles, as the server keeps it: a mix a tile (<see cref="FloorLiquidMix"/>), running
    /// to the tiles beside it like air through atmos's open edges. A tile keeps a film, as thick as its mix lies, and gives
    /// what it holds over that to neighbours holding less over theirs, faster the bigger the difference and the thinner the
    /// liquid, each edge at its own fixed pace so a pool spreads unevenly rather than in a plus, and through the gap where two
    /// walls meet only corner to corner (<see cref="FloorLiquidEdges.Of"/>). What runs on is the tile's
    /// mix, so water carries the blood in it. A tile with no floor takes what runs into it and keeps none. Wind drives all
    /// of it, the film too, from tile to tile downwind, so a pool near a breach streams out of it. Once every wet tile is
    /// down to its film nothing moves, and quiet tiles cost nothing until liquid is poured on them, a neighbour runs into
    /// them, or a door or wall beside them changes (<see cref="Recheck"/>). Left lying, some kinds dry up and some dry where
    /// they lie (<see cref="Age"/>); what has dried runs nowhere.
    /// <para>
    /// The tiles are cells of a grid (<see cref="Grid"/>, atmos's index on the server: 2026-12_matter-model.md, Decision 46),
    /// kept in native arrays (<see cref="FloorLiquidStore"/>); every call here takes a tile and finds its cell. With no grid
    /// nothing can be poured and nothing steps. A tile with no cell is space to liquid running toward it. Owns native
    /// memory: dispose it.
    /// </para>
    /// </summary>
    public sealed class FloorLiquidTiles : IDisposable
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

        // The biggest share of a difference that may cross an edge in a step: over it a tile can give more than it holds.
        private const float MostFlow = 0.16f;

        // Wind-driven liquid comes in this far from the middle, at the edge it crossed, and what runs against a wall
        // piles up this far from the middle.
        private const float BlownInset = 0.45f;
        private const float PiledInset = 0.35f;

        // Litres wind takes over an edge for each metre run, besides its share: the last of a pool goes too, in a moment
        // rather than ever more slowly.
        private const float LeastBlown = 0.25f;

        // A tile's liquid changing speed by less than this, in metres per second, isn't news.
        private const float SameRun = 0.04f;

        // What dries up loses a share of itself, at most of a full film (it dries off its surface, so a deep pool lasts: owner,
        // 2026-12-13, a flood was half gone in 40 s), and this share of a full film besides, so the last of it goes too. The
        // rate is such that a full film takes its DrySeconds.
        private const float LeastDrying = 0.15f;
        private static readonly float DryTimes = Mathf.Log(1f + 1f / LeastDrying);

        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly IFloorLiquidTerrain _terrain;
        private readonly IReadOnlyList<FloorLiquidTraits> _kinds;
        private readonly float _filmLitres;
        private readonly float _flow;
        private readonly FloorLiquidStore _store = new();
        private readonly FloorLiquidSync _sync = new();
        private readonly List<int> _order = new();
        private readonly List<int> _gone = new();
        private readonly Dictionary<int, FloorLiquidChange> _changes = new();
        private readonly HashSet<int> _blown = new();
        private readonly float _windFrom;
        private readonly float _windPull;

        /// <param name="grid">The cells the tiles are on; null until there is one (<see cref="Grid"/>).</param>
        /// <param name="kinds">Each kind's traits, by its byte (<see cref="FloorLiquidKinds.Traits"/>).</param>
        /// <param name="filmLitres">Litres a tile keeps of a liquid one thick.</param>
        /// <param name="flow">Share of a difference that crosses an edge in a step, of a liquid that flows at one.</param>
        /// <param name="windFrom">Wind slower than this, in metres per second, leaves liquid where it lies.</param>
        /// <param name="windPull">Metres per second liquid runs at in wind 1 m/s over that; it grows with the root of the wind.</param>
        public FloorLiquidTiles(IFloorLiquidTerrain terrain, IFloorLiquidGrid grid, IReadOnlyList<FloorLiquidTraits> kinds,
            float filmLitres, float flow, float windFrom = 0.4f, float windPull = 0.5f)
        {
            _windFrom = windFrom;
            _windPull = windPull;
            _terrain = terrain;
            Grid = grid;
            _kinds = kinds;
            _filmLitres = Mathf.Max(filmLitres, DryLitres);
            _flow = Mathf.Clamp(flow, 0f, MostFlow);
        }

        /// <summary>
        /// The cells the tiles are on. Set it whenever it may have changed: a grid that grew keeps every tile where it was, and
        /// one from a new source (a new atmos simulation) takes them over by tile and drops those it has no cell for.
        /// </summary>
        public IFloorLiquidGrid Grid { get; set; }

        public int Count => _store.WetCount;

        /// <summary>What heat makes of the liquid (<see cref="FloorLiquidHeat"/>): what is frozen stays put.</summary>
        public IFloorLiquidHeat Heat { get; set; }

        public bool IsSettled => _store.Awake.Length == 0;

        public float TotalLitres
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < _store.Wet.Length; i++)
                {
                    total += _store.Cells[_store.Wet[i]].Litres;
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
            return TryWet(tile, out int cell) ? _store.Cells[cell].Litres : 0f;
        }

        /// <summary>Whether liquid can lie on a tile: one with a floor, and no wall on it.</summary>
        public bool HasFloor(TileCoord tile)
        {
            return _terrain.KindAt(tile) == FloorLiquidTileKind.Floor;
        }

        public FloorLiquidMix MixAt(TileCoord tile)
        {
            return TryWet(tile, out int cell) ? _store.Cells[cell].Mix : default;
        }

        /// <summary>How the liquid on a tile lies (<see cref="FloorLiquidMound"/>). False if the tile is dry.</summary>
        public bool TryGetPool(TileCoord tile, out FloorLiquidPool pool)
        {
            bool isWet = TryWet(tile, out int cell);
            FloorLiquidCell wet = isWet ? _store.Cells[cell] : default;
            pool = isWet
                ? new FloorLiquidPool(wet.Mix, wet.Litres, wet.Film / _filmLitres, wet.Entry, wet.FloorY, wet.Dryness, wet.Floors)
                : default;
            return isWet;
        }

        /// <summary>Litres of a tile's liquid that are frozen (<see cref="FloorLiquidHeat"/>); set them with <see cref="Freeze"/>.</summary>
        public float FrozenAt(TileCoord tile) => TryWet(tile, out int cell) ? _store.Cells[cell].Frozen : 0f;

        /// <summary>Heat froze or thawed a wet tile: this many of its litres are frozen now, and stay where they lie.</summary>
        public void Freeze(TileCoord tile, float litres)
        {
            if (TryWet(tile, out int cell))
            {
                FloorLiquidCell wet = _store.Cells[cell];
                wet.Frozen = Mathf.Max(litres, 0f);
                _store.SetCell(cell, wet);
            }
        }

        /// <summary>How far what stains on a tile has dried: 0 wet, 1 dry.</summary>
        public float DrynessAt(TileCoord tile)
        {
            return TryWet(tile, out int cell) ? _store.Cells[cell].Dryness : 0f;
        }

        /// <summary>
        /// Puts <paramref name="mix"/> on a floor tile, lying round <paramref name="at"/> (metres from the tile's middle).
        /// False where there is no floor to hold it, or no cell. A shut door holds none: it lands on the floor on the side it
        /// fell toward.
        /// </summary>
        public bool Pour(TileCoord tile, Vector2 at, float floorY, in FloorLiquidMix mix)
        {
            float litres = mix.Total;
            if (litres < DryLitres || _terrain.KindAt(tile) != FloorLiquidTileKind.Floor || !TryCell(tile, out int cell))
            {
                return false;
            }

            if (FloorLiquidEdges.IsShutAllRound(_terrain, tile))
            {
                int side = FloorLiquidEdges.OutOfDoor(_terrain, tile, at);
                return side >= 0 && Pour(Beside(tile, side), at - (Vector2)Sides[side], floorY, mix);
            }

            at = new Vector2(Mathf.Clamp(at.x, -0.45f, 0.45f), Mathf.Clamp(at.y, -0.45f, 0.45f));
            FloorLiquidCell wet;
            if (_store.IsWet(cell))
            {
                // It lies between where the old and the new liquid went in, and is as wet, by how much of each there is.
                wet = _store.Cells[cell];
                float share = litres / (wet.Litres + litres);
                wet.Entry = Vector2.Lerp(wet.Entry, at, share);
                wet.Dryness *= 1f - share;
            }
            else
            {
                wet = NewTile(cell, floorY, at);
            }

            wet.Mix.Add(mix);
            Measure(ref wet);
            wet.Quiet = 0;
            Store(cell, wet);
            WakeAround(cell);
            return true;
        }

        /// <summary>Takes all the liquid off a tile (it is mopped); a deeper pool beside it runs in again. False if it was dry.</summary>
        public bool Take(TileCoord tile)
        {
            if (!TryWet(tile, out int cell))
            {
                return false;
            }

            Remove(cell);
            WakeAround(cell);
            return true;
        }

        /// <summary>
        /// Takes up to <paramref name="litres"/> of what is still wet on a tile, in the share it's mixed (scooped up into a
        /// container); what has dried or frozen stays. Nothing if the tile holds nothing wet. Only the dried litres go back
        /// into <see cref="FloorLiquidCell.Dryness"/>: the ice (<see cref="FrozenAt"/>) melts back to liquid, where counted as
        /// dried it would have stayed a stain for good once it thawed.
        /// </summary>
        public FloorLiquidMix Scoop(TileCoord tile, float litres)
        {
            if (!TryWet(tile, out int cell))
            {
                return default;
            }

            FloorLiquidCell wet = _store.Cells[cell];
            float held = wet.Litres * (1f - Loose(wet));
            float taken = Mathf.Min(litres, wet.Litres - held);
            if (taken < DryLitres)
            {
                return default;
            }

            FloorLiquidMix scooped = wet.Mix.Share(taken);
            float left = wet.Litres - taken;
            if (left < DryLitres)
            {
                Remove(cell);
            }
            else
            {
                wet.Mix = wet.Mix.Share(left);
                wet.Dryness = Mathf.Clamp01(wet.Litres * wet.Dryness / left);
                Measure(ref wet);
                wet.Quiet = 0;
                Store(cell, wet);
            }

            WakeAround(cell);
            return scooped;
        }

        /// <summary>
        /// One step: every awake tile gives what it holds over its film to its lower neighbours, then wind drives a share of
        /// the rest on downwind. True if any changed. <paramref name="extra"/> is a further spread in the same step, for a lot
        /// of liquid running: no wind, and no tile falls asleep for it.
        /// </summary>
        public bool Step(bool extra = false)
        {
            if (!SyncGrid())
            {
                return false;
            }

            bool changed = !extra && FeelWind();
            if (_store.Awake.Length == 0)
            {
                return changed;
            }

            _order.Clear();
            for (int i = 0; i < _store.Awake.Length; i++)
            {
                _order.Add(_store.Awake[i]);
            }

            _changes.Clear();
            _blown.Clear();

            foreach (int cell in _order)
            {
                FloorLiquidCell tile = _store.Cells[cell];
                float rest = Spread(cell, tile);
                if (tile.Run != Vector2.zero && !extra)
                {
                    Blow(cell, tile, rest);
                }
            }

            foreach (KeyValuePair<int, FloorLiquidChange> change in _changes)
            {
                changed |= Apply(change.Key, change.Value);
            }

            return extra ? changed : Rest() || changed;
        }

        /// <summary>
        /// Lets <paramref name="seconds"/> of drying pass over every wet tile, asleep or not: what dries up goes, and what
        /// stains dries where it lies, though not while something that stays wet lies with it.
        /// </summary>
        public void Age(float seconds)
        {
            _store.CopyWet(_order);
            foreach (int cell in _order)
            {
                FloorLiquidCell tile = _store.Cells[cell];
                float litres = tile.Litres;
                float stains = 0f;
                float drying = 0f;
                bool dried = false;
                for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
                {
                    int kind = tile.Mix.Kinds[slot];
                    float held = tile.Mix.Litres[slot];
                    if (kind == 0 || held <= 0f)
                    {
                        continue;
                    }

                    FloorLiquidTraits traits = _kinds[kind];
                    if (traits.Drying == FloorLiquidDrying.Stains)
                    {
                        stains += held;
                        drying += held / litres * seconds / traits.DrySeconds;
                    }
                    else if (traits.Drying == FloorLiquidDrying.DriesUp)
                    {
                        float film = traits.Thickness * _filmLitres;
                        float lost = (Mathf.Min(litres, film) + LeastDrying * film) * held / litres * DryTimes * seconds / traits.DrySeconds;
                        tile.Mix.Litres[slot] = Mathf.Max(held - lost, 0f);
                        dried = true;
                    }
                }

                float most = stains / litres;
                float dryness = Mathf.Max(tile.Dryness, Mathf.Min(tile.Dryness + drying, most));
                if (!dried && dryness == tile.Dryness)
                {
                    continue;
                }

                tile.Dryness = dryness;
                Measure(ref tile);
                if (tile.Litres < DryLitres)
                {
                    Remove(cell);
                    continue;
                }

                Store(cell, tile);
            }
        }

        /// <summary>
        /// Looks at every wet tile's floor and edges again (a door shut or opened, a wall built or knocked down, a floor
        /// torn up): liquid on a tile that lost its floor is gone, and a tile whose edges changed wakes. True if any changed.
        /// </summary>
        public bool Recheck()
        {
            if (!SyncGrid())
            {
                return false;
            }

            bool changed = false;
            _store.CopyWet(_order);
            foreach (int cell in _order)
            {
                if (!_store.IsWet(cell))
                {
                    // A door squeezed out beside it made it part of a pour.
                    continue;
                }

                FloorLiquidCell tile = _store.Cells[cell];
                TileCoord coord = Coord(cell);
                if (_terrain.KindAt(coord) != FloorLiquidTileKind.Floor)
                {
                    Remove(cell);
                    WakeAround(cell);
                    changed = true;
                    continue;
                }

                (byte floors, byte spills, byte solids, byte pinches) = FloorLiquidEdges.Of(_terrain, coord);
                if (floors == tile.Floors && spills == tile.Spills && solids == tile.Solids && pinches == tile.Pinches)
                {
                    continue;
                }

                if (floors == 0 && spills == 0 && FloorLiquidEdges.IsShutAllRound(_terrain, coord) && SqueezeOut(cell, tile))
                {
                    changed = true;
                    continue;
                }

                tile.Floors = floors;
                tile.Spills = spills;
                tile.Solids = solids;
                tile.Pinches = pinches;
                tile.Quiet = 0;
                Store(cell, tile);
                WakeAround(cell);
                changed = true;
            }

            return changed;
        }

        /// <summary>Every wet tile, into <paramref name="coords"/>.</summary>
        public void CopyCoords(List<TileCoord> coords)
        {
            coords.Clear();
            for (int i = 0; i < _store.Wet.Length; i++)
            {
                coords.Add(Coord(_store.Wet[i]));
            }
        }

        /// <summary>Heat changed a tile (it froze, thawed, caught or went out): it is sent again, and wakes to run on.</summary>
        public void Touch(TileCoord coord)
        {
            if (TryWet(coord, out int cell))
            {
                _store.Wake(cell);
                _sync.Touch(coord);
            }
        }

        /// <summary>Leaves a tile only <paramref name="left"/> of its mix: heat boiled or burnt the rest. Dry, it is gone.</summary>
        public void Spend(TileCoord coord, in FloorLiquidMix left)
        {
            if (!TryWet(coord, out int cell))
            {
                return;
            }

            FloorLiquidCell tile = _store.Cells[cell];
            tile.Mix = left;
            Measure(ref tile);
            tile.Quiet = 0;
            if (tile.Litres < DryLitres)
            {
                Remove(cell);
            }
            else
            {
                Store(cell, tile);
            }

            WakeAround(cell);
        }

        public void Clear()
        {
            _store.Clear();
            _sync.Clear();
            Heat?.Clear();
        }

        /// <summary>Frees the native arrays. Nothing may be called after.</summary>
        public void Dispose()
        {
            _store.Dispose();
        }

        /// <summary>Every wet tile, for a client that has none of them yet.</summary>
        public FloorLiquidTileSnapshot[] Snapshot()
        {
            FloorLiquidTileSnapshot[] snapshot = new FloorLiquidTileSnapshot[_store.WetCount];
            for (int i = 0; i < snapshot.Length; i++)
            {
                int cell = _store.Wet[i];
                snapshot[i] = FloorLiquidSync.SnapshotOf(Coord(cell), _store.Cells[cell], Heat);
            }

            return snapshot;
        }

        /// <summary>
        /// Fills <paramref name="changes"/> with the tiles that changed enough to show since they were last taken, the dried
        /// ones with no litres. False if there are none.
        /// </summary>
        public bool TakeChanges(List<FloorLiquidTileSnapshot> changes) => _sync.TakeChanges(this, changes);

        /// <summary>A wet tile as it would be sent; false if it is dry.</summary>
        internal bool TrySnapshot(TileCoord coord, out FloorLiquidTileSnapshot snapshot)
        {
            bool isWet = TryWet(coord, out int cell);
            snapshot = isWet ? FloorLiquidSync.SnapshotOf(coord, _store.Cells[cell], Heat) : default;
            return isWet;
        }

        // Puts the store on the grid as it is now; false with no grid. A new source moves every cell, so whatever was sent
        // is looked at again.
        private bool SyncGrid()
        {
            if (Grid == null)
            {
                return false;
            }

            if (_store.Grid != null && Grid.Source != _store.Grid.Source)
            {
                _sync.TouchSent();
            }

            _store.Sync(Grid);
            return true;
        }

        private bool TryCell(TileCoord coord, out int cell)
        {
            cell = -1;
            return SyncGrid() && Grid.TryGetIndex(coord, out cell);
        }

        private bool TryWet(TileCoord coord, out int cell) => TryCell(coord, out cell) && _store.IsWet(cell);

        // The tile a cell stands for, on the grid the cells are numbered by.
        private TileCoord Coord(int cell) => _store.Grid.CoordOf(cell);

        private void Store(int cell, in FloorLiquidCell tile)
        {
            _store.AddWet(cell);
            _store.SetCell(cell, tile);
            _sync.Touch(Coord(cell));
        }

        private void Remove(int cell)
        {
            _store.RemoveWet(cell);
            _sync.Touch(Coord(cell));
        }

        private FloorLiquidCell NewTile(int cell, float floorY, Vector2 entry)
        {
            (byte floors, byte spills, byte solids, byte pinches) = FloorLiquidEdges.Of(_terrain, Coord(cell));
            return new FloorLiquidCell { FloorY = floorY, Entry = entry, Floors = floors, Spills = spills, Solids = solids, Pinches = pinches };
        }

        // Works out what a tile's mix makes of it, after the mix changed.
        private void Measure(ref FloorLiquidCell tile)
        {
            tile.Mix.Tidy();
            tile.Litres = tile.Mix.Total;
            float thickness = 0f;
            float flow = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                float held = tile.Mix.Litres[slot];
                if (held > 0f)
                {
                    FloorLiquidTraits traits = _kinds[tile.Mix.Kinds[slot]];
                    thickness += held * traits.Thickness;
                    flow += held * traits.Flow;
                }
            }

            float total = Mathf.Max(tile.Litres, 1e-6f);
            tile.Film = Mathf.Max(thickness / total * _filmLitres, DryLitres);
            tile.Flow = flow / total;
        }

        // The share of a tile's liquid that may run: not what has dried or frozen.
        private static float Loose(in FloorLiquidCell tile) =>
            (1f - tile.Dryness) * (1f - Mathf.Min(tile.Frozen / Mathf.Max(tile.Litres, 1e-6f), 1f));

        // How fast the wind over a tile drives its liquid: not at all in a breeze or once it has dried, slower the more
        // slowly it runs, and never over MostRun. A drain's pull counts as wind.
        private Vector2 RunAt(int cell, TileCoord coord, in FloorLiquidCell tile)
        {
            Vector2 wind = _store.Grid.WindAt(cell) + FloorDrain.PullAt(coord, _terrain);
            float speed = wind.magnitude;
            return speed <= _windFrom
                ? Vector2.zero
                : wind / speed * (Mathf.Min(Mathf.Sqrt(speed - _windFrom) * _windPull, MostRun) * Mathf.Min(tile.Flow, 1f) * Loose(tile));
        }

        // The wind over every wet tile, sleeping ones too: one whose wind rose, fell or turned wakes. True if any did.
        private bool FeelWind()
        {
            bool changed = false;
            for (int i = 0; i < _store.Wet.Length; i++)
            {
                int cell = _store.Wet[i];
                FloorLiquidCell tile = _store.Cells[cell];
                Vector2 run = RunAt(cell, Coord(cell), tile);
                if (run == tile.Run || (run != Vector2.zero && (run - tile.Run).sqrMagnitude < SameRun * SameRun))
                {
                    continue;
                }

                tile.Run = run;
                tile.Quiet = 0;
                Store(cell, tile);
                _store.Wake(cell);
                changed = true;
            }

            return changed;
        }

        // Gives what a tile holds over its film to the tiles beside it that hold less over theirs. Returns what is left.
        private float Spread(int cell, in FloorLiquidCell tile)
        {
            float rest = tile.Litres;
            float head = tile.Litres - tile.Film;
            float share = Mathf.Min(_flow * tile.Flow, MostFlow) * Loose(tile);
            FloorLiquidLinks links = _store.Links[cell];
            // The four sides, then the four corners, which it passes only through a pinch between two walls.
            for (int way = 0; way < 8 && head > 0f; way++)
            {
                int bit = 1 << (way & 3);
                if (way < 4 ? (tile.Floors & bit) == 0 && (tile.Spills & bit) == 0 : (tile.Pinches & bit) == 0)
                {
                    continue;
                }

                // A floor with no cell is space to it: what runs there is gone.
                int next = way < 4 ? links.Sides[way] : links.Corners[way - 4];
                bool toFloor = next >= 0 && (way >= 4 || (tile.Floors & bit) != 0);
                bool nextWet = toFloor && _store.IsWet(next);
                FloorLiquidCell other = nextWet ? _store.Cells[next] : default;
                float nextHead = nextWet ? Mathf.Max(other.Litres - other.Film, 0f) : 0f;
                float pace = way < 4 ? links.SidePace[way] : links.CornerPace[way - 4];
                float flow = share * pace * (head - nextHead);

                // Too little to wet a dry tile: it stays where it is, and the tile can settle.
                if (flow <= 0f || (toFloor && !nextWet && flow < DryLitres))
                {
                    continue;
                }

                rest -= flow;
                Vector2 from = way < 4 ? Sides[(way + 2) % 4] : -FloorLiquidEdges.Corner(way - 4);
                Give(cell, tile, next, toFloor, flow, from * EntryInset, false);
            }

            return rest;
        }

        // Wind drives a share of a tile's liquid over its downwind edges, and slides what stays toward them. It piles up
        // against an edge that is shut.
        private void Blow(int cell, FloorLiquidCell tile, float rest)
        {
            float left = rest;
            Vector2 at = tile.Entry + tile.Run * StepSeconds;
            FloorLiquidLinks links = _store.Links[cell];
            for (int side = 0; side < 4; side++)
            {
                Vector2 toward = Sides[side];
                float along = Vector2.Dot(tile.Run, toward);
                if (along <= 0f)
                {
                    continue;
                }

                int bit = 1 << side;
                if ((tile.Floors & bit) == 0 && (tile.Spills & bit) == 0)
                {
                    float most = Mathf.Max(PiledInset, Vector2.Dot(tile.Entry, toward));
                    at -= toward * Mathf.Max(Vector2.Dot(at, toward) - most, 0f);
                    continue;
                }

                int next = links.Sides[side];
                bool toFloor = next >= 0 && (tile.Floors & bit) != 0;
                float run = along * StepSeconds;
                float flow = Mathf.Min(rest * Mathf.Min(run * links.SidePace[side], 0.45f) + LeastBlown * run, left);
                if (flow <= 0f || (toFloor && flow < DryLitres && !_store.IsWet(next)))
                {
                    continue;
                }

                left -= flow;
                if (flow > StillLitres)
                {
                    _blown.Add(cell);
                }

                // It comes in at the edge, in line with where it lay.
                Vector2 across = new(Mathf.Abs(toward.y), Mathf.Abs(toward.x));
                Give(cell, tile, next, toFloor, flow, -toward * BlownInset + tile.Entry * across, true);
            }

            at = new Vector2(Mathf.Clamp(at.x, -0.5f, 0.5f), Mathf.Clamp(at.y, -0.5f, 0.5f));
            if ((at - tile.Entry).sqrMagnitude < 1e-6f)
            {
                return;
            }

            tile.Entry = at;
            Store(cell, tile);
            _blown.Add(cell);
        }

        // Writes down that some of a tile's mix runs into the one beside it, coming in at a place there; into space, it is gone.
        private void Give(int from, in FloorLiquidCell tile, int to, bool toFloor, float litres, Vector2 at, bool isBlown)
        {
            _changes.TryGetValue(from, out FloorLiquidChange left);
            left.Out += litres;
            _changes[from] = left;
            if (!toFloor)
            {
                return;
            }

            _changes.TryGetValue(to, out FloorLiquidChange into);
            into.In.Add(tile.Mix.Share(litres));
            into.DryIn += litres * tile.Dryness;
            if (!into.HasArrival)
            {
                into.HasArrival = true;
                into.FloorY = tile.FloorY;
                into.First = at;
            }

            if (isBlown)
            {
                into.BlownLitres += litres;
                into.BlownAt += at * litres;
            }

            _changes[to] = into;
        }

        // Puts a step's change into a tile. True if it moved enough to count.
        private bool Apply(int cell, in FloorLiquidChange change)
        {
            FloorLiquidCell tile;
            if (!_store.IsWet(cell))
            {
                tile = NewTile(cell, change.FloorY, change.BlownLitres > 0f ? change.BlownAt / change.BlownLitres : change.First);
            }
            else
            {
                tile = _store.Cells[cell];
                if (change.BlownLitres > 0f)
                {
                    // It lies between what was there and what the wind brought.
                    tile.Entry = (tile.Entry * tile.Litres + change.BlownAt) / (tile.Litres + change.BlownLitres);
                }
            }

            float left = Mathf.Max(tile.Litres - change.Out, 0f);
            float into = change.In.Total;
            tile.Dryness = (left * tile.Dryness + change.DryIn) / Mathf.Max(left + into, 1e-6f);
            tile.Mix = tile.Mix.Share(left);
            tile.Mix.Add(change.In);
            Measure(ref tile);

            // As much may run in as out, and change what it is.
            bool moved = Mathf.Max(into, change.Out) > StillLitres;
            if (moved)
            {
                tile.Quiet = 0;
            }

            Store(cell, tile);
            if (moved)
            {
                WakeAround(cell);
            }

            return moved;
        }

        // Puts quiet tiles to sleep and takes dried-up ones away, after a step. True if any went or the wind moved any.
        private bool Rest()
        {
            bool changed = false;
            _gone.Clear();
            foreach (int cell in _order)
            {
                if (!_store.IsWet(cell))
                {
                    continue;
                }

                FloorLiquidCell tile = _store.Cells[cell];
                if (tile.Litres < DryLitres)
                {
                    _gone.Add(cell);
                    continue;
                }

                // Wind may drive as much into a tile as out of it.
                if (_blown.Contains(cell))
                {
                    changed = true;
                    continue;
                }

                if (_changes.TryGetValue(cell, out FloorLiquidChange change) && Mathf.Max(change.In.Total, change.Out) > StillLitres)
                {
                    continue;
                }

                tile.Quiet++;
                _store.SetCell(cell, tile);
                if (tile.Quiet >= QuietSteps)
                {
                    _store.Sleep(cell);
                }
            }

            foreach (int cell in _gone)
            {
                Remove(cell);
                changed = true;
            }

            return changed;
        }

        // A door that shut on liquid pushes it out onto the floor either side, most to the side holding most: where it came
        // from. Shut in, it would stand up out of the door on both sides. False if there is no floor beside to take it.
        private bool SqueezeOut(int door, in FloorLiquidCell tile)
        {
            TileCoord coord = Coord(door);
            float weights = 0f;
            for (int side = 0; side < 4; side++)
            {
                weights += OutWeight(coord, side);
            }

            if (weights <= 0f)
            {
                return false;
            }

            Remove(door);
            for (int side = 0; side < 4; side++)
            {
                float weight = OutWeight(coord, side);
                if (weight > 0f)
                {
                    Pour(Beside(coord, side), -(Vector2)Sides[side], tile.FloorY, tile.Mix.Share(tile.Mix.Total * weight / weights));
                }
            }

            WakeAround(door);
            return true;
        }

        // How much of a shut door's liquid goes out at a side: by the litres beside, a litre more so a dry floor takes some.
        private float OutWeight(TileCoord door, int side) =>
            FloorLiquidEdges.CanTakeOut(_terrain, door, side) ? LitresAt(Beside(door, side)) + 1f : 0f;

        private void WakeAround(int cell)
        {
            _store.Wake(cell);

            // And the tile past a corner, if a pinch leads from it back here.
            FloorLiquidLinks links = _store.LinksAround(cell);
            for (int way = 0; way < 8; way++)
            {
                int next = way < 4 ? links.Sides[way] : links.Corners[way - 4];
                if (next >= 0 && _store.IsWet(next)
                    && (way < 4 || (_store.Cells[next].Pinches & (1 << ((way - 2) % 4))) != 0))
                {
                    _store.Wake(next);
                }
            }
        }
    }
}
