using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The grid a floor tile's liquid is drawn on: 16 × 16 cells, a vertex at each cell's middle, the tile's own mesh
    /// (a chunk) running from its −X−Z corner.
    /// </summary>
    internal static class FloorLiquidCells
    {
        public const int Side = 16;
        public const int CellCount = Side * Side;
        public const float CellSize = 1f / Side;

        /// <summary>The ground of a cell with no floor under it.</summary>
        public const float NoGround = -10000f;

        /// <summary>Any ground under this is <see cref="NoGround"/>.</summary>
        public const float NoGroundBelow = -9000f;

        /// <summary>Wet tiles whose liquid a chunk reads: the 5 × 5 round its own tile.</summary>
        public const int Sources = 25;

        /// <summary>Tiles a chunk's cells lie on, its own and one round it for the border: 3 × 3.</summary>
        public const int CellTiles = 9;
    }

    /// <summary>The liquid on one wet tile as drawn: a mound round where it lies, its outline lobed by the tile.</summary>
    internal struct FloorLiquidBlob
    {
        /// <summary>World X and Z of its middle.</summary>
        public float2 Centre;

        /// <summary>Metres from its middle to where it falls to nothing; 0 for no liquid.</summary>
        public float Radius;

        /// <summary>A three-lobed and a five-lobed wobble of its outline: x, z the sizes (shares of the radius), y, w the turns.</summary>
        public float4 Lobes;

        /// <summary>How fast the wind drives it along world X and Z, in metres per second.</summary>
        public float2 Run;

        /// <summary>How much longer it is along its run than round, 1 or more.</summary>
        public float Stretch;

        public FloorLiquidLook Look;
    }

    /// <summary>One corner of a chunk's surface mesh, as the liquid shader reads it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FloorLiquidVertex
    {
        public float3 Position;
        public float3 Normal;

        /// <summary>x: metres of liquid here; y, z: how fast the wind drives it along world X and Z, in metres per second.</summary>
        public float3 Data;

        /// <summary>
        /// The look of the mounds here (<see cref="FloorLiquidLook"/>), each times how much of it lies here: the sum of that is
        /// in <see cref="Surface"/>'s w, and the shader divides by it, so a vertex past a pool's edge takes nothing off its
        /// colour.
        /// </summary>
        public half4 Deep;
        public half4 Thin;
        public half4 Surface;
    }

    /// <summary>
    /// A chunk's surface, one job index each: the depth at every cell is the sum of the mounds of the wet tiles round it,
    /// each mound <c>(1 − (d / r)²)²</c> of the peak depth, so the mounds of tiles side by side run together into one
    /// pool. A wet tile's mound lies only on its own tile and the tiles it is open to (no wall or shut door between), so a
    /// pool stops straight along a wall. Vertices stand on the floor raised by the depth and carry it for the shader,
    /// which cuts the edge where it runs out; normals come from the surface with the depth exaggerated, so a pool's
    /// rounded rim catches the light. They carry the mounds' looks too, so one liquid fades into the next where pools of
    /// both meet. Chunks meet without a seam: each has the row and column past its +X and +Z borders.
    /// </summary>
    [BurstCompile]
    internal struct FloorLiquidMeshJob : IJobParallelFor
    {
        public const int VertexSide = FloorLiquidCells.Side + 1;
        public const int VertexCount = VertexSide * VertexSide;

        private const int Side = FloorLiquidCells.Side;
        private const int CellCount = FloorLiquidCells.CellCount;
        private const float CellSize = FloorLiquidCells.CellSize;
        private const int Sources = FloorLiquidCells.Sources;

        // The cells read: the chunk's own (0 … 15), the +X/+Z row (16) and one more all round for the normals (−1, 17).
        private const int Padded = Side + 3;

        /// <summary>Per chunk: the ground slots of the 3 × 3 chunks round it, row by row from −X−Z, −1 where unsampled.</summary>
        [ReadOnly] public NativeArray<int> Around;

        /// <summary>Per chunk: the floor height to use where none was found.</summary>
        [ReadOnly] public NativeArray<float> BaseY;

        /// <summary>Per chunk: world X and Z of its −X−Z corner.</summary>
        [ReadOnly] public NativeArray<float2> Origin;

        /// <summary>Per chunk: the wet tiles in the 5 × 5 round it, row by row from −2, −2.</summary>
        [ReadOnly] public NativeArray<FloorLiquidBlob> Blobs;

        /// <summary>Per chunk: for each of the 3 × 3 tiles its cells lie on, a bit per blob that may lie there.</summary>
        [ReadOnly] public NativeArray<int> Allowed;

        [ReadOnly] public NativeArray<float> Ground;

        [NativeDisableParallelForRestriction] public NativeArray<FloorLiquidVertex> Vertices;

        /// <summary>Per chunk: lowest and highest vertex, and the deepest.</summary>
        [NativeDisableParallelForRestriction] public NativeArray<float3> Extents;

        public float PeakDepth;
        public float Lift;
        public float NormalExaggeration;

        private struct Cell
        {
            public float Ground;
            public float Depth;
            public float2 Run;

            // The looks of the mounds here, each times how high it stands, and the sum of those heights in Surface's w.
            public float4 Deep;
            public float4 Thin;
            public float4 Surface;
        }

        public void Execute(int index)
        {
            NativeArray<Cell> cells = new(Padded * Padded, Allocator.Temp);
            float fallback = BaseY[index];

            for (int pz = 0; pz < Padded; pz++)
            {
                for (int px = 0; px < Padded; px++)
                {
                    int x = px - 1;
                    int z = pz - 1;
                    float2 ground = GroundAt(index, x, z, fallback);
                    Cell cell = ground.y > 0f ? LiquidAt(index, x, z) : default;
                    cell.Ground = ground.x;
                    cells[pz * Padded + px] = cell;
                }
            }

            float lowest = float.MaxValue;
            float highest = float.MinValue;
            float deepest = 0f;
            int first = index * VertexCount;
            const float twoCells = 2f * CellSize;

            for (int vz = 0; vz < VertexSide; vz++)
            {
                for (int vx = 0; vx < VertexSide; vx++)
                {
                    Cell here = cells[(vz + 1) * Padded + vx + 1];
                    float left = Surface(cells[(vz + 1) * Padded + vx]);
                    float right = Surface(cells[(vz + 1) * Padded + vx + 2]);
                    float back = Surface(cells[vz * Padded + vx + 1]);
                    float front = Surface(cells[(vz + 2) * Padded + vx + 1]);
                    float3 normal = math.normalize(new float3(-(right - left) / twoCells, 1f, -(front - back) / twoCells));

                    float y = here.Ground + Lift + here.Depth;
                    lowest = math.min(lowest, y);
                    highest = math.max(highest, y);
                    deepest = math.max(deepest, here.Depth);

                    Vertices[first + vz * VertexSide + vx] = new FloorLiquidVertex
                    {
                        Position = new float3((vx + 0.5f) * CellSize, y, (vz + 0.5f) * CellSize),
                        Normal = normal,
                        Data = new float3(here.Depth, here.Run),
                        Deep = new half4(here.Deep),
                        Thin = new half4(here.Thin),
                        Surface = new half4(here.Surface),
                    };
                }
            }

            Extents[index] = new float3(lowest, highest, deepest);
            cells.Dispose();
        }

        // The liquid at a cell counted from this chunk's corner: the mounds of the blobs allowed on its tile.
        private Cell LiquidAt(int index, int x, int z)
        {
            int tileX = x < 0 ? 0 : x >= Side ? 2 : 1;
            int tileZ = z < 0 ? 0 : z >= Side ? 2 : 1;
            int allowed = Allowed[index * FloorLiquidCells.CellTiles + tileZ * 3 + tileX];
            Cell cell = default;
            if (allowed == 0)
            {
                return cell;
            }

            float2 at = Origin[index] + new float2((x + 0.5f) * CellSize, (z + 0.5f) * CellSize);
            float sum = 0f;
            for (int b = 0; b < Sources; b++)
            {
                if ((allowed & (1 << b)) == 0)
                {
                    continue;
                }

                FloorLiquidBlob blob = Blobs[index * Sources + b];
                float2 offset = at - blob.Centre;
                float distanceSq = math.lengthsq(offset);
                float most = blob.Radius * (1f + blob.Lobes.x + blob.Lobes.z) * blob.Stretch;
                if (distanceSq >= most * most)
                {
                    continue;
                }

                if (blob.Stretch > 1f)
                {
                    // Drawn out along its run and narrower across it.
                    float2 along = math.normalizesafe(blob.Run);
                    float2 alongPart = along * math.dot(offset, along);
                    offset = alongPart / blob.Stretch + (offset - alongPart) * math.sqrt(blob.Stretch);
                    distanceSq = math.lengthsq(offset);
                }

                float angle = math.atan2(offset.y, offset.x);
                float radius = blob.Radius
                               * (1f + blob.Lobes.x * math.sin(3f * angle + blob.Lobes.y)
                                     + blob.Lobes.z * math.sin(5f * angle + blob.Lobes.w));
                float t = distanceSq / (radius * radius);
                if (t >= 1f)
                {
                    continue;
                }

                float height = (1f - t) * (1f - t);
                sum += height;
                cell.Run += blob.Run * height;
                cell.Deep += blob.Look.Deep * height;
                cell.Thin += blob.Look.Thin * height;
                cell.Surface += blob.Look.Surface * height;
            }

            cell.Depth = sum * PeakDepth;
            cell.Run /= math.max(sum, 1e-5f);
            return cell;
        }

        private float Surface(in Cell cell)
        {
            return cell.Ground + cell.Depth * NormalExaggeration;
        }

        // (ground, 1 if there is floor) of a cell counted from this chunk's corner, reaching into the chunks round it.
        // Where the chunk there is unsampled the floor is taken as this chunk's nearest, so a pool still runs over it.
        private float2 GroundAt(int index, int x, int z, float fallback)
        {
            int chunkX = x < 0 ? 0 : x >= Side ? 2 : 1;
            int chunkZ = z < 0 ? 0 : z >= Side ? 2 : 1;
            int slot = Around[index * 9 + chunkZ * 3 + chunkX];

            if (slot >= 0)
            {
                int localX = x - (chunkX - 1) * Side;
                int localZ = z - (chunkZ - 1) * Side;
                float ground = Ground[slot * CellCount + localZ * Side + localX];
                if (ground >= FloorLiquidCells.NoGroundBelow)
                {
                    return new float2(ground, 1f);
                }
            }

            int own = Around[index * 9 + 4];
            float nearest = Ground[own * CellCount + math.clamp(z, 0, Side - 1) * Side + math.clamp(x, 0, Side - 1)];
            float height = nearest >= FloorLiquidCells.NoGroundBelow ? nearest : fallback;
            return new float2(height, slot >= 0 ? 0f : 1f);
        }
    }
}
