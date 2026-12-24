#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Runtime.InteropServices;
using SS3D.Attributes;
using SS3D.Systems.Substances;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: the footprints, drips and mopped films the server sends (<see cref="FloorMarks"/>). Each is a quad flat on the floor in one
    /// mesh, its slot its place there, uploaded only where marks changed and drawn in one call with the runner's frame
    /// (<see cref="FloorLiquidRunner"/>). <c>SS3D/Station Floor Mark</c> draws the outline and dries each mark by its age, so
    /// one that lies there costs nothing more on the CPU.
    /// </summary>
    public static class FloorMarkView
    {
        // Metres a mark floats off its floor: over a gib's splats, under the pools.
        private const float Lift = 0.005f;

        // How wide a mark is for its length.
        private const float ShoeWidth = 0.42f;
        private const float FootWidth = 0.46f;

        // Seconds to dry for one that stays wet.
        private const float Never = 1e9f;

        private static readonly int NowId = Shader.PropertyToID("_Now");

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
        };

        private static readonly FloorMark[] Marks = new FloorMark[FloorMarks.Most];

        private static MarkVertex[] Vertices;
        private static Mesh MarkMesh;
        private static MaterialPropertyBlock Block;
        private static int Count;
        private static int DirtyFrom = int.MaxValue;
        private static int DirtyTo = -1;

        /// <summary>One corner of a mark's quad, as its shader reads it.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct MarkVertex
        {
            public float3 Position;

            /// <summary>x, y: across and along the mark, -1 to 1; z: its shape; w: how strong it is.</summary>
            public float4 Shape;

            /// <summary>Its colour fresh and dried, linear; a is how much of the floor it hides, 0 for one that dries up.</summary>
            public half4 Wet;
            public half4 Dry;

            /// <summary>x: when it was laid; y: seconds it takes to dry; z: a seed of its own; w: how it shines wet.</summary>
            public float4 Life;
        }

        /// <summary>Takes the marks that changed on the server.</summary>
        public static void Sync(FloorMark[] changes)
        {
            if (changes == null || !EnsureMesh())
            {
                return;
            }

            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            foreach (FloorMark mark in changes)
            {
                if (mark.Slot >= FloorMarks.Most || kinds == null)
                {
                    continue;
                }

                Count += (mark.Strength > 0 ? 1 : 0) - (Marks[mark.Slot].Strength > 0 ? 1 : 0);
                Marks[mark.Slot] = mark;
                Write(mark, kinds);
                DirtyFrom = Mathf.Min(DirtyFrom, mark.Slot);
                DirtyTo = Mathf.Max(DirtyTo, mark.Slot);
            }

            FloorLiquidRunner.Ensure();
        }

        public static void Clear()
        {
            Array.Clear(Marks, 0, Marks.Length);
            Count = 0;
            if (Vertices != null)
            {
                Array.Clear(Vertices, 0, Vertices.Length);
                DirtyFrom = 0;
                DirtyTo = FloorMarks.Most - 1;
            }
        }

        /// <summary>A round's floors go with its station; the next station's sync draws them again.</summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "client-local view of the station's footprints and drips")]
        private static int ClearRound()
        {
            int found = Count;
            Clear();
            return found;
        }

        /// <summary>
        /// What marks the floor tile under <paramref name="point"/>: its strongest footprint or drip, and the film on it if it
        /// was mopped, each with no strength if there is none.
        /// </summary>
        internal static void GetAt(Vector3 point, out FloorMark strongest, out FloorMark film)
        {
            strongest = default;
            film = default;
            if (Count == 0)
            {
                return;
            }

            Vector2Int tile = FloorLiquidView.TileUnder(point).Grid;
            foreach (FloorMark mark in Marks)
            {
                if (mark.Strength == 0 || mark.Tile != tile)
                {
                    continue;
                }

                if (mark.IsFilm)
                {
                    film = mark;
                }
                else if (mark.Strength > strongest.Strength)
                {
                    strongest = mark;
                }
            }
        }

        internal static void Draw()
        {
            if (MarkMesh == null)
            {
                return;
            }

            if (DirtyTo >= DirtyFrom)
            {
                int first = DirtyFrom * 4;
                int count = (DirtyTo - DirtyFrom + 1) * 4;
                MarkMesh.SetVertexBufferData(Vertices, first, first, count, 0,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
                DirtyFrom = int.MaxValue;
                DirtyTo = -1;
            }

            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (Count == 0 || catalog == null || catalog.MarkMaterial == null)
            {
                return;
            }

            Block ??= new MaterialPropertyBlock();
            Block.SetFloat(NowId, Time.time);
            RenderParams render = new(catalog.MarkMaterial)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                layer = 0,
                worldBounds = MarkMesh.bounds,
                matProps = Block,
            };
            Graphics.RenderMesh(render, MarkMesh, 0, Matrix4x4.identity);
        }

        internal static void Dispose()
        {
            Clear();
            if (MarkMesh != null)
            {
                UnityEngine.Object.Destroy(MarkMesh);
            }

            ResetStatics();
        }

        private static void Write(in FloorMark mark, FloorLiquidKinds kinds)
        {
            int v = mark.Slot * 4;
            if (mark.Strength == 0)
            {
                Array.Clear(Vertices, v, 4);
                return;
            }

            FloorLiquidMix mix = FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f);
            (float seconds, bool leavesStain) = FloorMarks.Drying(kinds.Traits, mix);
            FloorLiquidLook wet = FloorLiquidLook.Of(kinds, mix, 0f);
            FloorLiquidLook dry = leavesStain ? FloorLiquidLook.Of(kinds, Lasting(mix, kinds), 1f) : wet;
            float strength = mark.Strength / 255f;
            float4 wetColour = math.lerp(wet.Thin, wet.Deep, strength);
            float4 dryColour = math.lerp(dry.Thin, dry.Deep, strength);
            if (!leavesStain)
            {
                dryColour.w = 0f;
            }

            MarkVertex corner = new()
            {
                Wet = (half4)wetColour,
                Dry = (half4)dryColour,
                // Its time under 0 is a coat over another's: it doesn't spread again.
                Life = new float4(Time.time - mark.Age, float.IsPositiveInfinity(seconds) ? Never : mark.Age < 0 ? -seconds : seconds, SeedOf(mark),
                    wet.Surface.x),
            };

            Quaternion turn = Quaternion.Euler(0f, mark.Yaw, 0f);
            float length = mark.Size * 0.01f;
            Vector3 along = turn * Vector3.forward * (length * 0.5f);
            Vector3 across = turn * Vector3.right * (length * 0.5f * Width(mark.Shape));
            // A film lies under the prints and drips left on it.
            Vector3 middle = mark.Position + Vector3.up * (mark.IsFilm ? Lift * 0.8f : Lift);
            // A left foot is a right one mirrored.
            float side = mark.Shape is FloorMarkShape.ShoeLeft or FloorMarkShape.FootLeft ? -1f : 1f;
            float outline = mark.Shape switch
            {
                FloorMarkShape.ShoeLeft or FloorMarkShape.ShoeRight => 0f,
                FloorMarkShape.FootLeft or FloorMarkShape.FootRight => 1f,
                FloorMarkShape.Drip => 2f,
                _ => 3f,
            };
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -1f : 1f;
                float y = i < 2 ? -1f : 1f;
                corner.Position = middle + across * x + along * y;
                corner.Shape = new float4(x * side, y, outline, strength);
                Vertices[v + i] = corner;
            }
        }

        private static float Width(FloorMarkShape shape) => shape switch
        {
            FloorMarkShape.ShoeLeft or FloorMarkShape.ShoeRight => ShoeWidth,
            FloorMarkShape.FootLeft or FloorMarkShape.FootRight => FootWidth,
            _ => 1f,
        };

        // What is left of a mix once what dries up has gone.
        private static FloorLiquidMix Lasting(FloorLiquidMix mix, FloorLiquidKinds kinds)
        {
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (mix.Kinds[slot] != 0 && kinds.TraitsOf(mix.Kinds[slot]).Drying == FloorLiquidDrying.DriesUp)
                {
                    mix.Kinds[slot] = 0;
                    mix.Litres[slot] = 0f;
                }
            }

            return mix;
        }

        // Of where it lies, so every client breaks the same mark up the same way.
        private static float SeedOf(in FloorMark mark)
        {
            uint hash = math.hash(new int3(mark.X, mark.Z, mark.Turn));
            return (hash & 1023u) / 1024f;
        }

        private static bool EnsureMesh()
        {
            if (MarkMesh != null)
            {
                return true;
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !UnityEngine.Application.isPlaying)
            {
                return false;
            }

            Vertices = new MarkVertex[FloorMarks.Most * 4];
            ushort[] indices = new ushort[FloorMarks.Most * 6];
            for (int mark = 0; mark < FloorMarks.Most; mark++)
            {
                ushort v = (ushort)(mark * 4);
                int i = mark * 6;
                indices[i] = v;
                indices[i + 1] = (ushort)(v + 2);
                indices[i + 2] = (ushort)(v + 3);
                indices[i + 3] = v;
                indices[i + 4] = (ushort)(v + 3);
                indices[i + 5] = (ushort)(v + 1);
            }

            MarkMesh = new Mesh { name = "Floor Marks", hideFlags = HideFlags.HideAndDontSave };
            MarkMesh.MarkDynamic();
            MarkMesh.SetVertexBufferParams(Vertices.Length, Layout);
            MarkMesh.SetVertexBufferData(Vertices, 0, 0, Vertices.Length);
            MarkMesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            MarkMesh.SetIndexBufferData(indices, 0, 0, indices.Length, MeshUpdateFlags.DontValidateIndices);
            MarkMesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length), MeshUpdateFlags.DontRecalculateBounds);
            // The marks lie anywhere on the station: never culled.
            MarkMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            return true;
        }

        /// <summary>Play keeps no marks from the last session (a mesh made in play is gone).</summary>
        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Array.Clear(Marks, 0, Marks.Length);
            Vertices = null;
            MarkMesh = null;
            Count = 0;
            DirtyFrom = int.MaxValue;
            DirtyTo = -1;
            return 0;
        }
    }
}
