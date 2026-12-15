using System;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>A floor tile as liquid keeps it (<see cref="FloorLiquidStore"/>): blittable, for the step's jobs.</summary>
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
    /// What left a tile in a step and what ran into it: the litres of that which were dry, where it first came in, and the
    /// litres the wind drove in and where, by litres.
    /// </summary>
    internal struct FloorLiquidChange
    {
        public float Out;
        public FloorLiquidMix In;
        public float DryIn;
        public bool HasArrival;
        public float FloorY;
        public Vector2 First;
        public float BlownLitres;
        public Vector2 BlownAt;
    }

    /// <summary>
    /// A wet cell's ways out, cached with it: the cell on each side and past each corner (−1 where there is none), and each
    /// edge's <see cref="FloorLiquidTiles.Pace"/>. Built when the cell gets wet, and for every wet cell when the grid grows.
    /// </summary>
    internal struct FloorLiquidLinks
    {
        public int4 Sides;
        public int4 Corners;
        public float4 SidePace;
        public float4 CornerPace;
    }

    /// <summary>
    /// The liquid on the floor, by the grid's cell index (2026-12_matter-model.md, Decisions 46 and 52): a cell a slot in
    /// native arrays sized by <see cref="IFloorLiquidGrid.CellCount"/>, and the wet and the awake cells each in a list, with
    /// each cell's place in it, so either is walked without the rest and a cell leaves it by swapping with the last.
    /// <see cref="Sync"/> keeps it on its grid: a grown grid grows the arrays and moves nothing; a new grid source moves every
    /// wet cell over by its tile, and drops one the new grid hasn't. Owns native memory: dispose it.
    /// </summary>
    internal sealed class FloorLiquidStore : IDisposable
    {
        private const int LeastCapacity = 256;

        private NativeArray<FloorLiquidCell> _cells;
        private NativeArray<FloorLiquidLinks> _links;
        private NativeArray<int> _wetSlot;
        private NativeArray<int> _awakeSlot;
        private NativeList<int> _wet;
        private NativeList<int> _awake;
        private object _source;
        private int _cellCount;

        public FloorLiquidStore()
        {
            _wet = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            _awake = new NativeList<int>(LeastCapacity, Allocator.Persistent);
            Resize(LeastCapacity);
        }

        /// <summary>The grid the cells are on, as of the last <see cref="Sync"/>; null before one.</summary>
        public IFloorLiquidGrid Grid { get; private set; }

        public bool IsDisposed => !_cells.IsCreated;

        public int CellCount => _cellCount;

        public NativeArray<FloorLiquidCell> Cells => _cells;

        public NativeArray<FloorLiquidLinks> Links => _links;

        /// <summary>The wet cells, in no order.</summary>
        public NativeList<int> Wet => _wet;

        /// <summary>The awake cells, in no order: a subset of the wet ones.</summary>
        public NativeList<int> Awake => _awake;

        public int WetCount => _wet.Length;

        public bool IsWet(int cell) => _wetSlot[cell] >= 0;

        public void SetCell(int cell, in FloorLiquidCell value) => _cells[cell] = value;

        public bool IsAwake(int cell) => _awakeSlot[cell] >= 0;

        /// <summary>
        /// Puts the store on <paramref name="grid"/>, as it is now. Returns the wet cells the move dropped (a new source with no
        /// cell for their tile), or 0. A null grid keeps everything as it was.
        /// </summary>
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
        public void AddWet(int cell)
        {
            if (_wetSlot[cell] >= 0)
            {
                return;
            }

            _wetSlot[cell] = _wet.Length;
            _wet.Add(cell);
            _links[cell] = LinksOf(cell);
        }

        /// <summary>Dries a cell: it leaves the wet and awake lists and holds nothing.</summary>
        public void RemoveWet(int cell)
        {
            Sleep(cell);
            RemoveFrom(_wet, _wetSlot, cell);
            _cells[cell] = default;
        }

        public void Wake(int cell)
        {
            if (_awakeSlot[cell] >= 0 || _wetSlot[cell] < 0)
            {
                return;
            }

            _awakeSlot[cell] = _awake.Length;
            _awake.Add(cell);
        }

        public void Sleep(int cell) => RemoveFrom(_awake, _awakeSlot, cell);

        /// <summary>Every wet cell, into <paramref name="cells"/>.</summary>
        public void CopyWet(System.Collections.Generic.List<int> cells)
        {
            cells.Clear();
            for (int i = 0; i < _wet.Length; i++)
            {
                cells.Add(_wet[i]);
            }
        }

        /// <summary>A cell's ways out: cached for a wet one, looked up for a dry one.</summary>
        public FloorLiquidLinks LinksAround(int cell) => _wetSlot[cell] >= 0 ? _links[cell] : LinksOf(cell);

        /// <summary>Dries every cell, keeping the arrays and the grid.</summary>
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
            }

            if (_wet.IsCreated)
            {
                _wet.Dispose();
                _awake.Dispose();
            }

            Grid = null;
            _source = null;
        }

        private FloorLiquidLinks LinksOf(int cell)
        {
            if (Grid == null)
            {
                return new FloorLiquidLinks { Sides = -1, Corners = -1 };
            }

            TileCoord coord = Grid.CoordOf(cell);
            FloorLiquidLinks links = default;
            for (int way = 0; way < 4; way++)
            {
                int side = Grid.Beside(cell, way);
                links.Sides[way] = side;
                links.SidePace[way] = FloorLiquidTiles.Pace(coord, FloorLiquidTiles.Beside(coord, way));

                TileCoord past = FloorLiquidEdges.Diagonal(coord, way);
                links.Corners[way] = Grid.TryGetIndex(past, out int corner) ? corner : -1;
                links.CornerPace[way] = FloorLiquidTiles.Pace(coord, past);
            }

            return links;
        }

        private void Grow(int cellCount)
        {
            if (cellCount > _cells.Length)
            {
                Resize(Mathf.Max(cellCount, _cells.Length * 2));
            }

            _cellCount = cellCount;

            // A new chunk may have put cells beside the wet ones.
            for (int i = 0; i < _wet.Length; i++)
            {
                _links[_wet[i]] = LinksOf(_wet[i]);
            }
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

        private static void RemoveFrom(NativeList<int> list, NativeArray<int> slots, int cell)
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
}
