using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = Unity.Mathematics.Random;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: the drops and specks that hang round a pool hovering without gravity (<see cref="FloorLiquidFloat"/>). Only a look:
    /// they hold no liquid. Each wet tile has a set of its own, the same every time, more of them the more it holds. This lays
    /// them out as one mesh of quads a few times a second; <c>StationLiquidDroplets.shader</c> draws each as a bead and does all
    /// the moving: out of the pool as it lifts, bobbing round it, and back down with it.
    /// </summary>
    internal sealed class FloorLiquidDroplets : IDisposable
    {
        private const int Most = 1600;
        private const int MostOnTile = 22;
        private const float FewestOnTile = 5f;
        private const float DropsPerLitre = 34f;
        private const float RebuildEvery = 0.15f;

        // Metres across a drop is, from its middle: most are specks, a few are beads.
        private const float Smallest = 0.009f;
        private const float Biggest = 0.052f;

        // Metres off a tile's middle a drop may hang on a side the liquid is shut in on, and over the floor at the most.
        private const float ShutSide = 0.42f;
        private const float Highest = 1.35f;

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
            new(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
        };

        // The drops of each map that has any, together, in its own coordinates.
        private readonly List<Deck> _decks = new();

        private NativeArray<Vertex> _vertices;
        private Mesh _mesh;
        private Material _shadow;
        private float _nextBuild;
        private int _count;

        public void Draw(FloorLiquidCatalog catalog)
        {
            if (catalog.DropletMaterial == null || !FloorLiquidView.IsSupported)
            {
                return;
            }

            if (Time.time >= _nextBuild)
            {
                _nextBuild = Time.time + RebuildEvery;
                Build(catalog);
            }

            if (_count == 0)
            {
                return;
            }

            // Their shadows lie on the floor, so they are drawn before the pools: three before the drops, as the pools' own.
            Draw(FloorLiquidFloat.LayerOf(ref _shadow, catalog.DropletMaterial, 3));
            Draw(catalog.DropletMaterial);
        }

        public void Dispose()
        {
            if (_vertices.IsCreated)
            {
                _vertices.Dispose();
            }

            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_shadow);
        }

        private void Draw(Material material)
        {
            RenderParams render = new(material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                layer = 0,
            };
            for (int i = 0; i < _decks.Count; i++)
            {
                Deck deck = _decks[i];
                if (deck.MapId != TileMapRegistry.StationId && TileMaps.MapWithId(deck.MapId) == null)
                {
                    continue;
                }

                MapFrame frame = TileMaps.FrameOf(deck.MapId);
                render.worldBounds = frame.ToWorld(deck.Bounds);
                Graphics.RenderMesh(render, _mesh, i, frame.Matrix);
            }
        }

        private bool HasDeck(int mapId)
        {
            for (int i = 0; i < _decks.Count; i++)
            {
                if (_decks[i].MapId == mapId)
                {
                    return true;
                }
            }

            return false;
        }

        private void Build(FloorLiquidCatalog catalog)
        {
            EnsureMesh();
            _count = 0;
            float mostHere = Mathf.Min(MostOnTile, Most / Mathf.Max(FloorLiquidView.WetTileCount, 1f));
            _decks.Clear();
            foreach (FloorLiquidView.Wet wet in FloorLiquidView.Wets)
            {
                if (!HasDeck(wet.Tile.MapId))
                {
                    _decks.Add(new Deck { MapId = wet.Tile.MapId });
                }
            }

            for (int i = 0; i < _decks.Count; i++)
            {
                Deck deck = _decks[i];
                deck.First = _count;
                foreach (FloorLiquidView.Wet wet in FloorLiquidView.Wets)
                {
                    if (wet.Tile.MapId == deck.MapId)
                    {
                        AddTile(catalog, wet, mostHere, ref deck);
                    }
                }

                _decks[i] = deck;
            }

            if (_count == 0)
            {
                return;
            }

            const MeshUpdateFlags quick = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds
                                          | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
            _mesh.SetVertexBufferData(_vertices, 0, 0, _count * 4, 0, quick);
            _mesh.subMeshCount = _decks.Count;
            for (int i = 0; i < _decks.Count; i++)
            {
                int first = _decks[i].First;
                int count = (i + 1 < _decks.Count ? _decks[i + 1].First : _count) - first;
                _mesh.SetSubMesh(i, new SubMeshDescriptor(first * 6, count * 6) { firstVertex = first * 4, vertexCount = count * 4 }, quick);
            }
        }

        private void AddTile(FloorLiquidCatalog catalog, FloorLiquidView.Wet wet, float mostHere, ref Deck deck)
        {
            float loose = 1f - FloorLiquidLook.Held(wet.Look.Heat);
            float drops = Mathf.Min(FewestOnTile + (wet.Litres * DropsPerLitre), mostHere) * loose * Mathf.Clamp01(wet.Litres / 0.03f);
            if (!wet.HasLook || drops <= 0f)
            {
                return;
            }

            float thickness = wet.Look.Thickness;
            float reach = FloorLiquidMound.Reach(catalog, wet.Litres, thickness);
            float2 centre = FloorLiquidMound.Centre(catalog, wet.Entry, wet.Litres, thickness, 0f);
            float3 home = new(wet.Tile.Grid.x + centre.x, wet.FloorY, wet.Tile.Grid.y + centre.y);
            half4 deep = new(wet.Look.Deep);
            half4 thin = new(wet.Look.Thin);
            Random random = new(math.hash(new int2(wet.Tile.Grid.x, wet.Tile.Grid.y)) | 1u);
            for (int i = 0; i < drops && _count < Most; i++)
            {
                float2 way = random.NextFloat2Direction();
                float out1 = math.lerp(0.25f, 1.5f, math.sqrt(random.NextFloat()));
                float size = random.NextFloat();
                float up = random.NextFloat();
                float seed = random.NextFloat();

                // Over the pool they hang above it, out past its edge at any height.
                float2 off = Inside(centre + (way * reach * out1), wet.Open) - centre;
                float height = out1 < 1f ? math.lerp(0.68f, Highest, up * up) : math.lerp(0.22f, Highest * 0.85f, up);

                // The last one grows and shrinks as the pool fills and dries, so none pops in or out.
                float radius = math.lerp(Smallest, Biggest, size * size * size * size) * math.saturate(drops - i);
                AddDrop(ref deck, home, new float4(off, height, wet.Look.Surface.x), radius, seed, deep, thin);
            }
        }

        // Kept off the sides a wall or a shut door holds the liquid in on.
        private static float2 Inside(float2 at, byte open)
        {
            at.y = (open & 1) == 0 ? math.min(at.y, ShutSide) : at.y;
            at.x = (open & 2) == 0 ? math.min(at.x, ShutSide) : at.x;
            at.y = (open & 4) == 0 ? math.max(at.y, -ShutSide) : at.y;
            at.x = (open & 8) == 0 ? math.max(at.x, -ShutSide) : at.x;
            return at;
        }

        private void AddDrop(ref Deck deck, float3 home, float4 spot, float radius, float seed, half4 deep, half4 thin)
        {
            Vertex corner = new() { Home = home, Spot = spot, Deep = deep, Thin = thin };
            int first = _count * 4;
            for (int i = 0; i < 4; i++)
            {
                corner.Corner = new float4((i & 1) == 0 ? -1f : 1f, i < 2 ? -1f : 1f, radius, seed);
                _vertices[first + i] = corner;
            }

            Bounds drop = new((Vector3)home + (Vector3.up * (Highest * 0.5f)), new Vector3(4f, Highest + 0.6f, 4f));
            if (_count == deck.First)
            {
                deck.Bounds = drop;
            }
            else
            {
                deck.Bounds.Encapsulate(drop);
            }

            _count++;
        }

        private void EnsureMesh()
        {
            if (_mesh != null)
            {
                return;
            }

            _vertices = new NativeArray<Vertex>(Most * 4, Allocator.Persistent);
            _mesh = new Mesh { name = nameof(FloorLiquidDroplets), hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(Most * 4, Layout);
            ushort[] indices = new ushort[Most * 6];
            for (int i = 0; i < Most; i++)
            {
                int corner = i * 4;
                int at = i * 6;
                indices[at] = (ushort)corner;
                indices[at + 1] = (ushort)(corner + 2);
                indices[at + 2] = (ushort)(corner + 1);
                indices[at + 3] = (ushort)(corner + 1);
                indices[at + 4] = (ushort)(corner + 2);
                indices[at + 5] = (ushort)(corner + 3);
            }

            _mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            _mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
        }

        private struct Deck
        {
            public int MapId;

            /// <summary>The first of its drops; they run to the next one's.</summary>
            public int First;

            /// <summary>The box round its drops, on the map.</summary>
            public Bounds Bounds;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            /// <summary>The middle of its pool, on the floor, on its map.</summary>
            public float3 Home;

            /// <summary>x, y: which corner of its quad, -1 or 1; z: its radius in metres; w: a number of its own, 0 to 1.</summary>
            public float4 Corner;

            /// <summary>x, y: metres off its home along its map's X and Z it hangs; z: metres over the floor; w: its liquid's shine.</summary>
            public float4 Spot;

            public half4 Deep;
            public half4 Thin;
        }
    }
}
