using SS3D.Attributes;
using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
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
    [MatterReservoir]
    public sealed class FloorLiquidTiles : IDisposable
    {
        /// <summary>A tile with less than this is dry, and liquid this little doesn't start a new tile.</summary>
        public const float DryLitres = 0.01f;

        /// <summary>Seconds a step stands for.</summary>
        public const float StepSeconds = MatterTick.Seconds;

        /// <summary>Metres per second: the fastest wind drives liquid.</summary>
        public const float MostRun = 2f;

        // The pace of drying up (FloorLiquidAgeJob.LeastDrying): a full film takes its DrySeconds.
        private static readonly float DryTimes = Mathf.Log(1f + 1f / FloorLiquidAgeJob.LeastDrying);

        private static readonly Vector2Int[] Sides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        private readonly IFloorLiquidTerrain _terrain;
        private readonly NativeArray<FloorLiquidKind> _kindTable;
        private readonly NativeArray<float> _result = new(2, Allocator.Persistent);
        private NativeList<FloorLiquidLost> _lost = new(Allocator.Persistent);
        private readonly List<int> _crumbs = new();
        private readonly float _filmLitres;
        private readonly float _flow;
        private readonly FloorLiquidStore _store = new();
        private readonly FloorLiquidSync _sync = new();
        private readonly List<int> _order = new();
        private readonly float _windFrom;
        private readonly float _windPull;
        private int _stamp;

        /// <param name="grid">The cells the tiles are on; null until there is one (<see cref="Grid"/>).</param>
        /// <param name="kinds">Each kind's traits, by its byte (<see cref="FloorLiquidKinds.Traits"/>).</param>
        /// <param name="filmLitres">Litres a tile keeps of a liquid one thick.</param>
        /// <param name="flow">Share of a difference that crosses an edge in a step, of a liquid that flows at one.</param>
        /// <param name="windFrom">Wind slower than this, in metres per second, leaves liquid where it lies.</param>
        /// <param name="windPull">Metres per second liquid runs at in wind 1 m/s over that; it grows with the root of the wind.</param>
        public FloorLiquidTiles(IFloorLiquidTerrain terrain, IFloorLiquidGrid grid, IReadOnlyList<FloorLiquidTraits> kinds,
            float filmLitres, float flow, float windFrom = 0.4f, float windPull = 0.5f, IReadOnlyList<float> heatPerLitre = null)
        {
            _windFrom = windFrom;
            _windPull = windPull;
            _terrain = terrain;
            Grid = grid;
            _kindTable = FloorLiquidKind.Table(kinds, heatPerLitre);
            _filmLitres = Mathf.Max(filmLitres, DryLitres);
            _flow = Mathf.Clamp(flow, 0f, FloorLiquidStepJob.MostFlow);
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

        /// <summary>Litres the deepest wet tile held over its film after the last step (<see cref="FloorLiquidSurge"/>).</summary>
        public float DeepestHead => _result[1];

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

        /// <summary>Joules in all the liquid on the floor (<see cref="FloorLiquidTileHeat"/>).</summary>
        public float TotalHeat
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < _store.Wet.Length; i++)
                {
                    total += _store.Cells[_store.Wet[i]].Heat;
                }

                return total;
            }
        }

        public static TileCoord Beside(TileCoord tile, int side)
        {
            Vector2Int step = Sides[side];
            return new TileCoord(tile.MapId, tile.Grid + step);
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

        /// <summary>Kelvin of a tile's liquid (<see cref="FloorLiquidTileHeat"/>); 0 where it is dry.</summary>
        public float KelvinAt(TileCoord tile) => TryWet(tile, out int cell) ? FloorLiquidTileHeat.KelvinOf(_store.Cells[cell]) : 0f;

        /// <summary><paramref name="seconds"/> of air at <paramref name="airKelvin"/> over a wet tile: its liquid follows it.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidHeat")]
        public void FeelAir(TileCoord tile, float airKelvin, float seconds)
        {
            if (TryWet(tile, out int cell))
            {
                FloorLiquidCell wet = _store.Cells[cell];
                FloorLiquidTileHeat.Follow(ref wet, airKelvin, seconds);
                _store.SetCell(cell, wet);
            }
        }

        /// <summary>Litres of a tile's liquid that are frozen (<see cref="FloorLiquidHeat"/>); set them with <see cref="Freeze"/>.</summary>
        public float FrozenAt(TileCoord tile) => TryWet(tile, out int cell) ? _store.Cells[cell].Frozen : 0f;

        /// <summary>Heat froze or thawed a wet tile: this many of its litres are frozen now, and stay where they lie.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidHeat")]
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
        /// fell toward. It comes at <paramref name="kelvin"/>; without one, at the temperature of the air over the tile.
        /// </summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidSubSystem")]
        public bool Pour(TileCoord tile, Vector2 at, float floorY, in FloorLiquidMix mix, float kelvin = float.NaN)
        {
            float litres = mix.Total;
            if (litres < DryLitres || _terrain.KindAt(tile) != FloorLiquidTileKind.Floor || !TryCell(tile, out int cell))
            {
                return false;
            }

            if (FloorLiquidEdges.IsShutAllRound(_terrain, tile))
            {
                int side = FloorLiquidEdges.OutOfDoor(_terrain, tile, at);
                return side >= 0 && Pour(Beside(tile, side), at - (Vector2)Sides[side], floorY, mix, kelvin);
            }

            MakeRoom(cell, mix);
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

            float added = FloorLiquidStepJob.CapacityOf(mix, _kindTable);
            float heat = wet.Heat + added * (float.IsNaN(kelvin) ? AirKelvin(cell) : kelvin);
            wet.Mix.Add(mix);
            Measure(ref wet);
            wet.Heat = heat;
            wet.Quiet = 0;
            Store(cell, wet);
            WakeAround(cell);
            return true;
        }

        // What there is least of on a tile soaks away where a pour would bring it a fifth kind (Decision 85). The ledger refuses
        // such a pour (FloorReservoirs.Accepts), so this is for a trace in its way and what a shut door pushes out.
        private void MakeRoom(int cell, in FloorLiquidMix arriving)
        {
            while (_store.IsWet(cell) && _store.Cells[cell].Mix.TryFindCrowded(arriving, out int least))
            {
                FloorLiquidMix mix = _store.Cells[cell].Mix;
                if (Losses == null || Losses.Lose(cell, (byte)mix.Kinds[least], mix.Litres[least], FloorLiquidLoss.Buried) <= 0f)
                {
                    TakeAt(cell, (byte)mix.Kinds[least], mix.Litres[least]);
                }
            }
        }

        /// <summary>Takes all the liquid off a tile (it is mopped); a deeper pool beside it runs in again. False if it was dry.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidMoves")]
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
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidHazards")]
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
                Remeasure(ref wet);
                wet.Quiet = 0;
                Store(cell, wet);
            }

            WakeAround(cell);
            return scooped;
        }

        /// <summary>The cell of <paramref name="tile"/> on the grid the tiles are numbered by; false where it has none.</summary>
        internal bool TryCellOf(TileCoord tile, out int cell) => TryCell(tile, out cell);

        internal TileCoord CoordOf(int cell) => Coord(cell);

        /// <summary>
        /// Books what dries, boils, burns or drains off the floor (2026-12_matter-model.md Decisions 68, 69); null where there is
        /// no ledger, and the floor's own steps then take it straight off.
        /// </summary>
        public IFloorLiquidLosses Losses { get; set; }

        /// <summary>Litres of <paramref name="kind"/> on the tile of <paramref name="cell"/>, dried and frozen included.</summary>
        internal float LitresAt(int cell, byte kind) =>
            cell >= 0 && cell < _store.CellCount && _store.IsWet(cell) ? _store.Cells[cell].Mix.LitresOf(kind) : 0f;

        /// <summary>Whether liquid can lie on the tile of <paramref name="cell"/>.</summary>
        internal bool HasFloorAt(int cell) => cell >= 0 && cell < _store.CellCount && HasFloor(Coord(cell));

        /// <summary>The tile of <paramref name="cell"/>'s kelvin and heat capacity in J/K; false where it is dry.</summary>
        internal bool TryGetHeat(int cell, out float kelvin, out float capacity)
        {
            bool wet = cell >= 0 && cell < _store.CellCount && _store.IsWet(cell) && _store.Cells[cell].Capacity > 0f;
            kelvin = wet ? FloorLiquidTileHeat.KelvinOf(_store.Cells[cell]) : 0f;
            capacity = wet ? _store.Cells[cell].Capacity : 0f;
            return wet;
        }

        /// <summary>Adds <paramref name="joules"/> to the wet tile of <paramref name="cell"/> (negative takes them out).</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorReservoirs", "SS3D.Systems.Liquids.FloorLiquidHeat")]
        internal void AddHeat(int cell, float joules)
        {
            if (TryGetHeat(cell, out _, out _))
            {
                FloorLiquidCell tile = _store.Cells[cell];
                tile.Heat = Mathf.Max(0f, tile.Heat + joules);
                tile.Quiet = 0;
                Store(cell, tile);
                _store.Wake(cell);
            }
        }

        /// <summary>The air's kelvin over the tile of <paramref name="cell"/>, or a room's where no air is known.</summary>
        internal float AirKelvinAt(int cell) => AirKelvin(cell);

        /// <summary>
        /// Takes up to <paramref name="litres"/> of <paramref name="kind"/> off the tile of <paramref name="cell"/> and returns
        /// the joules they carried; what's left keeps its temperature, and the litres taken count as wet ones (a scoop's rule).
        /// </summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorReservoirs")]
        internal float TakeAt(int cell, byte kind, float litres)
        {
            float held = LitresAt(cell, kind);
            float taken = Mathf.Min(Mathf.Max(0f, litres), held);
            if (taken <= 0f)
            {
                return 0f;
            }

            FloorLiquidCell wet = _store.Cells[cell];
            float joules = taken * _kindTable[kind].HeatPerLitre * FloorLiquidTileHeat.KelvinOf(wet);
            float before = wet.Litres;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (wet.Mix.Kinds[slot] == kind)
                {
                    float left = wet.Mix.Litres[slot] - taken;
                    wet.Mix.Litres[slot] = left > 0f ? left : 0f;
                    wet.Mix.Kinds[slot] = left > 0f ? kind : 0;
                    break;
                }
            }

            float total = wet.Mix.Total;
            if (total <= 0f || (total < DryLitres && Losses == null))
            {
                Remove(cell);
            }
            else if (total < DryLitres)
            {
                // Less than lies wet: booked as drying on the next step, not dropped (SweepCrumbs).
                Remeasure(ref wet);
                Store(cell, wet);
                _crumbs.Add(cell);
            }
            else
            {
                wet.Dryness = Mathf.Clamp01(before * wet.Dryness / total);
                Remeasure(ref wet);
                wet.Quiet = 0;
                Store(cell, wet);
            }

            WakeAround(cell);
            return joules;
        }

        /// <summary>
        /// Pours <paramref name="mix"/> at <paramref name="kelvin"/> (NaN: the air's) on the middle of the tile of
        /// <paramref name="cell"/>, on its floor: the ledger's put with no pour point.
        /// </summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorReservoirs", "SS3D.Systems.Liquids.FloorLiquidMoves")]
        internal bool PourAt(int cell, in FloorLiquidMix mix, float kelvin)
        {
            if (cell < 0 || cell >= _store.CellCount)
            {
                return false;
            }

            TileCoord tile = Coord(cell);
            float floorY = _store.IsWet(cell) ? _store.Cells[cell].FloorY
                : FloorLiquidGround.TryFloorUnder(new Vector3(tile.Grid.x, 0.5f, tile.Grid.y), out float floor) ? floor : 0f;
            return Pour(tile, Vector2.zero, floorY, mix, kelvin);
        }

        /// <summary>Litres of each kind a scoop of <paramref name="litres"/> would take off a tile: wet ones only, in their share.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidHazards", "SS3D.Systems.Liquids.FloorLiquidMoves")]
        public FloorLiquidMix LooseShare(TileCoord tile, float litres)
        {
            if (!TryWet(tile, out int cell))
            {
                return default;
            }

            FloorLiquidCell wet = _store.Cells[cell];
            float taken = Mathf.Min(litres, wet.Litres * Loose(wet));
            return taken < DryLitres ? default : wet.Mix.Share(taken);
        }

        /// <summary>
        /// One step: every awake tile gives what it holds over its film to its lower neighbours, then wind drives a share of
        /// the rest on downwind. True if any changed. <paramref name="extra"/> is a further spread in the same step, for a lot
        /// of liquid running: no wind, and no tile falls asleep for it.
        /// </summary>
        public bool Step(bool extra = false)
        {
            SweepCrumbs();

            using (FloorLiquidMarkers.Grid.Auto())
            {
                if (!SyncGrid())
                {
                    return false;
                }
            }

            if (!extra)
            {
                using ProfilerMarker.AutoScope wind = FloorLiquidMarkers.Wind.Auto();
                FeelWind();
            }

            using (FloorLiquidMarkers.Job.Auto())
            {
                RunStepJob(extra);
            }

            using (FloorLiquidMarkers.Edges.Auto())
            {
                GiveNewWetEdges();
            }

            using (FloorLiquidMarkers.Touched.Auto())
            {
                SendTouched();
            }

            return _result[0] > 0f;
        }

        private void RunStepJob(bool extra)
        {
            new FloorLiquidStepJob
            {
                Cells = _store.Cells, Links = _store.Links, WetSlots = _store.WetSlots, AwakeSlots = _store.AwakeSlots,
                Wet = _store.Wet, Awake = _store.Awake, Wind = _store.Wind, Kinds = _kindTable, Changes = _store.Changes,
                ChangeStamps = _store.ChangeStamps, BlownStamps = _store.BlownStamps, Order = _store.Order,
                Changed = _store.Changed, Gone = _store.Gone, Touched = _store.Touched, NewWet = _store.NewWet,
                Result = _result, Stamp = NextStamp(), Extra = extra, FilmLitres = _filmLitres, Flow = _flow,
                WindFrom = _windFrom, WindPull = _windPull, Book = Losses != null, Lost = _lost,
            }.Run();
            if (Losses == null)
            {
                return;
            }

            BookLost();
            foreach (int cell in _store.Gone)
            {
                _crumbs.Add(cell);
            }

            SweepCrumbs();
        }

        // What a job left on its tiles for the ledger to take.
        private void BookLost()
        {
            foreach (FloorLiquidLost lost in _lost)
            {
                Losses.Lose(lost.Cell, lost.Kind, lost.Litres, lost.How);
            }

            _lost.Clear();
        }

        // What the step wetted takes its edges from the terrain.
        private void GiveNewWetEdges()
        {
            NativeList<int> wetted = _store.NewWet;
            for (int i = 0; i < wetted.Length; i++)
            {
                int cell = wetted[i];
                if (_store.IsWet(cell))
                {
                    FloorLiquidCell tile = _store.Cells[cell];
                    (tile.Floors, tile.Spills, tile.Solids, tile.Pinches) = FloorLiquidEdges.Of(_terrain, Coord(cell));
                    _store.SetCell(cell, tile);
                }
            }

            wetted.Clear();
        }

        /// <summary>
        /// Lets <paramref name="seconds"/> of drying pass over every wet tile, asleep or not: what dries up goes, and what
        /// stains dries where it lies, though not while something that stays wet lies with it. Of every
        /// <paramref name="slices"/> tiles, only the <paramref name="slice"/>th: a flood's all at once is a spike.
        /// </summary>
        public void Age(float seconds, int slice = 0, int slices = 1)
        {
            new FloorLiquidAgeJob
            {
                Cells = _store.Cells, WetSlots = _store.WetSlots, AwakeSlots = _store.AwakeSlots, Wet = _store.Wet,
                Awake = _store.Awake, Kinds = _kindTable, Order = _store.Order, Touched = _store.Touched, Seconds = seconds, Slice = slice, Slices = slices,
                FilmLitres = _filmLitres, DryTimes = DryTimes, Book = Losses != null, Dried = _lost,
            }.Run();
            BookLost();
            SweepCrumbs();
            SendTouched();
        }

        /// <summary>
        /// Looks at every wet tile's floor and edges again (a door shut or opened, a wall built or knocked down, a floor
        /// torn up): liquid on a tile that lost its floor is gone, and a tile whose edges changed wakes. True if any changed.
        /// With slices it goes by <see cref="Age"/>'s, and by all of <paramref name="reported"/>: a shut door is one change.
        /// </summary>
        public bool Recheck(int slice = 0, int slices = 1, List<TileCoord> reported = null)
        {
            if (!SyncGrid())
            {
                return false;
            }

            bool changed = false;
            _store.CopyWet(_order, slice, slices);
            reported?.ForEach(AddWetToOrder);
            foreach (int cell in _order)
            {
                if (!_store.IsWet(cell))
                {
                    // A door squeezed out beside it made it part of a pour.
                    continue;
                }

                FloorLiquidCell tile = _store.Cells[cell];
                TileCoord coord = Coord(cell);
                FloorLiquidTileKind under = _terrain.KindAt(coord);
                if (under != FloorLiquidTileKind.Floor)
                {
                    LoseAll(cell, under == FloorLiquidTileKind.Space ? FloorLiquidLoss.Spills : FloorLiquidLoss.Buried);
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
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidHeat")]
        public void Spend(TileCoord coord, in FloorLiquidMix left)
        {
            if (!TryWet(coord, out int cell))
            {
                return;
            }

            FloorLiquidCell tile = _store.Cells[cell];
            tile.Mix = left;
            Remeasure(ref tile);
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

        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidSubSystem")]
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
            if (_lost.IsCreated)
            {
                _lost.Dispose();
            }

            if (_kindTable.IsCreated)
            {
                _kindTable.Dispose();
                _result.Dispose();
            }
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

        private void AddWetToOrder(TileCoord coord) { if (TryWet(coord, out int cell)) _order.Add(cell); }

        private bool TryWet(TileCoord coord, out int cell) => TryCell(coord, out cell) && _store.IsWet(cell);

        // The tile a cell stands for, on the grid the cells are numbered by.
        private TileCoord Coord(int cell) => _store.Grid.CoordOf(cell);

        private void Store(int cell, in FloorLiquidCell tile)
        {
            _store.AddWet(cell);
            _store.SetCell(cell, tile);
            _sync.Touch(Coord(cell));
        }

        // What a take left under DryLitres dries off through the ledger, so the floor loses no matter it doesn't book.
        private void SweepCrumbs()
        {
            for (int i = 0; i < _crumbs.Count; i++)
            {
                int cell = _crumbs[i];
                if (Losses == null || !_store.IsWet(cell))
                {
                    continue;
                }

                if (_store.Cells[cell].Mix.Total < DryLitres)
                {
                    LoseAll(cell, FloorLiquidLoss.Dries);
                }
            }

            _crumbs.Clear();
        }

        // Books all a tile holds as lost, and takes the tile away.
        private void LoseAll(int cell, FloorLiquidLoss how)
        {
            FloorLiquidMix mix = _store.Cells[cell].Mix;
            for (int slot = 0; Losses != null && slot < FloorLiquidMix.Slots; slot++)
            {
                if (mix.Kinds[slot] != 0 && mix.Litres[slot] > 0f)
                {
                    Losses.Lose(cell, (byte)mix.Kinds[slot], mix.Litres[slot], how);
                }
            }

            if (_store.IsWet(cell))
            {
                Remove(cell);
            }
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

        private void Measure(ref FloorLiquidCell tile) => FloorLiquidStepJob.Measure(ref tile, _kindTable, _filmLitres);

        // Measures a tile some of whose liquid went, taking its heat with it: what is left keeps its temperature.
        private void Remeasure(ref FloorLiquidCell tile)
        {
            float kelvin = FloorLiquidTileHeat.KelvinOf(tile);
            Measure(ref tile);
            tile.Heat = kelvin * tile.Capacity;
        }

        private float AirKelvin(int cell) =>
            _store.Grid.TryGetAir(cell, out float kelvin, out float capacity) && capacity > 0f ? kelvin : FloorLiquidTileHeat.RoomKelvin;

        private static float Loose(in FloorLiquidCell tile) => FloorLiquidStepJob.Loose(tile);

        // What a job changed is looked at for sending.
        private void SendTouched()
        {
            NativeList<int> touched = _store.Touched;
            for (int i = 0; i < touched.Length; i++)
            {
                _sync.Touch(Coord(touched[i]));
            }

            touched.Clear();
        }

        private int NextStamp()
        {
            _stamp = _stamp == int.MaxValue ? 1 : _stamp + 1;
            return _stamp;
        }

        // The wind over every wet tile, a drain's pull in it, into the store for the step.
        private void FeelWind()
        {
            NativeArray<Vector2> wind = _store.Wind;
            _store.Grid.FillWind(_store.Wet, wind);
            foreach (TileCoord drain in FloorDrain.ServerTiles)
            {
                for (int dy = -FloorDrain.ReachTiles; dy <= FloorDrain.ReachTiles; dy++)
                {
                    for (int dx = -FloorDrain.ReachTiles; dx <= FloorDrain.ReachTiles; dx++)
                    {
                        var tile = new TileCoord(drain.MapId, drain.Grid.x + dx, drain.Grid.y + dy);
                        if (TryWet(tile, out int cell))
                        {
                            wind[cell] += FloorDrain.PullFrom(drain, tile, _terrain);
                        }
                    }
                }
            }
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
                    Pour(Beside(coord, side), -(Vector2)Sides[side], tile.FloorY, tile.Mix.Share(tile.Mix.Total * weight / weights),
                        FloorLiquidTileHeat.KelvinOf(tile));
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
            FloorLiquidLinks links = _store.Links[cell];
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
