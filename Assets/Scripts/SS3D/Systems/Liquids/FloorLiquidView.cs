using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Draws the liquid on the floor tiles that the server sends (<see cref="FloorLiquidSubSystem"/>). Each wet tile shows
    /// a mound of liquid round where it came in, as wide as its litres cover at <see cref="FloorLiquidCatalog.Thickness"/>
    /// and lobed by the tile, and the mounds of tiles side by side run together into one pool. What is drawn eases toward
    /// what the server says, so a pool is seen to spread. In wind a mound slides downwind, drawn out along it, and its
    /// surface breaks into streaks that run the same way. Each mound has the look of the liquids mixed in it
    /// (<see cref="FloorLiquidLook"/>), carried by the mesh, so every liquid is drawn with the one material. Each floor tile
    /// near liquid has a mesh of its own, rebuilt only while the liquid on or beside it moves; one still costs one draw.
    /// </summary>
    public static class FloorLiquidView
    {
        private static readonly ProfilerMarker SampleMarker = new("FloorLiquidView.Sample");
        private static readonly ProfilerMarker MeshMarker = new("FloorLiquidView.BuildMeshes");

        // Floor tiles sampled a frame at most: a big pour shows over a few frames instead of one long one.
        private const int MostSampledAFrame = 6;

        // Litres a tile must move by on screen before the meshes round it are built again, where its litres show only as
        // such: running off into space. Elsewhere they show as its mound's reach and level and its middle (ShapeOf).
        private const float ShownChange = 0.002f;

        // Metres it must slide or reach further by, metres its level must rise by, and metres per second its run must change
        // by, for the same.
        private const float ShownSlide = 0.004f;
        private const float ShownRise = 0.001f;
        private const float ShownRun = 0.02f;

        // How much its look must change by, for the same.
        private const float ShownLook = 0.004f;

        // Metres per second: liquid running this fast is drawn out as far as the catalog says.
        private const float FullRun = 0.8f;

        // Metres from its tile's middle a drawn-out mound may reach: the tiles beside it are all it may lie on.
        private const float FurthestReach = 1.45f;

        // Seconds between mesh builds: a pool spreads slowly enough that building faster than this doesn't show.
        private const float BuildSeconds = 1f / 30f;

        // Metres off a tile's floor that a foot still treads on it.
        private const float FootHeight = 0.3f;

        // Metres the surface floats over the floor, and how much steeper than it is its normals are taken.
        private const float Lift = 0.0025f;
        private const float NormalExaggeration = 10f;

        // The depth the material cuts the edge at, if it doesn't say.
        private const float DefaultEdgeDepth = 0.001f;
        private const float DefaultEdgeNoise = 0.5f;

        private static readonly int EdgeDepthId = Shader.PropertyToID("_EdgeDepth");
        private static readonly int EdgeNoiseId = Shader.PropertyToID("_EdgeNoise");

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
        };

        // As the catalog's ease, under a mop: what it wiped is gone with the stroke, not shrinking away after it.
        private const float WipedEase = 0.06f;

        private static readonly Dictionary<Vector2Int, Wet> Tiles = new();
        private static readonly Dictionary<Vector2Int, Chunk> Chunks = new();

        // Each wet tile's mound and the tiles round it that it may lie on, worked out once a build for the 25 meshes round it.
        private static readonly Dictionary<Vector2Int, (FloorLiquidBlob Blob, int Reaches)> Sources = new();

        /// <summary>Wet tiles this client knows of, and the tile meshes drawn for them (the performance run's leak check).</summary>
        internal static int WetTileCount => Tiles.Count;

        internal static int ChunkCount => Chunks.Count;
        private static readonly Queue<Chunk> Unsampled = new();
        private static readonly List<Vector2Int> Dried = new();
        private static readonly List<Chunk> Building = new();
        private static readonly List<Chunk> Unwanted = new();
        private static readonly Stack<int> FreeSlots = new();
        private static readonly Stack<Mesh> SpareMeshes = new();

        private static NativeList<float> Ground;
        private static int SlotCount;
        private static ushort[] SharedIndices;
        private static float SinceBuilt;

        private sealed class Wet
        {
            public float Target;
            public float Litres;
            public float Built;

            // What its litres showed as when its meshes were last built (ShapeOf).
            public Vector4 BuiltShape;
            public bool Changed;
            public Vector2 Entry;
            public Vector2 BuiltEntry;
            public Vector2 TargetEntry;
            public Vector2 Run;
            public Vector2 BuiltRun;
            public Vector2 TargetRun;
            public float FloorY;
            public byte Open;
            public byte Spill;
            public byte Solid;
            public bool IsWiped;

            // What the server says lies here, and how far it has dried; its look is worked out when it is next drawn.
            public FloorLiquidMix Mix;
            public float Dryness;
            public bool IsLookStale;
            public bool HasLook;
            public FloorLiquidLook Look;
            public FloorLiquidLook BuiltLook;
            public FloorLiquidLook TargetLook;

            public bool HasMoved => (Entry - BuiltEntry).sqrMagnitude >= ShownSlide * ShownSlide
                                    || (Run - BuiltRun).sqrMagnitude >= ShownRun * ShownRun || (Run == Vector2.zero && BuiltRun != Run)
                                    || FloorLiquidLook.Difference(Look, BuiltLook) >= ShownLook;
        }

        private sealed class Chunk
        {
            public Vector2Int Tile;
            public int Slot = -1;
            public float FloorY;
            public Mesh Mesh;
            public bool Dirty;
            public bool Drawn;
            public Bounds WorldBounds;
            public Matrix4x4 Placement;
        }

        /// <summary>False without a graphics device (a dedicated server): nothing is drawn there.</summary>
        public static bool IsSupported => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>Wet tiles drawn or easing away.</summary>
        public static int WetTiles => Tiles.Count;

        /// <summary>Litres drawn now, over every tile.</summary>
        internal static float ShownLitres
        {
            get
            {
                float litres = 0f;
                foreach (Wet wet in Tiles.Values)
                {
                    litres += wet.Litres;
                }

                return litres;
            }
        }

        /// <summary>The fastest any of it runs in the wind, in metres per second.</summary>
        internal static float FastestRun
        {
            get
            {
                float fastest = 0f;
                foreach (Wet wet in Tiles.Values)
                {
                    fastest = Mathf.Max(fastest, wet.Run.magnitude);
                }

                return fastest;
            }
        }

        /// <summary>Floor tiles with a mesh drawn this frame.</summary>
        public static int DrawnChunks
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

        /// <summary>
        /// Litres of a reagent lying on the floor tile under <paramref name="foot"/>, less as they dry, and 0 where its floor
        /// isn't at that height.
        /// </summary>
        public static float WetLitresUnder(Vector3 foot, string reagentId)
        {
            return Tiles.TryGetValue(TileUnder(foot), out Wet wet) && Mathf.Abs(wet.FloorY - foot.y) < FootHeight
                                                                   && FloorLiquidKinds.Current is { } kinds
                                                                   && kinds.TryGetKind(reagentId, out byte kind)
                ? wet.Mix.LitresOf(kind) * (1f - wet.Dryness)
                : 0f;
        }

        /// <summary>What lies on the floor tile under <paramref name="point"/>, and how far what stains there has dried. False if it is dry.</summary>
        internal static bool TryGetAt(Vector3 point, out FloorLiquidMix mix, out float dryness)
        {
            bool isWet = Tiles.TryGetValue(TileUnder(point), out Wet wet) && wet.Target > 0f;
            mix = isWet ? wet.Mix : default;
            dryness = isWet ? wet.Dryness : 0f;
            return isWet;
        }

        internal static Vector2Int TileUnder(Vector3 point) => new(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z));

        /// <summary>Any floor tile is drawn wet.</summary>
        internal static bool HasAny => Tiles.Count > 0;

        /// <summary>Metres the liquid drawn on the tile under <paramref name="point"/> stands over its film (<see cref="FloorLiquidMound.Level"/>).</summary>
        internal static float LevelAt(Vector3 point, FloorLiquidCatalog catalog) =>
            Tiles.TryGetValue(TileUnder(point), out Wet wet) ? FloorLiquidMound.Level(catalog, wet.Litres, wet.Look.Thickness) : 0f;

        /// <summary>Every tile dries up on screen: the server cleared the floors, or is about to send all that is wet.</summary>
        public static void Dry()
        {
            foreach (Wet wet in Tiles.Values)
            {
                wet.Target = 0f;
            }
        }

        /// <summary>A mop went over a tile: what lies there goes at once.</summary>
        internal static void Wipe(Vector2Int tile)
        {
            if (Tiles.TryGetValue(tile, out Wet wet))
            {
                wet.Target = 0f;
                wet.IsWiped = true;
            }
        }

        /// <summary>Takes the tiles that changed on the server; one with no litres dries up on screen.</summary>
        public static void Sync(FloorLiquidTileSnapshot[] changes)
        {
            if (!IsSupported || !UnityEngine.Application.isPlaying || changes == null)
            {
                return;
            }

            FloorLiquidRunner.Ensure();
            foreach (FloorLiquidTileSnapshot tile in changes)
            {
                if (tile.Litres <= 0f)
                {
                    if (Tiles.TryGetValue(tile.Tile, out Wet dried))
                    {
                        dried.Target = 0f;
                    }

                    continue;
                }

                Vector2 entry = new(tile.EntryX / 254f, tile.EntryZ / 254f);
                Vector2 run = new Vector2(tile.RunX, tile.RunZ) * (FloorLiquidTiles.MostRun / 127f);
                if (!Tiles.TryGetValue(tile.Tile, out Wet wet))
                {
                    wet = new Wet { Changed = true, Entry = entry, Run = run };
                    Tiles[tile.Tile] = wet;
                }

                wet.Changed |= tile.Open != wet.Open || tile.Spill != wet.Spill || tile.Solid != wet.Solid;
                wet.Target = tile.Litres;
                wet.IsWiped = false;
                wet.TargetEntry = entry;
                wet.TargetRun = run;
                wet.FloorY = tile.FloorY;
                wet.Open = tile.Open;
                wet.Spill = tile.Spill;
                wet.Solid = tile.Solid;
                wet.Mix = tile.GetMix();
                wet.Dryness = tile.Dryness / 255f;
                wet.IsLookStale = true;
            }
        }

        /// <summary>Dries every floor at once (play stops, the client leaves).</summary>
        public static void Clear()
        {
            Tiles.Clear();
            foreach (Chunk chunk in Chunks.Values)
            {
                ReleaseMesh(chunk);
            }

            Chunks.Clear();
            Unsampled.Clear();
            FreeSlots.Clear();
            FloorLiquidGround.Forget();
            SlotCount = 0;
            if (Ground.IsCreated)
            {
                Ground.Clear();
            }
        }

        internal static void Tick(float deltaTime)
        {
            if (Tiles.Count == 0 && Chunks.Count == 0)
            {
                return;
            }

            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (catalog == null || kinds == null)
            {
                return;
            }

            float usual = 1f - Mathf.Exp(-deltaTime / Mathf.Max(catalog.Ease, 0.01f));
            float wiped = 1f - Mathf.Exp(-deltaTime / WipedEase);
            Dried.Clear();
            foreach (KeyValuePair<Vector2Int, Wet> pair in Tiles)
            {
                Wet wet = pair.Value;
                float ease = wet.IsWiped ? wiped : usual;
                wet.Litres = Mathf.Abs(wet.Target - wet.Litres) < ShownChange
                    ? wet.Target
                    : wet.Litres + (wet.Target - wet.Litres) * ease;

                wet.Entry = Ease(wet.Entry, wet.TargetEntry, ease);
                wet.Run = Ease(wet.Run, wet.TargetRun, ease);
                EaseLook(kinds, wet, ease);

                // Once eased, what is left of the change doesn't show, unless the tile has just dried. A deep pool's litres
                // change all the time without showing: its level and reach are at their most.
                Vector4 shape = ShapeOf(catalog, wet);
                if (wet.Changed || wet.HasMoved || IsReshaped(shape, wet.BuiltShape) || (wet.Litres <= 0f && wet.Built > 0f)
                    || (wet.Spill != 0 && Mathf.Abs(wet.Litres - wet.Built) >= ShownChange))
                {
                    wet.Built = wet.Litres;
                    wet.BuiltShape = shape;
                    wet.BuiltEntry = wet.Entry;
                    wet.BuiltRun = wet.Run;
                    wet.BuiltLook = wet.Look;
                    wet.Changed = false;
                    MarkAround(pair.Key, wet.FloorY);
                }

                if (wet.Target <= 0f && wet.Litres <= 0f)
                {
                    Dried.Add(pair.Key);
                }
            }

            foreach (Vector2Int tile in Dried)
            {
                Tiles.Remove(tile);
            }

            if (Dried.Count > 0)
            {
                DropUnwanted();
            }

            SampleSome();
            SinceBuilt += deltaTime;
            if (SinceBuilt >= BuildSeconds)
            {
                SinceBuilt = 0f;
                BuildMeshes(catalog);
            }
        }

        internal static void Draw()
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || catalog.Material == null)
            {
                return;
            }

            RenderParams render = new(catalog.Material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                layer = 0,
            };

            foreach (Chunk chunk in Chunks.Values)
            {
                if (!chunk.Drawn)
                {
                    continue;
                }

                render.worldBounds = chunk.WorldBounds;
                Graphics.RenderMesh(render, chunk.Mesh, 0, chunk.Placement);
            }
        }

        internal static void Dispose()
        {
            Clear();
            while (SpareMeshes.Count > 0)
            {
                DestroyMesh(SpareMeshes.Pop());
            }

            if (Ground.IsCreated)
            {
                Ground.Dispose();
            }
        }

        private static Vector2 Ease(Vector2 from, Vector2 to, float ease) =>
            (to - from).sqrMagnitude < 1e-6f ? to : from + (to - from) * ease;

        // What a tile's litres show as: how far its mound reaches, how high its level stands, and where its middle lies.
        private static Vector4 ShapeOf(FloorLiquidCatalog catalog, Wet wet)
        {
            float thickness = wet.Look.Thickness;
            Vector2 centre = FloorLiquidMound.Centre(catalog, wet.Entry, wet.Litres, thickness, Mathf.Clamp01(wet.Run.magnitude / FullRun));
            return new Vector4(FloorLiquidMound.Reach(catalog, wet.Litres, thickness), FloorLiquidMound.Level(catalog, wet.Litres, thickness),
                centre.x, centre.y);
        }

        private static bool IsReshaped(Vector4 shape, Vector4 built)
        {
            return Mathf.Abs(shape.x - built.x) >= ShownSlide || Mathf.Abs(shape.y - built.y) >= ShownRise
                || new Vector2(shape.z - built.z, shape.w - built.w).sqrMagnitude >= ShownSlide * ShownSlide;
        }

        // A tile's look follows what lies there as its litres do; one newly wet has it at once.
        private static void EaseLook(FloorLiquidKinds kinds, Wet wet, float ease)
        {
            if (wet.IsLookStale)
            {
                wet.TargetLook = FloorLiquidLook.Of(kinds, wet.Mix, wet.Dryness);
                wet.IsLookStale = false;
            }

            if (!wet.HasLook)
            {
                wet.Look = wet.TargetLook;
                wet.HasLook = true;
                return;
            }

            if (FloorLiquidLook.Difference(wet.Look, wet.TargetLook) > 0f)
            {
                wet.Look = FloorLiquidLook.Difference(wet.Look, wet.TargetLook) < ShownLook
                    ? wet.TargetLook
                    : FloorLiquidLook.Lerp(wet.Look, wet.TargetLook, ease);
            }
        }

        // The tile's own mesh and the eight round it show its liquid, and are built again.
        private static void MarkAround(Vector2Int tile, float floorY)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Vector2Int key = new(tile.x + dx, tile.y + dz);
                    if (!Chunks.TryGetValue(key, out Chunk chunk))
                    {
                        chunk = new Chunk { Tile = key, FloorY = floorY };
                        Chunks[key] = chunk;
                        Unsampled.Enqueue(chunk);
                    }

                    chunk.Dirty = true;
                }
            }
        }

        // Meshes with no wet tile beside them any more go back to the spares.
        private static void DropUnwanted()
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
                ReleaseMesh(chunk);
                if (chunk.Slot >= 0)
                {
                    FreeSlots.Push(chunk.Slot);
                }
            }
        }

        private static bool AnyWetAround(Vector2Int tile)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (Tiles.ContainsKey(new Vector2Int(tile.x + dx, tile.y + dz)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void SampleSome()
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
                if (!Chunks.TryGetValue(chunk.Tile, out Chunk live) || live != chunk || chunk.Slot >= 0)
                {
                    sampled--;
                    continue;
                }

                if (FreeSlots.Count > 0)
                {
                    chunk.Slot = FreeSlots.Pop();
                }
                else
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
                        if (Chunks.TryGetValue(new Vector2Int(chunk.Tile.x + dx, chunk.Tile.y + dz), out Chunk beside))
                        {
                            beside.Dirty = true;
                        }
                    }
                }
            }

            ground.Dispose();
        }

        private static void BuildMeshes(FloorLiquidCatalog catalog)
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

            for (int i = 0; i < count; i++)
            {
                Chunk chunk = Building[i];
                baseY[i] = chunk.FloorY;
                origin[i] = new float2(chunk.Tile.x - 0.5f, chunk.Tile.y - 0.5f);
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        around[i * 9 + (dz + 1) * 3 + dx + 1] =
                            Chunks.TryGetValue(new Vector2Int(chunk.Tile.x + dx, chunk.Tile.y + dz), out Chunk beside)
                                ? beside.Slot
                                : -1;
                    }
                }

                FillBlobs(i, chunk.Tile, catalog, cutAt, blobs, allowed);
            }

            new FloorLiquidMeshJob
            {
                Around = around,
                BaseY = baseY,
                Origin = origin,
                Blobs = blobs,
                Allowed = allowed,
                Ground = Ground.AsArray(),
                Vertices = vertices,
                Extents = extents,
                PeakDepth = peak,
                // Past where the wobbled edge may be cut, so the outline is the thin mounds' and a level never floats.
                LevelFrom = edgeDepth * (1f + edgeNoise) / peak,
                Lift = Lift,
                NormalExaggeration = NormalExaggeration,
            }.Schedule(count, 1).Complete();

            const MeshUpdateFlags flags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds
                | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
            for (int i = 0; i < count; i++)
            {
                Chunk chunk = Building[i];
                float3 extent = extents[i];
                chunk.Drawn = extent.z > edgeDepth;
                if (!chunk.Drawn)
                {
                    continue;
                }

                if (chunk.Mesh == null)
                {
                    chunk.Mesh = TakeMesh();
                }

                if (chunk.Mesh == null)
                {
                    chunk.Drawn = false;
                    continue;
                }

                chunk.Mesh.SetVertexBufferData(vertices, i * FloorLiquidMeshJob.VertexCount, 0, FloorLiquidMeshJob.VertexCount,
                    0, flags);
                // Bodies wading stir the surface over and under the mesh (FloorLiquidStir).
                float height = Mathf.Max(extent.y - extent.x, 0.01f) + 2f * FloorLiquidStir.MostRise;
                const float across = FloorLiquidMeshJob.VertexSide * FloorLiquidCells.CellSize;
                Bounds bounds = new(new Vector3(across * 0.5f, (extent.x + extent.y) * 0.5f, across * 0.5f), new Vector3(across, height, across));
                chunk.Mesh.bounds = bounds;
                Vector3 corner = new(chunk.Tile.x - 0.5f, 0f, chunk.Tile.y - 0.5f);
                bounds.center += corner;
                chunk.WorldBounds = bounds;
                chunk.Placement = Matrix4x4.Translate(corner);
            }

            around.Dispose();
            baseY.Dispose();
            origin.Dispose();
            blobs.Dispose();
            allowed.Dispose();
            vertices.Dispose();
            extents.Dispose();
        }

        // The wet tiles in the 5 × 5 round a chunk as mounds, and which of them may lie on each of the 3 × 3 tiles its
        // cells cover: a mound lies on its own tile, the tiles beside it it is open to, and the corner tiles it reaches
        // round one of those.
        private static void FillBlobs(int index, Vector2Int tile, FloorLiquidCatalog catalog, float cutAt,
            NativeArray<FloorLiquidBlob> blobs, NativeArray<int> allowed)
        {
            int firstBlob = index * FloorLiquidCells.Sources;
            int firstTile = index * FloorLiquidCells.CellTiles;
            for (int sz = -2; sz <= 2; sz++)
            {
                for (int sx = -2; sx <= 2; sx++)
                {
                    int b = (sz + 2) * 5 + sx + 2;
                    Vector2Int source = new(tile.x + sx, tile.y + sz);
                    if (!Tiles.TryGetValue(source, out Wet wet) || wet.Litres <= 0f)
                    {
                        blobs[firstBlob + b] = default;
                        continue;
                    }

                    if (!Sources.TryGetValue(source, out (FloorLiquidBlob Blob, int Reaches) known))
                    {
                        known = (Blob(source, wet, catalog, cutAt), ReachesRound(source, wet.Open));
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

        // A tile's open sides, none if it is dry.
        private static byte OpenAt(int x, int z) => Tiles.TryGetValue(new Vector2Int(x, z), out Wet wet) ? wet.Open : (byte)0;

        // A bit for each of the 3 × 3 tiles round a wet tile, itself in the middle, that its mound may lie on.
        private static int ReachesRound(Vector2Int tile, byte open)
        {
            int reaches = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (FloorLiquidMound.Reaches(open, OpenAt(tile.x + dx, tile.y), OpenAt(tile.x, tile.y + dz), dx, dz))
                    {
                        reaches |= 1 << ((dz + 1) * 3 + dx + 1);
                    }
                }
            }

            return reaches;
        }

        private static FloorLiquidBlob Blob(Vector2Int tile, Wet wet, FloorLiquidCatalog catalog, float cutAt)
        {
            float reach = FloorLiquidMound.Reach(catalog, wet.Litres, wet.Look.Thickness);
            float driven = Mathf.Clamp01(wet.Run.magnitude / FullRun);
            Vector2 centre = FloorLiquidMound.Centre(catalog, wet.Entry, wet.Litres, wet.Look.Thickness, driven);
            float longest = (FurthestReach - centre.magnitude) / Mathf.Max(reach, 0.01f);

            uint hash = Hash(tile);
            return new FloorLiquidBlob
            {
                Centre = new float2(tile.x + centre.x, tile.y + centre.y),
                Radius = reach / Mathf.Max(cutAt, 0.2f),
                Run = wet.Run + FloorLiquidOutflow.Pull(catalog, wet.Spill, wet.Litres, wet.Look.Thickness),
                Stretch = Mathf.Max(Mathf.Min(1f + catalog.WindStretch * driven, longest), 1f),
                Level = FloorLiquidMound.Level(catalog, wet.Litres, wet.Look.Thickness),
                Open = wet.Open,
                Spill = wet.Spill,
                Solid = wet.Solid,
                Lobes = new float4(0.06f + 0.08f * Unit(hash, 0), 6.2832f * Unit(hash, 8), 0.03f + 0.05f * Unit(hash, 16),
                    6.2832f * Unit(hash, 24)),
                Look = wet.Look,
            };
        }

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
            if (!IsSupported)
            {
                return null;
            }

            if (SpareMeshes.Count > 0)
            {
                return SpareMeshes.Pop();
            }

            Mesh mesh = new() { name = "Floor Liquid", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(FloorLiquidMeshJob.VertexCount, Layout);
            ushort[] indices = Indices();
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length,
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
            return mesh;
        }

        private static void ReleaseMesh(Chunk chunk)
        {
            if (chunk.Mesh != null)
            {
                SpareMeshes.Push(chunk.Mesh);
            }

            chunk.Mesh = null;
            chunk.Drawn = false;
        }

        // Two triangles a cell between four vertex middles, wound to face up.
        private static ushort[] Indices()
        {
            if (SharedIndices != null)
            {
                return SharedIndices;
            }

            const int side = FloorLiquidMeshJob.VertexSide;
            SharedIndices = new ushort[FloorLiquidCells.CellCount * 6];
            int n = 0;
            for (int z = 0; z < FloorLiquidCells.Side; z++)
            {
                for (int x = 0; x < FloorLiquidCells.Side; x++)
                {
                    ushort here = (ushort)(z * side + x);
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
