using System;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// A pure client's wind aboard shuttles, for the prediction <see cref="AtmosAtlasWind"/> does from the station's atlas.
    /// The atlas is one texture over the station, so what arrives for other maps is kept here by tile. A map that leaves
    /// keeps its entries: the server keeps its cells too, and goes on sending only what changes in them.
    /// </summary>
    public sealed class AtmosGridWind
    {
        private const int Size = AtmosConstants.ChunkSize;

        // By the chunk's first tile.
        private readonly CellMap<Chunk> _chunks = new();
        private readonly AtmosWindWindow _window = new();

        /// <summary>Keeps <paramref name="patch"/> if it is a shuttle's; false for the station's, which goes to the atlas.</summary>
        public bool Take(AtmosChunkPatch patch)
        {
            if (patch.MapId == TileMapRegistry.StationId)
            {
                return false;
            }

            TileCoord key = new(patch.MapId, patch.ChunkKey * Size);
            if (!_chunks.TryGetValue(key, out Chunk chunk))
            {
                _chunks[key] = chunk = new Chunk();
            }

            for (int cell = 0; cell < AtmosChunkPatch.CellCount; cell++)
            {
                if (patch.Carries(cell))
                {
                    chunk.Flow[cell * 2] = patch.Flow[cell * 2];
                    chunk.Flow[cell * 2 + 1] = patch.Flow[cell * 2 + 1];
                    chunk.Mask[cell] = patch.Mask[cell];
                }
            }

            return true;
        }

        /// <summary>The wind at a place aboard, in the world; false when nothing was sent for its tile.</summary>
        public bool TrySampleAt(MapPoint at, out Vector3 wind) => _window.TrySample(new Tiles(_chunks), at, out wind);

        private sealed class Chunk
        {
            public readonly float[] Flow = new float[AtmosChunkPatch.CellCount * 2];
            public readonly byte[] Mask = new byte[AtmosChunkPatch.CellCount];

            public Chunk() => Array.Fill(Flow, 0.5f);
        }

        private readonly struct Tiles : AtmosWindWindow.ITiles
        {
            private readonly CellMap<Chunk> _chunks;

            public Tiles(CellMap<Chunk> chunks) => _chunks = chunks;

            public bool TryGetTile(TileCoord tile, out float flowX, out float flowZ, out byte mask)
            {
                TileCoord key = tile.BlockOf(Size);
                if (!_chunks.TryGetValue(key, out Chunk chunk))
                {
                    (flowX, flowZ, mask) = (0f, 0f, 0);
                    return false;
                }

                int local = (tile.Grid.y - key.Grid.y) * Size + tile.Grid.x - key.Grid.x;
                (flowX, flowZ, mask) = (chunk.Flow[local * 2], chunk.Flow[local * 2 + 1], chunk.Mask[local]);
                return true;
            }
        }
    }
}
