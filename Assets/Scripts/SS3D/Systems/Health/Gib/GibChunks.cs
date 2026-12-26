#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Chunks of meat, and a few of brain, flung out of a burst body (<see cref="GibRemains"/>): each flies until it meets
    /// something solid, then sticks there, flattened against it, on a splat of its own (<see cref="BloodSplats"/>). One whose
    /// wall goes, or whose door or crate moves, drops off and falls on; mopping a tile takes those over it, as it does the splats. No objects, colliders or physics: a short ray a frame
    /// for each one in the air, and one instanced draw a shape. One that has stuck costs only its place in that draw. The
    /// newest <see cref="MostChunks"/> are kept, a new one in the oldest one's place. Purely a look, kept on each machine.
    /// </summary>
    public static class GibChunks
    {
        /// <summary>The chunks of about the newest eight bodies.</summary>
        public const int MostChunks = 352;

        // Seconds a chunk may fly before it is given up on (thrown into space, say), and it flattens over when it hits.
        private const float LongestFlight = 4f;
        private const float FlattenSeconds = 0.06f;

        // A stuck chunk's support is looked at once in this many frames.
        private const int SupportFrames = 8;

        // Metres and degrees what a chunk sticks to may move before the chunk drops off.
        private const float SupportSlack = 0.02f;
        private const float SupportTurn = 3f;

        private static readonly int BloodId = Shader.PropertyToID("_SS3DBlood");

        private static readonly Chunk[] Chunks = new Chunk[MostChunks];
        private static readonly List<Mesh> Shapes = new();
        private static readonly List<Matrix4x4[]> Matrices = new();
        private static readonly List<int> Counts = new();

        private static MaterialPropertyBlock Block;
        private static Bounds Around;
        private static int Meats;
        private static int Next;
        private static bool Changed;

        private enum Phase
        {
            None = 0,
            Flying = 1,
            Stuck = 2,
        }

        private struct Chunk
        {
            public Phase Phase;
            public int Shape;
            public float Size;
            public Vector3 At;
            public Quaternion Turn;
            public Vector3 Velocity;

            /// <summary>The axis it tumbles about, as long as the degrees a second it turns.</summary>
            public Vector3 Spin;

            /// <summary>When it was thrown, or when it stuck.</summary>
            public float Since;

            /// <summary>Stuck: the way out of the surface.</summary>
            public Vector3 Normal;

            /// <summary>Stuck: what to, and where that was then.</summary>
            public Transform On;
            public Vector3 OnAt;
            public Quaternion OnTurn;

            /// <summary>Stuck: the map it stuck to, whose coordinates all of the above are in then. Flying, the world's.</summary>
            public int MapId;
        }

        /// <summary>How many chunks are stuck somewhere, and how many still fly.</summary>
        public static (int Stuck, int Flying) Count()
        {
            int stuck = 0;
            int flying = 0;
            foreach (Chunk chunk in Chunks)
            {
                stuck += chunk.Phase == Phase.Stuck ? 1 : 0;
                flying += chunk.Phase == Phase.Flying ? 1 : 0;
            }

            return (stuck, flying);
        }

        /// <summary>Whether a chunk lies on the floor within <paramref name="reach"/> metres of <paramref name="foot"/>.</summary>
        internal static bool LiesNear(Vector3 foot, float reach)
        {
            for (int i = 0; i < Chunks.Length; i++)
            {
                if (Chunks[i].Phase == Phase.Stuck && Chunks[i].Normal.y > 0.7f
                    && (TileMaps.FrameOf(Chunks[i].MapId).ToWorld(Chunks[i].At) - foot).sqrMagnitude < reach * reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Flings a body's chunks out of the box it filled. <paramref name="spread"/> (<see cref="GibRemains.Spread"/>) makes
        /// a small body's fewer and smaller.
        /// </summary>
        internal static void Burst(GibVfxCatalog catalog, Bounds inside, System.Random random, float spread = 1f)
        {
            if (!EnsureShapes(catalog))
            {
                return;
            }

            int chunks = GibRemains.Scaled(catalog.Chunks, spread);
            float shrink = Mathf.Lerp(0.4f, 1f, spread);
            for (int i = 0; i < chunks; i++)
            {
                bool brain = Meats == 0 || (Shapes.Count > Meats && random.NextDouble() < catalog.BrainShare);
                int shape = brain ? random.Next(Meats, Shapes.Count) : random.Next(Meats);

                // Mostly small ones, a few big.
                float big = (float)random.NextDouble();
                float size = Mathf.Lerp(catalog.ChunkSize.x, catalog.ChunkSize.y, big * big) * shrink;

                Vector3 from = inside.center + Vector3.Scale(GibRemains.InsideSphere(random), inside.extents * 0.7f);
                Vector3 outwards = GibRemains.OnSphere(random);
                outwards.y = Mathf.Abs(outwards.y) * 0.5f;
                Vector3 velocity = outwards.normalized * GibRemains.Range(random, catalog.ChunkSpeed.x, catalog.ChunkSpeed.y)
                                   + Vector3.up * (catalog.Lift * GibRemains.Range(random, 0.2f, 1f));
                Vector3 spin = GibRemains.OnSphere(random) * (catalog.ChunkSpin * 360f * GibRemains.Range(random, 0.3f, 1f));
                Quaternion turn = Quaternion.AngleAxis(GibRemains.Range(random, 0f, 360f), GibRemains.OnSphere(random));

                // A limb against a wall may reach into it: that chunk starts at the middle, or it would fly off inside the wall.
                Vector3 reach = from - inside.center;
                float length = reach.magnitude;
                if (length > 1e-3f && FloorLiquidGround.RaycastSolid(inside.center, reach / length, length, out RaycastHit _))
                {
                    from = inside.center;
                }

                // The flight's rays ignore the ceiling, and the walls are lower than it: a chunk thrown high would clear them and land
                // next door, and one that starts over them (a tall body's top) would land on a wall's top.
                from = StationBounds.BelowWallTops(from);
                velocity = StationBounds.UnderWallTops(from, velocity, Physics.gravity);

                Chunks[Next] = new Chunk
                {
                    Phase = Phase.Flying,
                    Shape = shape,
                    Size = size / Mathf.Max(Longest(Shapes[shape].bounds.size), 1e-4f),
                    At = from,
                    Turn = turn,
                    Velocity = velocity,
                    Spin = spin,
                    Since = Time.time,
                };
                Next = (Next + 1) % MostChunks;
            }

            Changed = true;
        }

        /// <summary>Once a frame: flies the ones in the air, drops those whose support went, and draws them all.</summary>
        internal static void Tick()
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            if (Shapes.Count == 0 || catalog == null)
            {
                return;
            }

            float now = Time.time;
            int turn = Time.frameCount % SupportFrames;
            for (int i = 0; i < MostChunks; i++)
            {
                switch (Chunks[i].Phase)
                {
                    case Phase.Flying:
                        Fly(ref Chunks[i], catalog, now, Time.deltaTime);
                        Changed = true;
                        break;
                    case Phase.Stuck:
                        // Still flattening, and the frame after it has.
                        Changed |= now - Chunks[i].Since < FlattenSeconds + 0.1f;
                        // Carried along by its shuttle.
                        Changed |= Chunks[i].MapId != TileMapRegistry.StationId;
                        if (i % SupportFrames == turn && HasLostSupport(Chunks[i]))
                        {
                            DropOff(ref Chunks[i], now);
                            Changed = true;
                        }

                        break;
                }
            }

            if (Changed)
            {
                Place(catalog, now);
                Changed = false;
            }

            Draw(catalog);
        }

        /// <summary>Takes every chunk away (a round's end).</summary>
        internal static void Clear()
        {
            System.Array.Clear(Chunks, 0, Chunks.Length);
            Next = 0;
            Changed = true;
        }

        private static void Fly(ref Chunk chunk, GibVfxCatalog catalog, float now, float seconds)
        {
            if (seconds <= 0f)
            {
                return;
            }

            if (now - chunk.Since > LongestFlight)
            {
                chunk.Phase = Phase.None;
                return;
            }

            Vector3 path = chunk.Velocity * seconds + Physics.gravity * (0.5f * seconds * seconds);
            float length = path.magnitude;
            // Through loose items and people: both move, and a chunk stuck to one would hang in the air.
            if (length > 1e-5f && FloorLiquidGround.RaycastSolid(chunk.At, path / length, length, out RaycastHit hit))
            {
                Stick(ref chunk, catalog, hit, now);
                return;
            }

            chunk.At += path;
            chunk.Velocity += Physics.gravity * seconds;
            float degrees = chunk.Spin.magnitude;
            if (degrees > 0.01f)
            {
                chunk.Turn = Quaternion.AngleAxis(degrees * seconds, chunk.Spin / degrees) * chunk.Turn;
            }
        }

        private static void Stick(ref Chunk chunk, GibVfxCatalog catalog, RaycastHit hit, float now)
        {
            Vector3 surface = GibSurface.Seen(AsSeen(hit), hit.normal, hit.collider);
            float across = chunk.Size * Longest(Shapes[chunk.Shape].bounds.size);

            chunk.Phase = Phase.Stuck;
            chunk.Since = now;
            chunk.Normal = hit.normal;
            // A little sunk in, so no edge of it stands off the surface.
            chunk.At = surface + hit.normal * (across * 0.22f * catalog.ChunkFlat);
            chunk.On = hit.collider.transform;
            chunk.On.GetPositionAndRotation(out chunk.OnAt, out chunk.OnTurn);

            float into = Mathf.Max(Vector3.Dot(-chunk.Velocity, hit.normal), 1f);
            float along = Vector3.ProjectOnPlane(chunk.Velocity, hit.normal).magnitude;
            BloodSplats.Add(surface, hit.normal, chunk.Velocity, across * Random.Range(1.7f, 2.4f),
                1f + Mathf.Clamp01(along / into) * 0.7f, Random.Range(0.8f, 1f));

            chunk.MapId = BloodSplats.MapOf(surface, hit.normal);
            MapFrame frame = TileMaps.FrameOf(chunk.MapId);
            chunk.At = frame.ToMap(chunk.At);
            chunk.Turn = frame.ToMap(chunk.Turn);
            chunk.Normal = frame.DirectionToMap(chunk.Normal);
            chunk.OnAt = frame.ToMap(chunk.OnAt);
            chunk.OnTurn = frame.ToMap(chunk.OnTurn);
        }

        // Where a stuck chunk is in the world now.
        private static Chunk InWorld(Chunk chunk)
        {
            MapFrame frame = TileMaps.FrameOf(chunk.MapId);
            chunk.At = frame.ToWorld(chunk.At);
            chunk.Turn = frame.ToWorld(chunk.Turn);
            chunk.Normal = frame.ToWorld(Quaternion.identity) * chunk.Normal;
            chunk.MapId = TileMapRegistry.StationId;
            return chunk;
        }

        // Where on the wall this player sees it was hit: the classic walls setting draws a wall squashed, colliders as they were.
        // (GibSurface then takes it back from the collider's face to the drawn one.)
        private static Vector3 AsSeen(RaycastHit hit)
        {
            Vector3 at = hit.point;
            if (ClassicWallHeight.Enabled)
            {
                ClassicWallHeight wall = hit.collider.GetComponentInParent<ClassicWallHeight>();
                if (wall != null && wall.Mode == ClassicWallMode.Squash)
                {
                    float foot = wall.transform.position.y;
                    at.y = foot + (at.y - foot) * ClassicWallHeight.Squash;
                }
            }

            return at;
        }

        private static bool HasLostSupport(in Chunk chunk)
        {
            if (chunk.On == null || !chunk.On.gameObject.activeInHierarchy)
            {
                return true;
            }

            chunk.On.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            MapFrame frame = TileMaps.FrameOf(chunk.MapId);
            return (at - frame.ToWorld(chunk.OnAt)).sqrMagnitude > SupportSlack * SupportSlack
                   || Quaternion.Angle(turn, frame.ToWorld(chunk.OnTurn)) > SupportTurn;
        }

        private static void DropOff(ref Chunk chunk, float now)
        {
            if (chunk.MapId != TileMapRegistry.StationId && TileMaps.MapWithId(chunk.MapId) == null)
            {
                // Gone with its shuttle.
                chunk.Phase = Phase.None;
                return;
            }

            chunk = InWorld(chunk);
            chunk.Phase = Phase.Flying;
            chunk.Since = now;
            chunk.Velocity = chunk.Normal * 0.4f;
            chunk.At += chunk.Normal * 0.02f;
            chunk.On = null;
        }

        // Every chunk's matrix, and the box round them all.
        private static void Place(GibVfxCatalog catalog, float now)
        {
            for (int shape = 0; shape < Counts.Count; shape++)
            {
                Counts[shape] = 0;
            }

            bool any = false;
            foreach (Chunk kept in Chunks)
            {
                if (kept.Phase == Phase.None)
                {
                    continue;
                }

                Chunk chunk = kept.MapId == TileMapRegistry.StationId ? kept : InWorld(kept);
                float flat = 1f;
                if (chunk.Phase == Phase.Stuck)
                {
                    flat = Mathf.Lerp(1f, catalog.ChunkFlat, (now - chunk.Since) / FlattenSeconds);
                }

                Matrices[chunk.Shape][Counts[chunk.Shape]++] = Matrix(chunk, flat);
                if (any)
                {
                    Around.Encapsulate(chunk.At);
                }
                else
                {
                    Around = new Bounds(chunk.At, Vector3.zero);
                    any = true;
                }
            }

            Around.Expand(catalog.ChunkSize.y * 2f);
        }

        // Flattened to `flat` of its thickness along the surface's normal, and spread a little the other ways to make up for it.
        private static Matrix4x4 Matrix(in Chunk chunk, float flat)
        {
            float wide = 1f + (1f - flat) * 0.4f;
            Matrix4x4 turn = Matrix4x4.Rotate(chunk.Turn);
            Matrix4x4 placed = Matrix4x4.identity;
            for (int column = 0; column < 3; column++)
            {
                Vector3 axis = turn.GetColumn(column);
                axis = (axis * wide + chunk.Normal * ((flat - wide) * Vector3.Dot(chunk.Normal, axis))) * chunk.Size;
                placed.SetColumn(column, axis);
            }

            placed.SetColumn(3, new Vector4(chunk.At.x, chunk.At.y, chunk.At.z, 1f));
            return placed;
        }

        private static void Draw(GibVfxCatalog catalog)
        {
            Block.SetVector(BloodId, new Vector4(catalog.ChunkBlood, 3.7f, 0f, 0f));
            RenderParams render = new(catalog.ChunkMaterial)
            {
                matProps = Block,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                layer = 0,
                worldBounds = Around,
            };

            for (int shape = 0; shape < Shapes.Count; shape++)
            {
                if (Counts[shape] > 0)
                {
                    Graphics.RenderMeshInstanced(render, Shapes[shape], 0, Matrices[shape], Counts[shape]);
                }
            }
        }

        // The catalog's shapes, the meats first; false where nothing is drawn (a dedicated server).
        private static bool EnsureShapes(GibVfxCatalog catalog)
        {
            if (Shapes.Count > 0)
            {
                return true;
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || catalog.ChunkMaterial == null)
            {
                return false;
            }

            AddShapes(catalog.MeatChunks);
            Meats = Shapes.Count;
            AddShapes(catalog.BrainChunks);
            Block = new MaterialPropertyBlock();
            return Shapes.Count > 0;
        }

        private static void AddShapes(IReadOnlyList<Mesh> meshes)
        {
            foreach (Mesh mesh in meshes)
            {
                if (mesh != null)
                {
                    Shapes.Add(mesh);
                    Matrices.Add(new Matrix4x4[MostChunks]);
                    Counts.Add(0);
                }
            }
        }

        private static float Longest(Vector3 size) => Mathf.Max(size.x, Mathf.Max(size.y, size.z));

        private static void Wipe(TileCoord tile, float floorY)
        {
            for (int i = 0; i < MostChunks; i++)
            {
                if (Chunks[i].Phase == Phase.Stuck && Chunks[i].MapId == tile.MapId
                    && BloodSplats.IsOver(tile.Grid, floorY, Chunks[i].At, Chunks[i].Normal))
                {
                    Chunks[i].Phase = Phase.None;
                    Changed = true;
                }
            }
        }

        /// <summary>Setup, not a reset, as <see cref="BloodSplats"/>'s: Domain resets run only on the editor's Play Mode entry.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Install()
        {
            FloorLiquidSubSystem.Mopped -= Wipe;
            FloorLiquidSubSystem.Mopped += Wipe;
        }

        /// <summary>Play keeps no chunks from the last session.</summary>
        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Clear();
            Shapes.Clear();
            Matrices.Clear();
            Counts.Clear();
            Meats = 0;
            Block = null;
            return 0;
        }
    }
}
