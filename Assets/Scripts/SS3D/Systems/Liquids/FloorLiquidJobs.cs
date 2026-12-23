#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The grid a floor tile's liquid is drawn on: 11 × 11 cells, a vertex at each cell's middle, the tile's own mesh
    /// (a chunk) running from its −X−Z corner. 242 triangles a tile, half of 16 × 16's (owner, 2026-12-11): the edge is
    /// cut per pixel, so it stays round on the coarser grid.
    /// </summary>
    internal static class FloorLiquidCells
    {
        public const int Side = 11;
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

        /// <summary>
        /// Chunks are packed into regions this many tiles a side, one mesh and one draw a region, each chunk a block of its
        /// vertices: one draw a chunk cost 0.49 ms a frame for 884 of them (2026-12-12).
        /// </summary>
        public const int RegionSide = 4;

        public const int RegionChunks = RegionSide * RegionSide;

        private static ushort[] SharedIndices;

        /// <summary>Every region's triangles: in each chunk's block, two a cell between four vertex middles, wound to face up.</summary>
        public static ushort[] Indices()
        {
            if (SharedIndices != null)
            {
                return SharedIndices;
            }

            const int side = FloorLiquidMeshJob.VertexSide;
            SharedIndices = new ushort[RegionChunks * CellCount * 6];
            int n = 0;
            for (int block = 0; block < RegionChunks; block++)
            {
                int first = block * FloorLiquidMeshJob.VertexCount;
                for (int cell = 0; cell < CellCount; cell++)
                {
                    ushort here = (ushort)(first + cell / Side * side + cell % Side);
                    ushort right = (ushort)(here + 1);
                    ushort front = (ushort)(here + side);
                    ushort frontRight = (ushort)(front + 1);
                    SharedIndices[n++] = here;
                    SharedIndices[n++] = front;
                    SharedIndices[n++] = frontRight;
                    SharedIndices[n++] = here;
                    SharedIndices[n++] = frontRight;
                    SharedIndices[n++] = right;
                }
            }

            return SharedIndices;
        }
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

        /// <summary>Metres it stands over its mound, flat, for what it holds over its film (<see cref="FloorLiquidMound.Level"/>).</summary>
        public float Level;

        /// <summary>Its tile's sides liquid runs through, as in <see cref="FloorLiquidMound.Reaches"/>: the others hold it in.</summary>
        public byte Open;

        /// <summary>Its tile's sides it runs off into space over, and on past out over the void (<see cref="FloorLiquidOutflow"/>).</summary>
        public byte Spill;

        /// <summary>
        /// Its tile's sides shut by a wall or a shut door, which its level is drawn on into, out of sight; the other shut sides
        /// are edges with floor beyond, which it stops just past.
        /// </summary>
        public byte Solid;

        /// <summary>
        /// How much of it lies whole, as a puddle: 1 while the tiles beside are dry, 0 once they hold as much (a film run thin
        /// over the floor, which breaks into patches).
        /// </summary>
        public float Whole;

        public FloorLiquidLook Look;
    }

    /// <summary>One corner of a chunk's surface mesh, as the liquid shader reads it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FloorLiquidVertex
    {
        public float3 Position;
        public float3 Normal;

        /// <summary>
        /// x: metres of liquid here; y, z: how fast the wind drives it along world X and Z, in metres per second; w: how much of
        /// it is frozen, less how strongly it burns (<see cref="FloorLiquidLook.Heat"/>).
        /// </summary>
        public float4 Data;

        /// <summary>
        /// The look of the mounds here (<see cref="FloorLiquidLook"/>), each times how much of it lies here: the sum of that is
        /// in <see cref="Surface"/>'s w, and the shader divides by it, so a vertex past a pool's edge takes nothing off its
        /// colour.
        /// </summary>
        public half4 Deep;
        public half4 Thin;
        public half4 Surface;

        /// <summary>
        /// x: how mixed the colours of its lumps are, y: how much of it lies whole (<see cref="FloorLiquidBlob.Whole"/>), z: how
        /// streaked it is, w: how much it holds together (<see cref="FloorLiquidLook.Sheet"/>); each times how much lies here,
        /// as <see cref="Surface"/>.
        /// </summary>
        public half4 Bits;

        /// <summary>What marks it (<see cref="FloorLiquidLook.Marks"/>), times how much lies here, as <see cref="Surface"/>.</summary>
        public half4 Marks;

        /// <summary>
        /// What it hovers by without gravity. x: how firmly the floor holds it, frozen on or dried on, 0 to 1: it stays down.
        /// y: the pools' level here in metres, before its bank: smooth past the pool's edge. z, w: the lean along world X and Z
        /// of the thin mounds alone, without that bank.
        /// </summary>
        public half4 Held;
    }

    /// <summary>
    /// A chunk's surface, one job index each: the depth at every cell is the sum of the mounds of the wet tiles round it,
    /// each mound <c>(1 − (d / r)²)²</c> of the peak depth, so the mounds of tiles side by side run together into one
    /// pool. A wet tile's mound lies only on its own tile and the tiles it is open to (no wall or shut door between), so a
    /// pool stops straight along a wall: a little way inside it, so no edge stands short of a wall or a shut door's
    /// panel. Vertices stand on the floor raised by the depth and carry it for the shader, which cuts the edge where it
    /// runs out; normals come from the surface with the depth exaggerated, so a pool's rounded rim catches the light.
    /// They carry the mounds' looks too, so one liquid fades into the next where pools of both meet. Where there is no
    /// floor, a pool that spills into space over a side runs on out over the void as a thinning sheet of itself
    /// (<see cref="FloorLiquidOutflow"/>). Chunks meet without a seam: each has the row and column past its +X and +Z
    /// borders.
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

        // The cells read: the chunk's own (0 … Side − 1), the +X/+Z row (Side) and one more all round for the normals (−1,
        // Side + 1).
        private const int Padded = Side + 3;

        /// <summary>The cells one worker needs.</summary>
        public const int ScratchCells = Padded * Padded;

        /// <summary>Per chunk: the ground slots of the 3 × 3 chunks round it, row by row from −X−Z, −1 where unsampled.</summary>
        [ReadOnly] public NativeArray<int> Around;

        /// <summary>Per chunk: the floor height to use where none was found.</summary>
        [ReadOnly] public NativeArray<float> BaseY;

        /// <summary>Per chunk: world X and Z of its −X−Z corner.</summary>
        [ReadOnly] public NativeArray<float2> Origin;

        /// <summary>Per chunk: metres from its region's −X−Z corner to its own (<see cref="FloorLiquidCells.RegionSide"/>).</summary>
        [ReadOnly] public NativeArray<float2> Offset;

        /// <summary>Per chunk: the wet tiles in the 5 × 5 round it, row by row from −2, −2.</summary>
        [ReadOnly] public NativeArray<FloorLiquidBlob> Blobs;

        /// <summary>Per chunk: for each of the 3 × 3 tiles its cells lie on, a bit per blob that may lie there.</summary>
        [ReadOnly] public NativeArray<int> Allowed;

        [ReadOnly] public NativeArray<float> Ground;

        [NativeDisableParallelForRestriction] public NativeArray<FloorLiquidVertex> Vertices;

        /// <summary>Per chunk: lowest and highest vertex, and the deepest.</summary>
        [NativeDisableParallelForRestriction] public NativeArray<float3> Extents;

        /// <summary>
        /// Every worker's cells, <see cref="ScratchCells"/> each, by <see cref="Worker"/>. Not <c>Allocator.Temp</c>: 20 KB taken
        /// and freed a mesh on every worker at once went through Unity's shared heap, and a worker's cells were unmapped under
        /// it as another released the heap's block (a SIGSEGV in the perf run, 2026-12-15; Unity 6000.3.28f1).
        /// </summary>
        [NativeDisableParallelForRestriction] public NativeArray<Cell> Scratch;

        [NativeSetThreadIndex] public int Worker;

        public float PeakDepth;
        public float Lift;
        public float NormalExaggeration;

        /// <summary>The sum of mound heights inside which no edge is cut: a pool's level rises from there, over <see cref="LevelBank"/>.</summary>
        public float LevelFrom;

        // How far over the cut the summed mounds run before a pool stands at its full level: its rounded bank.
        private const float LevelBank = 0.15f;

        // Metres a tile's level runs on past a side shut by a wall or a shut door, so it ends out of sight inside it rather than
        // standing short of what is seen: an airlock's panel stands a third of a metre into its tile, and is thickest at the
        // tile's middle, which this stops just short of. A thin wall's middle hides it the same way.
        private const float SolidPast = 0.41f;

        // Metres it runs on past a side shut by an edge with floor beyond (a window on the edge): just into it, so none shows
        // on the other side.
        private const float EdgePast = 0.05f;

        // Metres either side of an open side over which a level held in by the other sides hands over to the tile beside, so
        // it runs on smoothly rather than stepping down there. Along a wall the two holds add up to the whole across the side,
        // so the level stays up against the wall rather than dipping at every tile's side.
        private const float HeldOverlap = 0.25f;

        internal struct Cell
        {
            public float Ground;
            public float Depth;

            // Metres of the depth that are the pools' flat level, not their thin mounds.
            public float Level;

            // That level before its bank: as high at the pool's edge as in its middle (FloorLiquidVertex.Held).
            public float Pooled;
            public float2 Run;

            // Frozen, burning and dried, as the run is: by how high each mound stands.
            public float3 Heat;

            // The looks of the mounds here, each times how high it stands, and the sum of those heights in Surface's w.
            public float4 Deep;
            public float4 Thin;
            public float4 Surface;
            public float4 Bits;
            public float4 Marks;
        }

        public void Execute(int index)
        {
            NativeArray<Cell> cells = Scratch.GetSubArray(Worker * ScratchCells, ScratchCells);
            float fallback = BaseY[index];

            for (int pz = 0; pz < Padded; pz++)
            {
                for (int px = 0; px < Padded; px++)
                {
                    int x = px - 1;
                    int z = pz - 1;
                    float2 ground = GroundAt(index, x, z, fallback);
                    Cell cell;
                    if (ground.y > 0f)
                    {
                        cell = LiquidAt(index, x, z);
                        cell.Ground = ground.x;
                    }
                    else
                    {
                        cell = OffTheEdge(index, x, z, ground.x, fallback);
                    }

                    cells[pz * Padded + px] = cell;
                }
            }

            float lowest = float.MaxValue;
            float highest = float.MinValue;
            float deepest = 0f;
            int first = index * VertexCount;
            const float twoCells = 2f * CellSize;
            float2 offset = Offset[index];

            for (int vz = 0; vz < VertexSide; vz++)
            {
                for (int vx = 0; vx < VertexSide; vx++)
                {
                    Cell here = cells[(vz + 1) * Padded + vx + 1];
                    Cell left = cells[(vz + 1) * Padded + vx];
                    Cell right = cells[(vz + 1) * Padded + vx + 2];
                    Cell back = cells[vz * Padded + vx + 1];
                    Cell front = cells[(vz + 2) * Padded + vx + 1];
                    float3 normal = math.normalize(new float3(-(Surface(right) - Surface(left)) / twoCells, 1f,
                        -(Surface(front) - Surface(back)) / twoCells));
                    float2 lean = new float2(Rise(left) - Rise(right), Rise(back) - Rise(front)) / twoCells;

                    float y = here.Ground + Lift + here.Depth;
                    lowest = math.min(lowest, y);
                    highest = math.max(highest, y);
                    deepest = math.max(deepest, here.Depth);

                    Vertices[first + vz * VertexSide + vx] = new FloorLiquidVertex
                    {
                        Position = new float3(offset.x + (vx + 0.5f) * CellSize, y, offset.y + (vz + 0.5f) * CellSize),
                        Normal = normal,
                        Data = new float4(here.Depth, here.Run, here.Heat.x - here.Heat.y),
                        Deep = new half4(here.Deep),
                        Thin = new half4(here.Thin),
                        Surface = new half4(here.Surface),
                        Bits = new half4(here.Bits),
                        Marks = new half4(here.Marks),
                        Held = new half4(new float4(FloorLiquidLook.Held(here.Heat), here.Pooled, lean)),
                    };
                }
            }

            Extents[index] = new float3(lowest, highest, deepest);
        }

        // The liquid at a cell counted from this chunk's corner: the mounds of the blobs allowed on its tile.
        private Cell LiquidAt(int index, int x, int z)
        {
            int tileX = x < 0 ? 0 : x >= Side ? 2 : 1;
            int tileZ = z < 0 ? 0 : z >= Side ? 2 : 1;
            int allowed = Allowed[index * FloorLiquidCells.CellTiles + tileZ * 3 + tileX];
            Cell cell = default;
            float2 at = Origin[index] + new float2((x + 0.5f) * CellSize, (z + 0.5f) * CellSize);
            float sum = 0f;

            float levelWeight = 0f;
            for (int b = 0; b < Sources; b++)
            {
                // A blob lies on its own tile and on past its sides (IsOnOwn), and on the tiles it is allowed.
                FloorLiquidBlob blob = Blobs[index * Sources + b];
                if (blob.Radius <= 0f)
                {
                    continue;
                }

                float2 middle = Origin[index] + new float2(b % 5 - 1.5f, b / 5 - 1.5f);
                bool onOwn = IsOnOwn(index, b, blob, at - middle);
                if (!onOwn && (allowed & (1 << b)) == 0)
                {
                    continue;
                }

                // Drawn down toward a side it runs off into space over, where it leaves the floor as a sheet (OffTheEdge).
                float level = blob.Spill != 0 ? blob.Level * FloorLiquidOutflow.DrawnDown(blob.Spill, at - middle) : blob.Level;
                if (onOwn && blob.Level > 0f)
                {
                    float held = HeldIn(index, b, blob, middle, at);
                    levelWeight += held;
                    cell.Level += level * held;
                }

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
                levelWeight += height;
                cell.Level += level * height;
                cell.Run += blob.Run * height;
                cell.Heat += blob.Look.Heat * height;
                cell.Deep += blob.Look.Deep * height;
                cell.Thin += blob.Look.Thin * height;
                cell.Surface += blob.Look.Surface * height;
                cell.Bits += BitsOf(blob) * height;
                cell.Marks += blob.Look.Marks * height;
            }

            // The pools' levels, each as much as it lies here, standing inside the cut edge so a deep pool is no wider and its
            // outline is cut on the thin mounds, smooth: cut on a steep bank it would follow the cells.
            cell.Pooled = cell.Level / math.max(levelWeight, 1e-5f);
            cell.Level = cell.Pooled * math.smoothstep(LevelFrom, LevelFrom + LevelBank, levelWeight);
            cell.Depth = sum * PeakDepth + cell.Level;
            cell.Run /= math.max(sum, 1e-5f);
            cell.Heat /= math.max(sum, 1e-5f);
            return cell;
        }

        // Whether a point (from a blob's tile's middle) is on the blob's own tile as it is drawn: the tile, on past its shut
        // sides (SolidPast, EdgePast), and over its open sides by HeldOverlap, where the tile beside takes its level over. A
        // corner past a wall one way and an open side the other is the wall beside the next tile, so only where that tile
        // has the same wall: else it may be floor, in another room.
        private bool IsOnOwn(int index, int b, in FloorLiquidBlob blob, float2 from)
        {
            int sideX = from.x > 0.5f ? 2 : from.x < -0.5f ? 8 : 0;
            int sideZ = from.y > 0.5f ? 1 : from.y < -0.5f ? 4 : 0;
            if ((sideX != 0 && math.abs(from.x) > 0.5f + Reach(blob, sideX)) || (sideZ != 0 && math.abs(from.y) > 0.5f + Reach(blob, sideZ)))
            {
                return false;
            }

            if (sideX == 0 || sideZ == 0)
            {
                return true;
            }

            bool openX = (blob.Open & sideX) != 0;
            bool openZ = (blob.Open & sideZ) != 0;
            if (openX == openZ)
            {
                // Inside the walls round a corner; past two open sides it holds nothing (HeldIn).
                return !openX;
            }

            int column = b % 5 + (openX ? (sideX == 2 ? 1 : -1) : 0);
            int row = b / 5 + (openZ ? (sideZ == 1 ? 1 : -1) : 0);
            if (column < 0 || column > 4 || row < 0 || row > 4)
            {
                return false;
            }

            FloorLiquidBlob beside = Blobs[index * Sources + row * 5 + column];
            return beside.Radius > 0f && (beside.Solid & (openX ? sideZ : sideX)) != 0;
        }

        // Metres a blob's tile is drawn on past one side (a bit of Open's).
        private static float Reach(in FloorLiquidBlob blob, int side) =>
            (blob.Open & side) != 0 ? HeldOverlap : (blob.Solid & side) != 0 ? SolidPast : EdgePast;

        // A deep pool shut in by its tile's sides stands against them: its mound mirrored across the closed side nearest on
        // each axis, and across the corner between two, so its level reaches the walls and corners rather than sinking where
        // its own mound runs out, and on past them (SolidPast, EdgePast). The hold hands over across the tile's open sides
        // (HeldOverlap), where the tile beside, held or not, takes the level on without a step. Open toward a corner with deep
        // tiles on both sides of it and across it, inside a flood, the tile is held to that corner as it is: four tiles'
        // mounds each run thin there, and left a gap where they met (owner, 2026-12-13).
        private float HeldIn(int index, int b, in FloorLiquidBlob blob, float2 middle, float2 at)
        {
            bool towardX = at.x > middle.x;
            bool towardZ = at.y > middle.y;
            bool shutX = (blob.Open & (towardX ? 2 : 8)) == 0;
            bool shutZ = (blob.Open & (towardZ ? 1 : 4)) == 0;
            int stepX = towardX ? 1 : -1;
            int stepZ = towardZ ? 1 : -1;
            bool flooded = !shutX && !shutZ && IsDeep(index, b, stepX, 0) && IsDeep(index, b, 0, stepZ) && IsDeep(index, b, stepX, stepZ);
            if (!shutX && !shutZ && !flooded)
            {
                return 0f;
            }

            float2 from = at - middle;
            float fade = 1f;
            fade *= (blob.Open & 2) != 0 ? math.smoothstep(-HeldOverlap, HeldOverlap, 0.5f - from.x) : 1f;
            fade *= (blob.Open & 8) != 0 ? math.smoothstep(-HeldOverlap, HeldOverlap, 0.5f + from.x) : 1f;
            fade *= (blob.Open & 1) != 0 ? math.smoothstep(-HeldOverlap, HeldOverlap, 0.5f - from.y) : 1f;
            fade *= (blob.Open & 4) != 0 ? math.smoothstep(-HeldOverlap, HeldOverlap, 0.5f + from.y) : 1f;
            if (fade <= 0f)
            {
                return 0f;
            }

            if (flooded)
            {
                return fade;
            }

            float2 wall = middle + new float2(towardX ? 0.5f : -0.5f, towardZ ? 0.5f : -0.5f);
            float2 mirrored = 2f * wall - blob.Centre;
            float held = 0f;
            if (shutX)
            {
                held += Mound(at, new float2(mirrored.x, blob.Centre.y), blob.Radius);
            }

            if (shutZ)
            {
                held += Mound(at, new float2(blob.Centre.x, mirrored.y), blob.Radius);
            }

            if (shutX && shutZ)
            {
                held += Mound(at, mirrored, blob.Radius);
            }

            return held * fade;
        }

        // Whether the tile (dx, dz) from blob b's stands over its film: drawn with a level of its own.
        private bool IsDeep(int index, int b, int dx, int dz)
        {
            int column = b % 5 + dx;
            int row = b / 5 + dz;
            return column >= 0 && column <= 4 && row >= 0 && row <= 4 && Blobs[index * Sources + row * 5 + column].Level > 0f;
        }

        // A cell with no floor under it: the sheets of the pools that spill over a side toward it, run on out over the void.
        // Each is the pool where it leaves the floor, straight back from here on its tile's edge row, so it goes on from
        // there without a step, thinning outward in tongues (FloorLiquidOutflow) and running outward for its streaks; the
        // deepest where two meet. Its ground is that floor, sunk the further out it lies. A sheet runs on over a second
        // tile, whose chunk can't read that edge row: from FloorLiquidOutflow.HandOver out it is the pool's own blob where
        // it leaves the floor (Leaving) on every chunk, so the two tiles' parts meet without a step.
        private Cell OffTheEdge(int index, int x, int z, float ground, float fallback)
        {
            Cell best = default;
            best.Ground = ground;
            bool grounded = false;
            float2 corner = Origin[index];
            float2 at = corner + new float2((x + 0.5f) * CellSize, (z + 0.5f) * CellSize);
            float edgeCut = LevelFrom * PeakDepth;
            const float inset = 0.5f - 0.5f * CellSize;
            for (int b = 0; b < Sources; b++)
            {
                FloorLiquidBlob blob = Blobs[index * Sources + b];
                if (blob.Spill == 0 || blob.Radius <= 0f)
                {
                    continue;
                }

                float2 middle = corner + new float2(b % 5 - 1.5f, b / 5 - 1.5f);
                for (int side = 0; side < 4; side++)
                {
                    float2 toward = FloorLiquidOutflow.Toward(side);
                    float2 across = new(toward.y, -toward.x);
                    float past = math.dot(at - middle, toward) - 0.5f;
                    float along = math.dot(at - middle, across);
                    float beyond = math.abs(along) - 0.5f;
                    if ((blob.Spill & (1 << side)) == 0 || past <= 0f || past >= FloorLiquidOutflow.Reach
                        || beyond >= FloorLiquidOutflow.Taper)
                    {
                        continue;
                    }

                    float2 brinkAt = middle + toward * inset + across * math.clamp(along, -inset, inset);
                    int brinkX = (int)math.floor((brinkAt.x - corner.x) / CellSize);
                    int brinkZ = (int)math.floor((brinkAt.y - corner.y) / CellSize);
                    bool isNear = brinkX >= -Side && brinkX < 2 * Side && brinkZ >= -Side && brinkZ < 2 * Side;
                    float2 brinkGround = isNear ? GroundAt(index, brinkX, brinkZ, fallback) : new float2(fallback, 1f);
                    if (brinkGround.y <= 0f)
                    {
                        continue;
                    }

                    float handOver = isNear ? math.smoothstep(FloorLiquidOutflow.HandOver.x, FloorLiquidOutflow.HandOver.y, past) : 1f;
                    float share = math.saturate(past / FloorLiquidOutflow.TongueReach(math.dot(at, across), math.dot(middle, toward)));
                    float sunk = math.lerp(brinkGround.x, fallback, handOver) - FloorLiquidOutflow.Sunk(share);
                    if (!grounded)
                    {
                        best.Ground = sunk;
                        grounded = true;
                    }

                    Cell brink = default;
                    if (share < 1f)
                    {
                        brink = Leaving(blob, brinkAt, middle);
                        brink = handOver < 1f ? Blend(LiquidAt(index, brinkX, brinkZ), brink, handOver) : brink;
                    }

                    float taper = math.smoothstep(FloorLiquidOutflow.Taper, 0f, beyond);
                    float depth = brink.Depth > 0f ? FloorLiquidOutflow.Depth(brink.Depth, share, edgeCut) * taper : 0f;
                    if (depth <= best.Depth)
                    {
                        continue;
                    }

                    best = brink;
                    best.Ground = sunk;
                    best.Depth = depth;
                    best.Level = brink.Level * (1f - share) * (1f - share) * taper;
                    best.Run = brink.Run + toward * FloorLiquidOutflow.Outward(share);
                }
            }

            return best;
        }

        // A blob's own cell where it leaves the floor at brinkAt, from it alone: its mound, unlobed, and its level drawn down
        // there, as LiquidAt finds it on its own tile.
        private Cell Leaving(in FloorLiquidBlob blob, float2 brinkAt, float2 middle)
        {
            float height = math.max(Mound(brinkAt, blob.Centre, blob.Radius), 0.05f);
            float level = blob.Level * FloorLiquidOutflow.DrawnDown(blob.Spill, brinkAt - middle);
            return new Cell
            {
                Depth = height * PeakDepth + level,
                Level = level,
                Pooled = level,
                Run = blob.Run,
                Heat = blob.Look.Heat,
                Deep = blob.Look.Deep * height,
                Thin = blob.Look.Thin * height,
                Surface = blob.Look.Surface * height,
                Bits = BitsOf(blob) * height,
                Marks = blob.Look.Marks * height,
            };
        }

        private static float4 BitsOf(in FloorLiquidBlob blob) => new(blob.Look.Speckle, blob.Whole, blob.Look.Sheet.x, blob.Look.Sheet.y);

        private static Cell Blend(in Cell from, in Cell to, float share)
        {
            return new Cell
            {
                Ground = math.lerp(from.Ground, to.Ground, share),
                Depth = math.lerp(from.Depth, to.Depth, share),
                Level = math.lerp(from.Level, to.Level, share),
                Pooled = math.lerp(from.Pooled, to.Pooled, share),
                Run = math.lerp(from.Run, to.Run, share),
                Heat = math.lerp(from.Heat, to.Heat, share),
                Deep = math.lerp(from.Deep, to.Deep, share),
                Thin = math.lerp(from.Thin, to.Thin, share),
                Surface = math.lerp(from.Surface, to.Surface, share),
                Bits = math.lerp(from.Bits, to.Bits, share),
                Marks = math.lerp(from.Marks, to.Marks, share),
            };
        }

        private static float Mound(float2 at, float2 centre, float radius)
        {
            float t = math.lengthsq(at - centre) / (radius * radius);
            return t < 1f ? (1f - t) * (1f - t) : 0f;
        }

        // Only the thin mounds are exaggerated for the light: a level's bank is steep enough.
        private float Surface(in Cell cell)
        {
            return cell.Ground + Rise(cell) + cell.Level;
        }

        private float Rise(in Cell cell) => (cell.Depth - cell.Level) * NormalExaggeration;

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
