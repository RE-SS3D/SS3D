using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// A square of deep floor liquid's surface as a height field: the wave equation on a grid of <see cref="CellsPerTile"/>
    /// cells a tile, stepped at a fixed rate (<see cref="StepSeconds"/>). Waves run only over wet tiles; a dry tile or a
    /// tile's shut side throws them back. Things moving through it push it up ahead of them and down behind
    /// (<see cref="Push"/>), and things falling in dent it (<see cref="Drop"/>). Pure: <see cref="FloorLiquidWaves"/> runs
    /// one round the camera and draws it.
    /// </summary>
    internal sealed class FloorLiquidWaveField : IDisposable
    {
        public const int CellsPerTile = 16;
        public const float CellSize = 1f / CellsPerTile;
        public const float StepSeconds = 1f / 60f;

        /// <summary>Metres a wave runs a second: slower than a body walks, so a wading body leaves a wake behind it.</summary>
        public const float Speed = 1.2f;

        /// <summary>Metres the surface may stand over or under its rest at the most.</summary>
        public const float MostHeight = 0.16f;

        // How much of the surface's movement is left after a step, and of its height: a wake trails a body a couple of
        // metres before it fades, and the dip a splash leaves in a closed pool fills back in.
        private const float Damping = 0.978f;
        private const float Settling = 0.997f;

        // How a body pushes: a mound and a hollow this far ahead of and behind it (clear of a person's legs, so the mound
        // shows), this wide, rising this fast at full speed.
        private const float PushAhead = 0.26f;
        private const float PushWidth = 0.17f;
        private const float PushRate = 1f;

        public readonly int Tiles;
        public readonly int Side;

        private NativeArray<float> _height;
        private NativeArray<float> _previous;

        // Each tile's open sides (low four bits) and whether waves run on it (WetBit); and each cell's, worked out from them.
        private NativeArray<byte> _tiles;
        private NativeArray<byte> _wet;
        private bool _isWetStale;

        private const byte WetBit = 16;

        /// <param name="tiles">Tiles across the square.</param>
        public FloorLiquidWaveField(int tiles)
        {
            Tiles = tiles;
            Side = tiles * CellsPerTile;
            _height = new NativeArray<float>(Side * Side, Allocator.Persistent);
            _previous = new NativeArray<float>(Side * Side, Allocator.Persistent);
            _tiles = new NativeArray<byte>(tiles * tiles, Allocator.Persistent);
            _wet = new NativeArray<byte>(Side * Side, Allocator.Persistent);
        }

        /// <summary>Metres the surface stands over its rest at each cell, row by row from the square's corner.</summary>
        public NativeArray<float> Heights => _height;

        /// <summary>Metres the surface stands over its rest, at a point in metres from the square's corner.</summary>
        public float HeightAt(Vector2 at)
        {
            int x = Mathf.FloorToInt(at.x / CellSize);
            int z = Mathf.FloorToInt(at.y / CellSize);
            return x >= 0 && z >= 0 && x < Side && z < Side ? _height[z * Side + x] : 0f;
        }

        /// <summary>
        /// Whether waves run on the tile (<paramref name="tileX"/>, <paramref name="tileZ"/>) of the square, and which of its
        /// sides are open (<see cref="FloorLiquidMound.Reaches(byte,int,int)"/>'s bits: 1 +Z, 2 +X, 4 −Z, 8 −X).
        /// </summary>
        public void SetTile(int tileX, int tileZ, bool isWet, byte open)
        {
            byte tile = (byte)(isWet ? WetBit | (open & 15) : 0);
            int index = tileZ * Tiles + tileX;
            if (_tiles[index] != tile)
            {
                _tiles[index] = tile;
                _isWetStale = true;
            }
        }

        /// <summary>
        /// Moves the square <paramref name="tilesX"/>, <paramref name="tilesZ"/> tiles on over the floor: what it held stays
        /// where it was, and what comes in is still.
        /// </summary>
        public void Shift(int tilesX, int tilesZ)
        {
            Shift(_height, tilesX * CellsPerTile, tilesZ * CellsPerTile);
            Shift(_previous, tilesX * CellsPerTile, tilesZ * CellsPerTile);
        }

        public void Clear()
        {
            new FillJob { Cells = _height }.ScheduleParallel(_height.Length, 4096, default).Complete();
            new FillJob { Cells = _previous }.ScheduleParallel(_previous.Length, 4096, default).Complete();
        }

        /// <summary>
        /// Something at <paramref name="at"/> (metres from the square's corner) moving at <paramref name="velocity"/> pushes the
        /// surface up ahead of it and down behind it, for one step, the more the nearer <paramref name="strength"/> is to 1.
        /// </summary>
        public void Push(Vector2 at, Vector2 velocity, float strength)
        {
            float speed = velocity.magnitude;
            if (speed < 0.05f || strength <= 0f)
            {
                return;
            }

            Vector2 along = velocity / speed * PushAhead;
            float rise = PushRate * strength * StepSeconds;
            Add(at + along, rise, PushWidth);
            Add(at - along, -rise, PushWidth);
        }

        /// <summary>Something fell in at <paramref name="at"/>: the surface there sinks by <paramref name="depth"/> metres.</summary>
        public void Drop(Vector2 at, float depth, float width) => Add(at, -depth, width);

        /// <summary>Runs the waves on by <see cref="StepSeconds"/>.</summary>
        public void Step()
        {
            ReadWet();
            float pull = Speed * StepSeconds / CellSize;
            new StepJob
            {
                Height = _height,
                Previous = _previous,
                Wet = _wet,
                Side = Side,
                Pull = pull * pull,
            }.ScheduleParallel(_height.Length, 1024, default).Complete();

            // The step wrote the next heights over the previous ones.
            (_height, _previous) = (_previous, _height);
        }

        public void Dispose()
        {
            if (_height.IsCreated)
            {
                _height.Dispose();
                _previous.Dispose();
                _tiles.Dispose();
                _wet.Dispose();
            }
        }

        // Adds a smooth mound (or hollow) of the given height and width (metres, its fall-off) round a point.
        private void Add(Vector2 at, float height, float width)
        {
            ReadWet();
            int reach = Mathf.CeilToInt(width * 2.5f / CellSize);
            int centreX = Mathf.FloorToInt(at.x / CellSize);
            int centreZ = Mathf.FloorToInt(at.y / CellSize);
            float fall = 1f / (width * width);
            for (int z = Mathf.Max(centreZ - reach, 0); z <= Mathf.Min(centreZ + reach, Side - 1); z++)
            {
                for (int x = Mathf.Max(centreX - reach, 0); x <= Mathf.Min(centreX + reach, Side - 1); x++)
                {
                    int cell = z * Side + x;
                    if (_wet[cell] == 0)
                    {
                        continue;
                    }

                    Vector2 offset = new Vector2((x + 0.5f) * CellSize, (z + 0.5f) * CellSize) - at;
                    _height[cell] = Mathf.Clamp(_height[cell] + height * Mathf.Exp(-offset.sqrMagnitude * fall), -MostHeight, MostHeight);
                }
            }
        }

        // Works out which cells waves run on from their tiles, if a tile changed: a shut side's row of cells is dry.
        private void ReadWet()
        {
            if (_isWetStale)
            {
                _isWetStale = false;
                new WetJob { Tiles = _tiles, Wet = _wet, Side = Side, TilesAcross = Tiles }.ScheduleParallel(_wet.Length, 4096, default)
                    .Complete();
            }
        }

        private void Shift(NativeArray<float> cells, int byX, int byZ)
        {
            NativeArray<float> was = new(cells, Allocator.TempJob);
            new ShiftJob { From = was, To = cells, Side = Side, ByX = byX, ByZ = byZ }.ScheduleParallel(cells.Length, 4096, default)
                .Complete();
            was.Dispose();
        }

        [BurstCompile]
        private struct WetJob : IJobFor
        {
            [ReadOnly] public NativeArray<byte> Tiles;
            [WriteOnly] public NativeArray<byte> Wet;
            public int Side;
            public int TilesAcross;

            public void Execute(int cell)
            {
                int x = cell % Side;
                int z = cell / Side;
                byte tile = Tiles[z / CellsPerTile * TilesAcross + x / CellsPerTile];
                int inX = x % CellsPerTile;
                int inZ = z % CellsPerTile;
                bool isShut = (inZ == CellsPerTile - 1 && (tile & 1) == 0) || (inZ == 0 && (tile & 4) == 0)
                              || (inX == CellsPerTile - 1 && (tile & 2) == 0) || (inX == 0 && (tile & 8) == 0);
                Wet[cell] = (byte)((tile & WetBit) != 0 && !isShut ? 1 : 0);
            }
        }

        [BurstCompile]
        private struct ShiftJob : IJobFor
        {
            [ReadOnly] public NativeArray<float> From;
            [WriteOnly] public NativeArray<float> To;
            public int Side;
            public int ByX;
            public int ByZ;

            public void Execute(int cell)
            {
                int x = cell % Side + ByX;
                int z = cell / Side + ByZ;
                To[cell] = x >= 0 && z >= 0 && x < Side && z < Side ? From[z * Side + x] : 0f;
            }
        }

        [BurstCompile]
        private struct FillJob : IJobFor
        {
            [WriteOnly] public NativeArray<float> Cells;

            public void Execute(int cell) => Cells[cell] = 0f;
        }

        /// <summary>
        /// One step of the wave equation: each cell pulled toward the cells round it, keeping most of its movement. A dry
        /// neighbour counts as the cell itself, so a wave meets it as a wall and comes back.
        /// </summary>
        [BurstCompile]
        private struct StepJob : IJobFor
        {
            [ReadOnly] public NativeArray<float> Height;
            public NativeArray<float> Previous;
            [ReadOnly] public NativeArray<byte> Wet;
            public int Side;
            public float Pull;

            public void Execute(int cell)
            {
                if (Wet[cell] == 0)
                {
                    Previous[cell] = 0f;
                    return;
                }

                int x = cell % Side;
                int z = cell / Side;
                float here = Height[cell];
                float round = Near(x > 0 ? cell - 1 : -1, here) + Near(x < Side - 1 ? cell + 1 : -1, here)
                              + Near(z > 0 ? cell - Side : -1, here) + Near(z < Side - 1 ? cell + Side : -1, here);
                float next = (here + (here - Previous[cell]) * Damping + Pull * (round - 4f * here)) * Settling;
                Previous[cell] = math.clamp(next, -MostHeight, MostHeight);
            }

            private float Near(int cell, float here) => cell >= 0 && Wet[cell] != 0 ? Height[cell] : here;
        }
    }
}
