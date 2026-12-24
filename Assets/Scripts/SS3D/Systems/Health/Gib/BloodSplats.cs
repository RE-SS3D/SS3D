#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SS3D.Attributes;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Splats of blood on floors and walls where drops land: each a quad flat on the surface, stretched the way the drop
    /// came in, its shape drawn by <c>SS3D/Station Splat</c>. The newest <see cref="MostSplats"/> are kept in one mesh,
    /// a new one in the oldest one's place, uploaded only where splats were added, and drawn in one call. Purely a look,
    /// kept on each machine.
    /// </summary>
    public static class BloodSplats
    {
        public const int MostSplats = 2048;

        // Metres a splat floats off its surface.
        private const float Lift = 0.004f;

        // Metres out from a splat that a recheck's ray starts, and how far it looks back for the surface.
        private const float RecheckFrom = 0.05f;
        private const float RecheckReach = 0.1f;

        // Metres round a splat's middle that still holds a collider it may be inside of.
        private const float RecheckInside = 0.01f;

        // Metres a removed object's bounds grow by, to take in splats floating off its faces.
        private const float RemovedMargin = 0.05f;

        // Seconds after the last removal before the recheck, so the object's own despawn has reached this machine.
        private const float RemovedSettle = 0.25f;

        // Metres out from a splat's surface to the tile it belongs to, and how high over its floor a tile's walls reach.
        // Far enough that a splat on a wall's drawn face (0.22 m from its middle, GibSurface) is out in the next tile.
        private const float OffWall = 0.4f;
        private const float WallHeight = 3f;

        [StructLayout(LayoutKind.Sequential)]
        private struct SplatVertex
        {
            public float3 Position;
            public float3 Normal;
            public float4 Shape;
        }

        private struct Falling
        {
            public float When;
            public Vector3 At;
            public Vector3 Normal;
            public Vector3 Along;
            public float Size;
            public float Stretch;
            public float Strength;
        }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        };

        private static readonly List<Falling> Pending = new();
        private static SplatVertex[] Vertices;
        private static Mesh SplatMesh;
        private static int Next;
        private static int DirtyFrom = int.MaxValue;
        private static int DirtyTo = -1;
        private static int Live;
        // Where the server took tile objects away: splats there are rechecked once none has been taken for a moment.
        private static readonly List<Bounds> Removed = new();
        private static float RemovedTime;

        /// <summary>Lays a splat <paramref name="size"/> metres across at once (see <see cref="AddLater"/>).</summary>
        public static void Add(Vector3 at, Vector3 normal, Vector3 along, float size, float stretch, float strength)
        {
            if (!EnsureMesh())
            {
                return;
            }

            int splat = Next;
            Next = (Next + 1) % MostSplats;
            bool wasLive = Vertices[splat * 4].Shape.w > 0f;
            WriteQuad(splat, at, normal, along, size, stretch, strength);
            Live += (Vertices[splat * 4].Shape.w > 0f ? 1 : 0) - (wasLive ? 1 : 0);
            DirtyFrom = Mathf.Min(DirtyFrom, splat);
            DirtyTo = Mathf.Max(DirtyTo, splat);
        }

        /// <summary>
        /// Lays a splat <paramref name="seconds"/> from now, when its drop lands: <paramref name="size"/> metres across,
        /// <paramref name="stretch"/> times as long along <paramref name="along"/> (the way it came in, flattened onto the
        /// surface), as strong (0 to 1) as <paramref name="strength"/>.
        /// </summary>
        public static void AddLater(float seconds, Vector3 at, Vector3 normal, Vector3 along, float size, float stretch,
            float strength)
        {
            Pending.Add(new Falling
            {
                When = Time.time + seconds,
                At = at,
                Normal = normal,
                Along = along,
                Size = size,
                Stretch = stretch,
                Strength = strength,
            });
        }

        /// <summary>Lays the splats whose drops have landed, uploads what changed and draws them all.</summary>
        internal static void Tick()
        {
            float now = Time.time;
            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                Falling falling = Pending[i];
                if (falling.When <= now)
                {
                    Add(falling.At, falling.Normal, falling.Along, falling.Size, falling.Stretch, falling.Strength);
                    Pending.RemoveAt(i);
                }
            }

            if (SplatMesh == null)
            {
                return;
            }

            if (Removed.Count > 0 && Time.time > RemovedTime + RemovedSettle)
            {
                RecheckRemoved();
            }

            if (DirtyTo >= DirtyFrom)
            {
                int first = DirtyFrom * 4;
                int count = (DirtyTo - DirtyFrom + 1) * 4;
                SplatMesh.SetVertexBufferData(Vertices, first, first, count, 0,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
                DirtyFrom = int.MaxValue;
                DirtyTo = -1;
            }

            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            if (catalog != null && catalog.BloodSplat != null)
            {
                RenderParams render = new(catalog.BloodSplat)
                {
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = 0,
                    worldBounds = SplatMesh.bounds,
                };
                Graphics.RenderMesh(render, SplatMesh, 0, Matrix4x4.identity);
            }
        }

        /// <summary>
        /// The server took a tile object away (<see cref="TileSubSystem.TileObjectRemoved"/>): once it is gone here too,
        /// the splats in the space it stood in that no longer lie on a surface go too (a wall taken down, or a window
        /// broken, takes its blood with it). A tile only leaving this client's view doesn't come here, so its blood waits.
        /// </summary>
        private static void OnTileObjectRemoved(Bounds bounds)
        {
            if (Live == 0)
            {
                return;
            }

            bounds.Expand(RemovedMargin * 2f);
            Removed.Add(bounds);
            RemovedTime = Time.time;
        }

        // Each splat inside the removed bounds stays only while a ray back into its surface still finds one, the same
        // ray that laid it (FloorLiquidGround.RaycastSolid).
        private static void RecheckRemoved()
        {
            if (Vertices == null || Live == 0)
            {
                Removed.Clear();
                return;
            }

            for (int splat = 0; splat < MostSplats; splat++)
            {
                int v = splat * 4;
                if (Vertices[v].Shape.w <= 0f)
                {
                    continue;
                }

                Vector3 middle = (Vertices[v].Position + Vertices[v + 3].Position) * 0.5f;
                if (!InsideRemoved(middle))
                {
                    continue;
                }

                Vector3 normal = Vertices[v].Normal;
                // A splat on a drawn face can lie inside its collider (GibSurface), where the ray from outside finds nothing.
                if (!FloorLiquidGround.RaycastSolid(middle + normal * RecheckFrom, -normal, RecheckReach, out RaycastHit _)
                    && !Physics.CheckSphere(middle, RecheckInside, FloorLiquidGround.Mask, QueryTriggerInteraction.Ignore))
                {
                    Erase(splat);
                }
            }

            Removed.Clear();
        }

        private static bool InsideRemoved(Vector3 point)
        {
            foreach (Bounds bounds in Removed)
            {
                if (bounds.Contains(point))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Takes away the splats over a floor tile, on its floor and on the walls that stand on it: it was mopped.
        /// </summary>
        private static void Wipe(Vector2Int tile, float floorY)
        {
            if (Vertices == null || Live == 0)
            {
                return;
            }

            for (int splat = 0; splat < MostSplats; splat++)
            {
                int v = splat * 4;
                if (Vertices[v].Shape.w <= 0f)
                {
                    continue;
                }

                if (IsOver(tile, floorY, (Vertices[v].Position + Vertices[v + 3].Position) * 0.5f, Vertices[v].Normal))
                {
                    Erase(splat);
                }
            }
        }

        /// <summary>Whether what sticks at a point of a surface lies over a floor tile: on a wall, over the tile it faces.</summary>
        internal static bool IsOver(Vector2Int tile, float floorY, float3 at, float3 normal)
        {
            at += normal * OffWall;
            return (int)math.round(at.x) == tile.x && (int)math.round(at.z) == tile.y
                && at.y >= floorY - OffWall * 2f && at.y <= floorY + WallHeight;
        }

        private static void Erase(int splat)
        {
            System.Array.Clear(Vertices, splat * 4, 4);
            DirtyFrom = Mathf.Min(DirtyFrom, splat);
            DirtyTo = Mathf.Max(DirtyTo, splat);
            Live--;
        }

        /// <summary>Takes every splat away (a round's end).</summary>
        /// <summary>Removes every splat and returns how many were showing.</summary>
        public static int Clear()
        {
            Pending.Clear();
            Removed.Clear();
            if (Vertices == null)
            {
                return 0;
            }

            int count = Live;
            Live = 0;
            System.Array.Clear(Vertices, 0, Vertices.Length);
            DirtyFrom = 0;
            DirtyTo = MostSplats - 1;
            Next = 0;
            return count;
        }

        private static void WriteQuad(int splat, Vector3 at, Vector3 normal, Vector3 along, float size, float stretch,
            float strength)
        {
            normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(along, normal);
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = Vector3.ProjectOnPlane(UnityEngine.Random.onUnitSphere, normal);
            }

            forward.Normalize();
            Vector3 across = Vector3.Cross(normal, forward);
            Vector3 middle = at + normal * Lift;
            Vector3 halfAcross = across * (size * 0.5f);
            Vector3 halfAlong = forward * (size * 0.5f * Mathf.Max(stretch, 1f));
            float seed = UnityEngine.Random.value;

            int v = splat * 4;
            Vertices[v] = Corner(middle - halfAcross - halfAlong, normal, -1f, -1f, seed, strength);
            Vertices[v + 1] = Corner(middle + halfAcross - halfAlong, normal, 1f, -1f, seed, strength);
            Vertices[v + 2] = Corner(middle - halfAcross + halfAlong, normal, -1f, 1f, seed, strength);
            Vertices[v + 3] = Corner(middle + halfAcross + halfAlong, normal, 1f, 1f, seed, strength);
        }

        private static SplatVertex Corner(Vector3 position, Vector3 normal, float x, float y, float seed, float strength)
        {
            return new SplatVertex { Position = position, Normal = normal, Shape = new float4(x, y, seed, strength) };
        }

        private static bool EnsureMesh()
        {
            if (SplatMesh != null)
            {
                return true;
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return false;
            }

            Vertices = new SplatVertex[MostSplats * 4];
            ushort[] indices = new ushort[MostSplats * 6];
            for (int splat = 0; splat < MostSplats; splat++)
            {
                ushort v = (ushort)(splat * 4);
                int i = splat * 6;
                indices[i] = v;
                indices[i + 1] = (ushort)(v + 2);
                indices[i + 2] = (ushort)(v + 3);
                indices[i + 3] = v;
                indices[i + 4] = (ushort)(v + 3);
                indices[i + 5] = (ushort)(v + 1);
            }

            SplatMesh = new Mesh { name = "Blood Splats", hideFlags = HideFlags.HideAndDontSave };
            SplatMesh.MarkDynamic();
            SplatMesh.SetVertexBufferParams(Vertices.Length, Layout);
            SplatMesh.SetVertexBufferData(Vertices, 0, 0, Vertices.Length);
            SplatMesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            SplatMesh.SetIndexBufferData(indices, 0, 0, indices.Length, MeshUpdateFlags.DontValidateIndices);
            SplatMesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
            // The splats lie anywhere on the station: never culled.
            SplatMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            return true;
        }

        /// <summary>Play keeps no splats from the last session (a mesh made in play is gone).</summary>
        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Pending.Clear();
            Vertices = null;
            SplatMesh = null;
            Next = 0;
            DirtyFrom = int.MaxValue;
            DirtyTo = -1;
            Live = 0;
            Removed.Clear();
            return 0;
        }

        /// <summary>
        /// Splats go with a removed wall and a mopped tile, and the burst's spray with the tile, in every build. Setup, not a reset: Domain resets run only on
        /// the editor's Play Mode entry.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Install()
        {
            TileSubSystem.TileObjectRemoved -= OnTileObjectRemoved;
            TileSubSystem.TileObjectRemoved += OnTileObjectRemoved;
            FloorLiquidSubSystem.Mopped -= Wipe;
            FloorLiquidSubSystem.Mopped += Wipe;
            FloorLiquidSubSystem.Mopped -= GibSpatterWash.Wash;
            FloorLiquidSubSystem.Mopped += GibSpatterWash.Wash;
        }
    }
}
