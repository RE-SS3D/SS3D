using SS3D.Attributes;
using System;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>A floor tile as liquid keeps it (<see cref="FloorLiquidStore"/>): blittable, for the step's jobs.</summary>
    [MatterState]
    internal struct FloorLiquidCell
    {
        public FloorLiquidMix Mix;
        public float FloorY;
        public Vector2 Entry;

        // How far what stains here has dried, 0 to 1; and the litres of it heat froze (FloorLiquidHeat), which stay put.
        public float Dryness;
        public float Frozen;

        // Of the mix: its litres, the film it lies in, and how readily it runs, in times the catalog's.
        public float Litres;
        public float Film;
        public float Flow;

        // Its heat in joules, which rides its litres (Decision 56), and its heat capacity in J/K: the kinds' liquid heat
        // capacity, litre for litre. Its temperature is the one over the other (FloorLiquidTileHeat).
        public float Heat;
        public float Capacity;

        // Bit per side: an open edge to a floor (liquid lies there), or to space (liquid falls away).
        public byte Floors;
        public byte Spills;

        // Bit per side: shut by a whole tile, a wall or a shut door, rather than by an edge with floor beyond.
        public byte Solids;

        // Bit per corner: a pinch between two walls, which liquid runs through to the floor beyond (FloorLiquidEdges.Of).
        public byte Pinches;
        public byte Quiet;

        // Metres per second the wind drives it at.
        public Vector2 Run;
    }

    /// <summary>
    /// What left a tile in a step and what ran into it: the litres of that which were dry, the joules it brought, where it
    /// first came in, and the litres the wind drove in and where, by litres.
    /// </summary>
    [MatterState]
    internal struct FloorLiquidChange
    {
        // Litres of each kind that ran out, in the places the tile's mix has them.
        public float4 Out;

        // What runs into space of it, left on the tile for the ledger to take (FloorLiquidStepJob.Book).
        public float Spilled;
        public FloorLiquidMix In;
        public float DryIn;
        public float HeatIn;
        public bool HasArrival;
        public float FloorY;
        public Vector2 First;
        public float BlownLitres;
        public Vector2 BlownAt;
    }

    /// <summary>
    /// A wet cell's ways out, cached with it: the cell on each side and past each corner (−1 where there is none), and each
    /// edge's <see cref="FloorLiquidEdges.Pace"/>. Built when the cell gets wet, and for every wet cell when the grid grows.
    /// </summary>
    internal struct FloorLiquidLinks
    {
        public int4 Sides;
        public int4 Corners;
        public float4 SidePace;
        public float4 CornerPace;
    }

    /// <summary>A list of cells with each cell's place in it (−1 when out), so a cell leaves by swapping with the last. Burst-safe.</summary>
    internal static class FloorLiquidList
    {
        public static void Add(NativeList<int> list, NativeArray<int> slots, int cell)
        {
            if (slots[cell] >= 0)
            {
                return;
            }

            slots[cell] = list.Length;
            list.Add(cell);
        }

        public static void Remove(NativeList<int> list, NativeArray<int> slots, int cell)
        {
            int slot = slots[cell];
            if (slot < 0)
            {
                return;
            }

            int last = list[list.Length - 1];
            list[slot] = last;
            slots[last] = slot;
            list.RemoveAt(list.Length - 1);
            slots[cell] = -1;
        }
    }

    /// <summary>
    /// The liquid on the floor, by the grid's cell index (2026-12_matter-model.md, Decisions 46 and 52): a cell a slot in
    /// native arrays sized by <see cref="IFloorLiquidGrid.CellCount"/>, and the wet and the awake cells each in a list
    /// (<see cref="FloorLiquidList"/>), so either is walked without the rest. Every cell's ways out are kept
    /// (<see cref="Links"/>), so the step's job (<see cref="FloorLiquidStepJob"/>) can wet a dry cell, and so is its scratch.
    /// <see cref="Sync"/> keeps it on its grid: a grown grid grows the arrays and moves nothing; a new grid source moves every
    /// wet cell over by its tile, and drops one the new grid hasn't. Owns native memory: dispose it.
    /// </summary>
    [MatterReservoir]
    internal sealed class FloorLiquidStore : IDisposable
    {
        private const int LeastCapacity = 256;

        private NativeArray<FloorLiquidCell> _cells;
        private NativeArray<FloorLiquidLinks> _links;
        private NativeArray<int> _wetSlot;
        private NativeArray<int> _awakeSlot;
        private NativeArray<Vector2> _wind;
        private NativeArray<FloorLiquidChange> _changes;
        private NativeArray<int> _changeStamp;
        private NativeArray<int> _blownStamp;
        private NativeList<int> _wet;
        private NativeList<int> _awake;
        private object _source;
        private int _cellCount;

        public FloorLiquidStore()
        {
            _wet = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            _awake = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            Order = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            Changed = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            Gone = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            Touched = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            NewWet = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            Resize(LeastCapacity);
        }

        /// <summary>The grid the cells are on, as of the last <see cref="Sync"/>; null before one.</summary>
        public IFloorLiquidGrid Grid { get; private set; }

        public bool IsDisposed => !_cells.IsCreated;

        public int CellCount => _cellCount;

        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidTiles")]
        public NativeArray<FloorLiquidCell> Cells => _cells;

        public NativeArray<FloorLiquidLinks> Links => _links;

        public NativeArray<int> WetSlots => _wetSlot;

        public NativeArray<int> AwakeSlots => _awakeSlot;

        /// <summary>The wind over each wet cell, a drain's pull in it, as of the step's start.</summary>
        public NativeArray<Vector2> Wind => _wind;

        /// <summary>The step's scratch: each cell's change, valid where its stamp is the step's.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidTiles")]
        public NativeArray<FloorLiquidChange> Changes => _changes;

        public NativeArray<int> ChangeStamps => _changeStamp;

        public NativeArray<int> BlownStamps => _blownStamp;

        /// <summary>The wet cells, in no order.</summary>
        public NativeList<int> Wet => _wet;

        /// <summary>The awake cells, in no order: a subset of the wet ones.</summary>
        public NativeList<int> Awake => _awake;

        /// <summary>The step's scratch lists: the awake cells it began with, the cells it changed in order, the ones that dried.</summary>
        public NativeList<int> Order { get; }

        public NativeList<int> Changed { get; }

        public NativeList<int> Gone { get; }

        /// <summary>Cells the step changed, for sending; and cells it wetted, whose edges the terrain must give.</summary>
        public NativeList<int> Touched { get; }

        public NativeList<int> NewWet { get; }

        public int WetCount => _wet.Length;

        public bool IsWet(int cell) => _wetSlot[cell] >= 0;

        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidTiles")]
        public void SetCell(int cell, in FloorLiquidCell value) => _cells[cell] = value;

        public bool IsAwake(int cell) => _awakeSlot[cell] >= 0;

        /// <summary>
        /// Puts the store on <paramref name="grid"/>, as it is now. Returns the wet cells the move dropped (a new source with no
        /// cell for their tile), or 0. A null grid keeps everything as it was.
        /// </summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidTiles")]
        public int Sync(IFloorLiquidGrid grid)
        {
            if (grid == null)
            {
                return 0;
            }

            if (Grid != null && grid.Source == _source)
            {
                Grid = grid;
                if (grid.CellCount != _cellCount)
                {
                    Grow(grid.CellCount);
                }

                return 0;
            }

            return Remap(grid);
        }

        /// <summary>Takes a dry cell into the wet list. Its contents are the caller's to set.</summary>
        public void AddWet(int cell) => FloorLiquidList.Add(_wet, _wetSlot, cell);

        /// <summary>Dries a cell: it leaves the wet and awake lists and holds nothing.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidTiles")]
        public void RemoveWet(int cell)
        {
            Sleep(cell);
            FloorLiquidList.Remove(_wet, _wetSlot, cell);
            _cells[cell] = default;
        }

        public void Wake(int cell)
        {
            if (_wetSlot[cell] >= 0)
            {
                FloorLiquidList.Add(_awake, _awakeSlot, cell);
            }
        }

        public void Sleep(int cell) => FloorLiquidList.Remove(_awake, _awakeSlot, cell);

        /// <summary>Every wet cell, into <paramref name="cells"/>.</summary>
        public void CopyWet(System.Collections.Generic.List<int> cells, int slice, int slices)
        {
            cells.Clear();
            for (int i = 0; i < _wet.Length; i++)
            {
                if (_wet[i] % slices == slice)
                {
                    cells.Add(_wet[i]);
                }
            }
        }

        /// <summary>Those of <paramref name="coords"/> that are wet, added to <paramref name="cells"/>.</summary>
        public void AddWet(System.Collections.Generic.List<int> cells, System.Collections.Generic.List<TileCoord> coords)
        {
            if (coords == null)
            {
                return;
            }

            foreach (TileCoord coord in coords)
            {
                if (Grid.TryGetIndex(coord, out int cell) && IsWet(cell))
                {
                    cells.Add(cell);
                }
            }
        }

        /// <summary>Dries every cell, keeping the arrays and the grid.</summary>
        [SingleWriter("SS3D.Systems.Liquids.FloorLiquidTiles")]
        public void Clear()
        {
            for (int i = 0; i < _wet.Length; i++)
            {
                int cell = _wet[i];
                _cells[cell] = default;
                _wetSlot[cell] = -1;
                _awakeSlot[cell] = -1;
            }

            _wet.Clear();
            _awake.Clear();
        }

        public void Dispose()
        {
            if (_cells.IsCreated)
            {
                _cells.Dispose();
                _links.Dispose();
                _wetSlot.Dispose();
                _awakeSlot.Dispose();
                _wind.Dispose();
                _changes.Dispose();
                _changeStamp.Dispose();
                _blownStamp.Dispose();
            }

            if (_wet.IsCreated)
            {
                _wet.Dispose();
                _awake.Dispose();
                Order.Dispose();
                Changed.Dispose();
                Gone.Dispose();
                Touched.Dispose();
                NewWet.Dispose();
            }

            Grid = null;
            _source = null;
        }

        private FloorLiquidLinks LinksOf(int cell)
        {
            TileCoord coord = Grid.CoordOf(cell);
            FloorLiquidLinks links = default;
            for (int way = 0; way < 4; way++)
            {
                links.Sides[way] = Grid.Beside(cell, way);
                links.SidePace[way] = FloorLiquidEdges.Pace(coord, FloorLiquidTiles.Beside(coord, way));

                TileCoord past = FloorLiquidEdges.Diagonal(coord, way);
                links.Corners[way] = Grid.TryGetIndex(past, out int corner) ? corner : -1;
                links.CornerPace[way] = FloorLiquidEdges.Pace(coord, past);
            }

            return links;
        }

        // Every cell's ways out, again: a new chunk may have put cells beside old ones.
        private void LinkAll()
        {
            for (int cell = 0; cell < _cellCount; cell++)
            {
                _links[cell] = LinksOf(cell);
            }
        }

        private void Grow(int cellCount)
        {
            if (cellCount > _cells.Length)
            {
                Resize(Mathf.Max(cellCount, _cells.Length * 2));
            }

            _cellCount = cellCount;
            LinkAll();
        }

        private int Remap(IFloorLiquidGrid grid)
        {
            IFloorLiquidGrid old = Grid;
            int wet = old != null ? _wet.Length : 0;
            var coords = new TileCoord[wet];
            var cells = new FloorLiquidCell[wet];
            for (int i = 0; i < wet; i++)
            {
                coords[i] = old.CoordOf(_wet[i]);
                cells[i] = _cells[_wet[i]];
            }

            Clear();
            Grid = grid;
            _source = grid.Source;
            _cellCount = grid.CellCount;
            if (_cellCount > _cells.Length)
            {
                Resize(Mathf.Max(_cellCount, _cells.Length * 2));
            }

            LinkAll();
            int dropped = 0;
            for (int i = 0; i < wet; i++)
            {
                if (!grid.TryGetIndex(coords[i], out int cell))
                {
                    dropped++;
                    continue;
                }

                AddWet(cell);
                FloorLiquidCell moved = cells[i];
                moved.Quiet = 0;
                _cells[cell] = moved;
                Wake(cell);
            }

            return dropped;
        }

        private void Resize(int capacity)
        {
            _cells = Resized(_cells, capacity, default);
            _links = Resized(_links, capacity, default);
            _wetSlot = Resized(_wetSlot, capacity, -1);
            _awakeSlot = Resized(_awakeSlot, capacity, -1);
            _wind = Resized(_wind, capacity, default);
            _changes = Resized(_changes, capacity, default);
            _changeStamp = Resized(_changeStamp, capacity, 0);
            _blownStamp = Resized(_blownStamp, capacity, 0);
        }

        private static NativeArray<T> Resized<T>(NativeArray<T> old, int capacity, T fill)
            where T : struct
        {
            var grown = new NativeArray<T>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            int kept = old.IsCreated ? old.Length : 0;
            if (kept > 0)
            {
                NativeArray<T>.Copy(old, grown, kept);
                old.Dispose();
            }

            for (int i = kept; i < capacity; i++)
            {
                grown[i] = fill;
            }

            return grown;
        }
    }
}
