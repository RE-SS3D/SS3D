#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Builds and draws the meshes for the wet tiles <see cref="FloorLiquidView"/> eases. Each floor tile near liquid has a
    /// mesh of its own (a chunk), built again only while the liquid on or beside it moves, and packed with the chunks round it
    /// into a region (<see cref="FloorLiquidCells.RegionSide"/>): one mesh and one draw a region. A build is a
    /// Burst job (<see cref="FloorLiquidMeshJob"/>), scheduled as the frame's liquid is eased and finished as the next
    /// frame's is, so it runs on the worker threads behind the rest of the frame and its drawing. A mesh shows its new shape
    /// a frame late; builds are 30 a second at most, so it doesn't show.
    /// </summary>
    internal static class FloorLiquidMeshes
    {
        // The four sides as Open's bits are (0 +Z, 1 +X, 2 −Z, 3 −X), and metres a mound leans its middle down a full run.
        private static readonly Vector2Int[] FlowSides = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };
        private const float FlowLean = 0.15f;
        private const float FlowFromShare = 0.05f;

        private static readonly ProfilerMarker SampleMarker = new("FloorLiquidView.Sample");
        private static readonly ProfilerMarker DrawMarker = new("FloorLiquidView.Draw");

        // On a build's scheduling and its finishing both: the time the meshes take on the main thread.
        private static readonly ProfilerMarker MeshMarker = new("FloorLiquidView.BuildMeshes");

        // Floor tiles sampled a frame at most: a big pour shows over a few frames instead of one long one.
        private const int MostSampledAFrame = 6;

        // Metres from its tile's middle a drawn-out mound may reach: the tiles beside it are all it may lie on.
        private const float FurthestReach = 1.45f;

        // Seconds between mesh builds: a pool spreads slowly enough that building faster than this doesn't show.
        private const float BuildSeconds = 1f / 30f;

        // Metres the surface floats over the floor, and how much steeper than it is its normals are taken.
        private const float Lift = 0.0025f;
        private const float NormalExaggeration = 10f;

        // The depth the material cuts the edge at, if it doesn't say.
        private const float DefaultEdgeDepth = 0.001f;
        private const float DefaultEdgeNoise = 0.5f;

        private static readonly int EdgeDepthId = Shader.PropertyToID("_EdgeDepth");
        private static readonly int EdgeNoiseId = Shader.PropertyToID("_EdgeNoise");
        private static readonly int PeakDepthId = Shader.PropertyToID("_LiquidPeakDepth");

        private const MeshUpdateFlags Uploading = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds
                                                  | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        internal static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord4, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord5, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord6, VertexAttributeFormat.Float16, 4),
        };

        [RoundScoped]
        private static readonly CellMap<Chunk> Chunks = new();

        // Each wet tile's mound and the tiles round it that it may lie on, worked out once a build for the 25 meshes round it.
        [RoundScoped]
        private static readonly CellMap<(FloorLiquidBlob Blob, int Reaches)> Sources = new();
        private static readonly Queue<Chunk> Unsampled = new();
        private static readonly List<Chunk> Building = new();
        private static readonly List<Chunk> Unwanted = new();
        private static readonly Stack<int> FreeSlots = new();
        private static readonly Stack<Mesh> SpareMeshes = new();

        // By the region's first tile.
        [RoundScoped]
        private static readonly CellMap<Region> Regions = new();

        // Regions whose chunks were drawn or hidden since their bounds were last worked out.
        private static readonly List<Region> Reshaped = new();

        // A chunk's block of vertices, all at its region's corner: a chunk not drawn has no triangles to raster.
        private static NativeArray<FloorLiquidVertex> Collapsed;

        private static NativeList<float> Ground;

        // The mesh job's working cells, every worker's (FloorLiquidMeshJob.Scratch), kept between builds.
        private static NativeArray<FloorLiquidMeshJob.Cell> Scratch;
        private static int SlotCount;
        private static float SinceBuilt;

        // The build scheduled last frame, finished as this one's liquid is eased: waiting for it where it was scheduled was
        // half the time the meshes took on the main thread with 514 tiles flooded, and still a quarter waiting for it before
        // the same frame's drawing (2026-12-12). It holds the build's arrays.
        private static FloorLiquidMeshJob Job;
        private static JobHandle Pending;
        private static bool IsPending;
        private static float PendingEdgeDepth;

        /// <summary>Floor tiles with a mesh, drawn or not (the performance run's leak check).</summary>
        internal static int Count => Chunks.Count;

        /// <summary>Floor tiles with a mesh drawn this frame.</summary>
        internal static int DrawnCount
        {
            get
            {
                int drawn = 0;
                foreach (Chunk chunk in Chunks.Values)
                {
                    drawn += chunk.Drawn ? 1 : 0;
                }

                return drawn;
            }
        }

        private sealed class Chunk
        {
            public TileCoord Tile;
            public int Slot = -1;

            // Waiting in Unsampled for its first look at the ground, or for another as its floor arrived.
            public bool IsUnsampled;
            public float FloorY;
            public bool Dirty;
            public bool Drawn;

            // Its region and its block of the region's vertices, and its bounds from the region's corner while drawn.
            public Region Region;
            public int Block;
            public Bounds Bounds;
        }

        private sealed class Region
        {
            public TileCoord Key;
            public Mesh Mesh;
            public readonly Chunk[] Chunks = new Chunk[FloorLiquidCells.RegionChunks];
            public int Count;
            public int Drawn;
            public bool IsReshaped;
            public Bounds Bounds;
            public Matrix4x4 Placement;
            public MaterialPropertyBlock Deck;
        }

        /// <summary>Samples the floor under new meshes and, every <see cref="BuildSeconds"/>, schedules a build of those whose liquid moved.</summary>
        internal static void Tick(FloorLiquidCatalog catalog, float deltaTime)
        {
            SampleSome();
            SinceBuilt += deltaTime;
            if (SinceBuilt >= BuildSeconds)
            {
                SinceBuilt = 0f;
                Schedule(catalog);
            }
        }

        /// <summary>Drops every mesh (play stops, the client leaves).</summary>
        internal static void Clear()
        {
            Finish();
            foreach (Region region in Regions.Values)
            {
                if (region.Mesh != null)
                {
                    SpareMeshes.Push(region.Mesh);
                }
            }

            Regions.Clear();
            Reshaped.Clear();
            Chunks.Clear();
            Sources.Clear();
            Unsampled.Clear();
            FreeSlots.Clear();
            FloorLiquidGround.Forget();
            SlotCount = 0;
            if (Ground.IsCreated)
            {
                Ground.Clear();
            }
        }

        /// <summary>The meshes draw FloorLiquidView's tiles: its reset clears them too and reports what it found.</summary>
        [SessionReset(StateScope.Round)]
        private static int ClearRound()
        {
            Clear();
            return 0;
        }

        /// <summary>Frees the spare meshes and the floor samples, after <see cref="Clear"/>.</summary>
        internal static void Dispose()
        {
            Finish();
            while (SpareMeshes.Count > 0)
            {
                DestroyMesh(SpareMeshes.Pop());
            }

            if (Ground.IsCreated)
            {
                Ground.Dispose();
            }

            if (Scratch.IsCreated)
            {
                Scratch.Dispose();
            }

            if (Collapsed.IsCreated)
            {
                Collapsed.Dispose();
            }
        }

        /// <summary>Draws every tile's mesh with the catalog's material, or as another layer of it; bounds reach <paramref name="headroom"/> m higher.</summary>
        internal static void Draw(Material layer = null, float headroom = 0f)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            Material material = layer != null ? layer : catalog != null ? catalog.Material : null;
            if (material == null)
            {
                return;
            }

            RenderParams render = new(material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                layer = 0,
            };

            using ProfilerMarker.AutoScope scope = DrawMarker.Auto();
            foreach (Region region in Regions.Values)
            {
                if (region.Drawn == 0 || region.Mesh == null)
                {
                    continue;
                }

                Bounds bounds = region.Bounds;
                bounds.max += Vector3.up * headroom;
                render.matProps = FloorLiquidDeck.Place(region.Key, region.Placement, ref region.Deck, ref bounds, out Matrix4x4 placed);
                render.worldBounds = bounds;
                Graphics.RenderMesh(render, region.Mesh, 0, placed);
            }
        }

        // The tile's own mesh and the eight round it show its liquid, and are built again, and those its sheet runs out over
        // past a side it spills into space over (FloorLiquidOutflow.IsUnderSheet).
        internal static void MarkAround(TileCoord tile, float floorY, byte spill)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    TileCoord key = tile.Offset(dx, dz);
                    if (!IsShownFrom(new Vector2Int(dx, dz), spill))
                    {
                        continue;
                    }

                    if (!Chunks.TryGetValue(key, out Chunk chunk))
                    {
                        chunk = new Chunk { Tile = key, FloorY = floorY };
                        Chunks[key] = chunk;
                        AwaitSample(chunk);
                        Pack(chunk);
                    }

                    chunk.Dirty = true;
                }
            }
        }

        /// <summary>
        /// A client's floor tile spawned: a mesh already there looks at its ground again. Its first look found none if the
        /// liquid came before the floor.
        /// </summary>
        internal static void FloorArrived(TileCoord tile)
        {
            if (Chunks.TryGetValue(tile, out Chunk chunk))
            {
                AwaitSample(chunk);
            }
        }

        /// <summary>Drawn cells of a tile's mesh with ground under them; -1 if it has no mesh, or none sampled yet (tests).</summary>
        internal static int GroundedCells(TileCoord tile)
        {
            if (!Chunks.TryGetValue(tile, out Chunk chunk) || chunk.Slot < 0)
            {
                return -1;
            }

            int grounded = 0;
            for (int cell = 0; cell < FloorLiquidCells.CellCount; cell++)
            {
                grounded += Ground[chunk.Slot * FloorLiquidCells.CellCount + cell] != FloorLiquidCells.NoGround ? 1 : 0;
            }

            return grounded;
        }

        private static void AwaitSample(Chunk chunk)
        {
            if (!chunk.IsUnsampled)
            {
                chunk.IsUnsampled = true;
                Unsampled.Enqueue(chunk);
            }
        }

        // Meshes with no wet tile beside them any more go back to the spares.
        internal static void DropUnwanted()
        {
            Unwanted.Clear();
            foreach (Chunk chunk in Chunks.Values)
            {
                if (!AnyWetAround(chunk.Tile))
                {
                    Unwanted.Add(chunk);
                }
            }

            foreach (Chunk chunk in Unwanted)
            {
                Chunks.Remove(chunk.Tile);
                Unpack(chunk);
                if (chunk.Slot >= 0)
                {
                    FreeSlots.Push(chunk.Slot);
                }
            }

            Rebound();
        }

        // A new chunk takes its block in its region, the region made with a mesh of collapsed blocks if it is the first.
        private static void Pack(Chunk chunk)
        {
            const int side = FloorLiquidCells.RegionSide;
            TileCoord key = chunk.Tile.BlockOf(side);
            if (!Regions.TryGetValue(key, out Region region))
            {
                region = new Region { Key = key, Mesh = TakeMesh() };
                Vector3 corner = new(key.Grid.x - 0.5f, 0f, key.Grid.y - 0.5f);
                region.Placement = Matrix4x4.Translate(corner);
                for (int block = 0; block < FloorLiquidCells.RegionChunks; block++)
                {
                    Collapse(region, block);
                }

                Regions[key] = region;
            }

            chunk.Region = region;
            chunk.Block = (chunk.Tile.Grid.y - key.Grid.y) * side + chunk.Tile.Grid.x - key.Grid.x;
            region.Chunks[chunk.Block] = chunk;
            region.Count++;
        }

        // A dropped chunk leaves its block collapsed, and its region goes back to the spares when it was the last.
        private static void Unpack(Chunk chunk)
        {
            Region region = chunk.Region;
            Hide(chunk);
            region.Chunks[chunk.Block] = null;
            region.Count--;
            if (region.Count > 0)
            {
                return;
            }

            Regions.Remove(region.Key);
            if (region.Mesh != null)
            {
                SpareMeshes.Push(region.Mesh);
            }

            region.Mesh = null;
        }

        private static void Hide(Chunk chunk)
        {
            if (!chunk.Drawn)
            {
                return;
            }

            chunk.Drawn = false;
            chunk.Region.Drawn--;
            Collapse(chunk.Region, chunk.Block);
            MarkReshaped(chunk.Region);
        }

        private static void Collapse(Region region, int block)
        {
            if (region.Mesh == null)
            {
                return;
            }

            if (!Collapsed.IsCreated)
            {
                Collapsed = new NativeArray<FloorLiquidVertex>(FloorLiquidMeshJob.VertexCount, Allocator.Persistent);
                for (int i = 0; i < Collapsed.Length; i++)
                {
                    Collapsed[i] = new FloorLiquidVertex { Normal = new float3(0f, 1f, 0f) };
                }
            }

            region.Mesh.SetVertexBufferData(Collapsed, 0, block * FloorLiquidMeshJob.VertexCount, FloorLiquidMeshJob.VertexCount,
                0, Uploading);
        }

        private static void MarkReshaped(Region region)
        {
            if (!region.IsReshaped)
            {
                region.IsReshaped = true;
                Reshaped.Add(region);
            }
        }

        // Bounds the drawn chunks of every region whose chunks were drawn or hidden.
        private static void Rebound()
        {
            foreach (Region region in Reshaped)
            {
                region.IsReshaped = false;
                Bounds bounds = default;
                bool any = false;
                foreach (Chunk chunk in region.Chunks)
                {
                    if (chunk is not { Drawn: true })
                    {
                        continue;
                    }

                    if (any)
                    {
                        bounds.Encapsulate(chunk.Bounds);
                    }
                    else
                    {
                        bounds = chunk.Bounds;
                        any = true;
                    }
                }

                if (!any || region.Mesh == null)
                {
                    continue;
                }

                region.Mesh.bounds = bounds;
                bounds.center += region.Placement.GetPosition();
                region.Bounds = bounds;
            }

            Reshaped.Clear();
        }

        private static bool AnyWetAround(TileCoord tile)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (FloorLiquidView.TryGetWet(tile.Offset(dx, dz), out FloorLiquidView.Wet wet) && IsShownFrom(new Vector2Int(-dx, -dz), wet.Spill))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Whether a wet tile's liquid shows on the tile offset from it: the eight round it, and under its sheets.
        private static bool IsShownFrom(Vector2Int offset, byte spill) =>
            (Mathf.Abs(offset.x) <= 1 && Mathf.Abs(offset.y) <= 1) || FloorLiquidOutflow.IsUnderSheet(offset, spill);

        internal static void SampleSome()
        {
            if (Unsampled.Count == 0)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = SampleMarker.Auto();
            if (!Ground.IsCreated)
            {
                Ground = new NativeList<float>(Allocator.Persistent);
            }

            NativeArray<float> ground = new(FloorLiquidCells.CellCount, Allocator.Temp);
            for (int sampled = 0; sampled < MostSampledAFrame && Unsampled.Count > 0; sampled++)
            {
                Chunk chunk = Unsampled.Dequeue();
                if (!Chunks.TryGetValue(chunk.Tile, out Chunk live) || live != chunk)
                {
                    sampled--;
                    continue;
                }

                // One looking again keeps its slot, so its mesh stays drawn meanwhile.
                chunk.IsUnsampled = false;
                if (chunk.Slot < 0 && FreeSlots.Count > 0)
                {
                    chunk.Slot = FreeSlots.Pop();
                }
                else if (chunk.Slot < 0)
                {
                    chunk.Slot = SlotCount++;
                    Ground.ResizeUninitialized(SlotCount * FloorLiquidCells.CellCount);
                }

                FloorLiquidGround.Sample(chunk.Tile, chunk.FloorY, ground);
                NativeArray<float>.Copy(ground, 0, Ground.AsArray(), chunk.Slot * FloorLiquidCells.CellCount,
                    FloorLiquidCells.CellCount);

                // The meshes round it read its floor at their borders.
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (Chunks.TryGetValue(chunk.Tile.Offset(dx, dz), out Chunk beside))
                        {
                            beside.Dirty = true;
                        }
                    }
                }
            }

            ground.Dispose();
        }

        private static void Schedule(FloorLiquidCatalog catalog)
        {
            Building.Clear();
            foreach (Chunk chunk in Chunks.Values)
            {
                if (chunk.Dirty && chunk.Slot >= 0)
                {
                    Building.Add(chunk);
                    chunk.Dirty = false;
                }
            }

            if (Building.Count == 0)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = MeshMarker.Auto();
            Sources.Clear();
            int count = Building.Count;
            NativeArray<int> around = new(count * 9, Allocator.TempJob);
            NativeArray<float> baseY = new(count, Allocator.TempJob);
            NativeArray<float2> origin = new(count, Allocator.TempJob);
            NativeArray<float2> offset = new(count, Allocator.TempJob);
            NativeArray<FloorLiquidBlob> blobs = new(count * FloorLiquidCells.Sources, Allocator.TempJob);
            NativeArray<int> allowed = new(count * FloorLiquidCells.CellTiles, Allocator.TempJob);
            NativeArray<FloorLiquidVertex> vertices = new(count * FloorLiquidMeshJob.VertexCount, Allocator.TempJob,
                NativeArrayOptions.UninitializedMemory);
            NativeArray<float3> extents = new(count, Allocator.TempJob);

            float edgeDepth = catalog.Material != null && catalog.Material.HasProperty(EdgeDepthId)
                ? catalog.Material.GetFloat(EdgeDepthId)
                : DefaultEdgeDepth;
            float edgeNoise = catalog.Material != null && catalog.Material.HasProperty(EdgeNoiseId)
                ? catalog.Material.GetFloat(EdgeNoiseId)
                : DefaultEdgeNoise;

            // A lone mound's edge is cut where its depth falls to the edge depth: this share of its radius.
            float peak = Mathf.Max(catalog.PeakDepth, edgeDepth * 1.5f);
            float cutAt = Mathf.Sqrt(1f - Mathf.Sqrt(edgeDepth / peak));
            Shader.SetGlobalFloat(PeakDepthId, peak);

            for (int i = 0; i < count; i++)
            {
                Chunk chunk = Building[i];
                baseY[i] = chunk.FloorY;
                origin[i] = new float2(chunk.Tile.Grid.x - 0.5f, chunk.Tile.Grid.y - 0.5f);
                offset[i] = new float2(chunk.Block % FloorLiquidCells.RegionSide, chunk.Block / FloorLiquidCells.RegionSide);
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        around[i * 9 + (dz + 1) * 3 + dx + 1] =
                            Chunks.TryGetValue(chunk.Tile.Offset(dx, dz), out Chunk beside)
                                ? beside.Slot
                                : -1;
                    }
                }

                FillBlobs(i, chunk.Tile, catalog, cutAt, blobs, allowed);
            }

            if (!Scratch.IsCreated)
            {
                Scratch = new NativeArray<FloorLiquidMeshJob.Cell>(JobsUtility.ThreadIndexCount * FloorLiquidMeshJob.ScratchCells,
                    Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }

            Job = new FloorLiquidMeshJob
            {
                Around = around,
                BaseY = baseY,
                Origin = origin,
                Offset = offset,
                Blobs = blobs,
                Allowed = allowed,
                Ground = Ground.AsArray(),
                Vertices = vertices,
                Extents = extents,
                Scratch = Scratch,
                PeakDepth = peak,
                // Past where the wobbled edge may be cut, so the outline is the thin mounds' and a level never floats.
                LevelFrom = edgeDepth * (1f + edgeNoise) / peak,
                Lift = Lift,
                NormalExaggeration = NormalExaggeration,
            };
            Pending = Job.Schedule(count, 1);
            JobHandle.ScheduleBatchedJobs();
            PendingEdgeDepth = edgeDepth;
            IsPending = true;
        }

        /// <summary>
        /// Waits for the build scheduled last frame, if there is one, and hands its meshes their vertices. Called before
        /// anything reads or changes what the build works from: the floor samples and the meshes.
        /// </summary>
        internal static void Finish()
        {
            if (!IsPending)
            {
                return;
            }

            using ProfilerMarker.AutoScope scope = MeshMarker.Auto();
            IsPending = false;
            Pending.Complete();
            for (int i = 0; i < Building.Count; i++)
            {
                Chunk chunk = Building[i];
                Region region = chunk.Region;
                float3 extent = Job.Extents[i];
                if (extent.z <= PendingEdgeDepth || region.Mesh == null)
                {
                    Hide(chunk);
                    continue;
                }

                region.Mesh.SetVertexBufferData(Job.Vertices, i * FloorLiquidMeshJob.VertexCount,
                    chunk.Block * FloorLiquidMeshJob.VertexCount, FloorLiquidMeshJob.VertexCount, 0, Uploading);
                // Bodies wading stir the surface over and under the mesh (FloorLiquidStir).
                float height = Mathf.Max(extent.y - extent.x, 0.01f) + 2f * FloorLiquidStir.MostRise;
                const float across = FloorLiquidMeshJob.VertexSide * FloorLiquidCells.CellSize;
                Vector2 offset = new(chunk.Block % FloorLiquidCells.RegionSide, chunk.Block / FloorLiquidCells.RegionSide);
                chunk.Bounds = new Bounds(new Vector3(offset.x + across * 0.5f, (extent.x + extent.y) * 0.5f, offset.y + across * 0.5f),
                    new Vector3(across, height, across));
                if (!chunk.Drawn)
                {
                    chunk.Drawn = true;
                    region.Drawn++;
                }

                MarkReshaped(region);
            }

            Rebound();
            Job.Around.Dispose();
            Job.BaseY.Dispose();
            Job.Origin.Dispose();
            Job.Offset.Dispose();
            Job.Blobs.Dispose();
            Job.Allowed.Dispose();
            Job.Vertices.Dispose();
            Job.Extents.Dispose();
            Building.Clear();
        }

        // The wet tiles in the 5 × 5 round a chunk as mounds, and which of them may lie on each of the 3 × 3 tiles its
        // cells cover: a mound lies on its own tile, the tiles beside it it is open to, and the corner tiles it reaches
        // round one of those.
        private static void FillBlobs(int index, TileCoord tile, FloorLiquidCatalog catalog, float cutAt,
            NativeArray<FloorLiquidBlob> blobs, NativeArray<int> allowed)
        {
            int firstBlob = index * FloorLiquidCells.Sources;
            int firstTile = index * FloorLiquidCells.CellTiles;
            for (int sz = -2; sz <= 2; sz++)
            {
                for (int sx = -2; sx <= 2; sx++)
                {
                    int b = (sz + 2) * 5 + sx + 2;
                    TileCoord source = tile.Offset(sx, sz);
                    if (!FloorLiquidView.TryGetWet(source, out FloorLiquidView.Wet wet) || wet.Built <= 0f)
                    {
                        blobs[firstBlob + b] = default;
                        continue;
                    }

                    if (!Sources.TryGetValue(source, out (FloorLiquidBlob Blob, int Reaches) known))
                    {
                        known = (Blob(source, wet, catalog, cutAt), wet.BuiltReaches);
                        Sources[source] = known;
                    }

                    blobs[firstBlob + b] = known.Blob;
                    for (int vz = Mathf.Max(-1, sz - 1); vz <= Mathf.Min(1, sz + 1); vz++)
                    {
                        for (int vx = Mathf.Max(-1, sx - 1); vx <= Mathf.Min(1, sx + 1); vx++)
                        {
                            if ((known.Reaches & (1 << ((vz - sz + 1) * 3 + vx - sx + 1))) != 0)
                            {
                                allowed[firstTile + (vz + 1) * 3 + vx + 1] |= 1 << b;
                            }
                        }
                    }
                }
            }
        }

        // A bit for each of the 3 × 3 tiles round a wet tile, itself in the middle, that its mound may lie on.
        private static int ReachesRound(TileCoord tile, byte open)
        {
            int reaches = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (FloorLiquidMound.Reaches(open, FloorLiquidView.OpenAt(tile.Offset(dx, 0)), FloorLiquidView.OpenAt(tile.Offset(0, dz)), dx, dz))
                    {
                        reaches |= 1 << ((dz + 1) * 3 + dx + 1);
                    }
                }
            }

            return reaches;
        }

        // A tile's mound as it was when it last marked the chunks round it (Built, BuiltEntry, BuiltRun, BuiltLook, and what it
        // read off its neighbours then, BuiltFlow, BuiltWhole and BuiltReaches), not as it eases now: every chunk sharing an edge then draws
        // it alike. Read live, a chunk rebuilt for its own reasons took up the litres a neighbour eased since, under the share
        // it must change by to show, and the two edges stood apart: a crack the floor showed through along tile edges, about
        // 2 cm in a flood 1.89 m deep (owner, 2026-12-13). Its flow, wholeness and reach were still read live off its neighbours, and
        // a neighbour that changed rebuilt only the chunks within two of itself, so those three off kept the old mound and
        // the cracks stayed (owner, 2026-12-13).
        private static FloorLiquidBlob Blob(TileCoord tile, FloorLiquidView.Wet wet, FloorLiquidCatalog catalog, float cutAt)
        {
            float litres = wet.Built;
            FloorLiquidLook look = wet.BuiltLook;
            float reach = FloorLiquidMound.Reach(catalog, litres, look.Thickness);
            Vector2 run = wet.BuiltRun + wet.BuiltFlow;
            float driven = Mathf.Clamp01(run.magnitude / FloorLiquidView.FullRun);
            Vector2 centre = FloorLiquidMound.Centre(catalog, wet.BuiltEntry, litres, look.Thickness, driven)
                             + run * (FlowLean * driven / Mathf.Max(run.magnitude, 0.01f));
            float longest = (FurthestReach - centre.magnitude) / Mathf.Max(reach, 0.01f);

            uint hash = Hash(tile.Grid);
            return new FloorLiquidBlob
            {
                Centre = new float2(tile.Grid.x + centre.x, tile.Grid.y + centre.y),
                Radius = reach / Mathf.Max(cutAt, 0.2f),
                Run = run + FloorLiquidOutflow.Pull(catalog, wet.Spill, litres, look.Thickness),
                Stretch = Mathf.Max(Mathf.Min(1f + catalog.WindStretch * driven, longest), 1f),
                Level = FloorLiquidMound.Level(catalog, litres, look.Thickness),
                Open = wet.Open,
                Spill = wet.Spill,
                Solid = wet.Solid,
                Whole = wet.BuiltWhole,
                Lobes = new float4(0.06f + 0.08f * Unit(hash, 0), 6.2832f * Unit(hash, 8), 0.03f + 0.05f * Unit(hash, 16),
                    6.2832f * Unit(hash, 24)),
                Look = look,
            };
        }

        // Which way and how fast the liquid on a tile runs on to its neighbours, as it shows: from what it holds over its film
        // toward each open side whose tile holds less over its own, Flow Run Per Litre metres a second for each litre less
        // past Flow From Litres and FlowFromShare of what it holds. A level pool holds still: a settled flood's tiles are drawn
        // up to a percent apart (ShownRiseShare), and that showed as wind all over still water (owner, 2026-12-13). Drawn as the wind's run is, its bands riding along it and its mound drawn out down it, so
        // liquid running out (a flood let out, a pool sucked into space) is seen going (owner, 2026-12-13).
        private static Vector2 FlowOf(TileCoord tile, FloorLiquidView.Wet wet, FloorLiquidCatalog catalog)
        {
            // Only while what it holds still changes: a settled pool's tiles stay drawn a little apart, and that showed as wind
            // on still water (owner, 2026-12-13). Once it stops easing it is built again without (FloorLiquidView.Tick).
            float head = HeadOf(wet, catalog);
            if (head <= 0f || catalog.FlowRunPerLitre <= 0f || !wet.IsEasing)
            {
                return Vector2.zero;
            }

            float still = catalog.FlowFromLitres + head * FlowFromShare;
            Vector2 flow = Vector2.zero;
            for (int side = 0; side < 4; side++)
            {
                if ((wet.Open & (1 << side)) == 0)
                {
                    continue;
                }

                Vector2Int step = FlowSides[side];
                float there = FloorLiquidView.TryGetWet(tile.Offset(step), out FloorLiquidView.Wet beside) ? HeadOf(beside, catalog) : 0f;
                flow += (Vector2)step * Mathf.Max(head - there - still, 0f);
            }

            return Vector2.ClampMagnitude(flow * catalog.FlowRunPerLitre, FloorLiquidView.FullRun * 1.5f);
        }

        /// <summary>What a tile's mound reads off its neighbours, taken as it marks its chunks (<see cref="Blob"/>).</summary>
        internal static void Snapshot(FloorLiquidView.Wet wet, FloorLiquidCatalog catalog)
        {
            TileCoord tile = wet.Tile;
            wet.BuiltFlow = FlowOf(tile, wet, catalog);
            wet.BuiltReaches = ReachesRound(tile, wet.Open);
            wet.BuiltWhole = Mathf.Clamp01(1f - (LitresAt(tile.Offset(Vector2Int.up)) + LitresAt(tile.Offset(Vector2Int.down))
                                                 + LitresAt(tile.Offset(Vector2Int.left)) + LitresAt(tile.Offset(Vector2Int.right)))
                                           / Mathf.Max(wet.Built * 2f, 0.05f));
        }

        // Litres a tile holds over its film, as last built.
        private static float HeadOf(FloorLiquidView.Wet wet, FloorLiquidCatalog catalog) =>
            Mathf.Max(wet.Built - catalog.FilmLitres * wet.BuiltLook.Thickness, 0f);

        private static float LitresAt(TileCoord tile) => FloorLiquidView.TryGetWet(tile, out FloorLiquidView.Wet wet) ? wet.Built : 0f;

        private static uint Hash(Vector2Int tile)
        {
            uint hash = (uint)tile.x * 73856093u ^ (uint)tile.y * 19349663u;
            hash ^= hash >> 16;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            hash *= 3266489917u;
            hash ^= hash >> 16;
            return hash;
        }

        private static float Unit(uint hash, int shift)
        {
            return ((hash >> shift) & 255u) / 255f;
        }

        private static Mesh TakeMesh()
        {
            if (!FloorLiquidView.IsSupported)
            {
                return null;
            }

            if (SpareMeshes.Count > 0)
            {
                return SpareMeshes.Pop();
            }

            Mesh mesh = new() { name = "Floor Liquid", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(FloorLiquidCells.RegionChunks * FloorLiquidMeshJob.VertexCount, Layout);
            ushort[] indices = FloorLiquidCells.Indices();
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length,
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
            return mesh;
        }

        private static void DestroyMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            if (UnityEngine.Application.isPlaying)
            {
                Object.Destroy(mesh);
            }
            else
            {
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
