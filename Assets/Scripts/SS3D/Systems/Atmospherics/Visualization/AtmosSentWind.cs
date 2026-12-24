#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Server: the wind as remote clients were sent it, so a remote owner's step can be pushed by the wind its owner read.
    /// The owner reads its wind from its atmos atlas (<see cref="AtmosAtlasWind"/>) at its body's position each tick; the
    /// server used its own 5 Hz sample from where the body stood up to a quarter second before. In a doorway's steep draught
    /// the two differed by up to 1.2 m/s, the copies drifted apart and caught the frame differently, and the owner was
    /// corrected by up to 34 cm (mppm:wind-door, 2026-12-14). This keeps the last <see cref="Versions"/> broadcast versions
    /// of each chunk's flow and mask, rounded as the wire rounds them, so the server reads the atlas the owner had at the
    /// input's seen tick, at the same spot, with the same blend.
    /// <para>
    /// Only broadcast patches count: a resync patch goes to one client, so a chunk only ever resynced reads as unknown and
    /// the caller falls back to its own sample. A tick lower than the last recorded starts afresh (a new session).
    /// A delta patch changes only its cells, on top of the version before it (or unknown cells, as on the client).
    /// </para>
    /// </summary>
    public static class AtmosSentWind
    {
        /// <summary>Versions kept per chunk: at the 5 Hz atmos tick, well past the 16 ticks an input may look back.</summary>
        public const int Versions = 8;

        private const int Size = AtmosConstants.ChunkSize;

        private sealed class Chunk
        {
            public readonly uint[] Ticks = new uint[Versions];
            public readonly float[][] Flow = new float[Versions][];
            public readonly byte[][] Mask = new byte[Versions][];
            public int Count;
            public int Newest = -1;
        }

        // By the chunk's first tile.
        [RoundScoped]
        private static readonly CellMap<Chunk> Chunks = new();
        private static readonly float[] WindowFlow = new float[9 * 2];
        private static readonly byte[] WindowMask = new byte[9];
        private static uint LastTick;

        /// <summary>Records <paramref name="patch"/> as broadcast at server tick <paramref name="tick"/>, and returns it to send.</summary>
        public static AtmosChunkPatch Sent(AtmosChunkPatch patch, uint tick)
        {
            if (tick < LastTick)
            {
                Clear();
            }

            LastTick = tick;
            TileCoord key = new(patch.MapId, patch.ChunkKey * Size);
            if (!Chunks.TryGetValue(key, out Chunk chunk))
            {
                Chunks[key] = chunk = new Chunk();
            }

            int previous = chunk.Newest;
            int slot = (chunk.Newest + 1) % Versions;
            float[] flow = chunk.Flow[slot] ??= new float[AtmosChunkPatch.CellCount * 2];
            byte[] mask = chunk.Mask[slot] ??= new byte[AtmosChunkPatch.CellCount];
            if (patch.IsDelta)
            {
                if (previous >= 0)
                {
                    Array.Copy(chunk.Flow[previous], flow, flow.Length);
                    Array.Copy(chunk.Mask[previous], mask, mask.Length);
                }
                else
                {
                    Array.Fill(flow, 0.5f);
                    Array.Clear(mask, 0, mask.Length);
                }
            }

            for (int cell = 0; cell < AtmosChunkPatch.CellCount; cell++)
            {
                if (!patch.Carries(cell))
                {
                    continue;
                }

                flow[cell * 2] = AtmosChunkPatchSerializer.UnpackUnit(AtmosChunkPatchSerializer.PackUnit(patch.Flow[cell * 2]));
                flow[cell * 2 + 1] = AtmosChunkPatchSerializer.UnpackUnit(AtmosChunkPatchSerializer.PackUnit(patch.Flow[cell * 2 + 1]));
                mask[cell] = patch.Mask[cell];
            }
            chunk.Ticks[slot] = tick;
            chunk.Newest = slot;
            chunk.Count = Mathf.Min(chunk.Count + 1, Versions);
            return patch;
        }

        /// <summary>
        /// The wind at <paramref name="world"/> as a client that had seen server tick <paramref name="seenTick"/> read it from
        /// its atlas; false when the tile under it wasn't sent by then.
        /// </summary>
        public static bool TrySampleAt(uint seenTick, Vector3 world, out Vector3 wind)
        {
            TileCoord under = TileCoord.At(world, TileMapRegistry.StationId);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int texel = (dz + 1) * 3 + dx + 1;
                    if (!TryGetTile(under.Offset(dx, dz), seenTick, out float flowX, out float flowZ, out byte mask))
                    {
                        (flowX, flowZ, mask) = (0.5f, 0.5f, AtmosCellVisualEncoding.MaskEmpty);
                    }

                    WindowFlow[texel * 2] = flowX;
                    WindowFlow[texel * 2 + 1] = flowZ;
                    WindowMask[texel] = mask;
                }
            }

            return AtmosAtlasWind.TrySampleAt(WindowFlow, WindowMask, new Vector4(under.Grid.x - 1, under.Grid.y - 1, 3, 3), world, out wind);
        }

        /// <summary>Forgets every chunk (a new session, or a test).</summary>
        public static void Clear()
        {
            Chunks.Clear();
            LastTick = 0;
        }

        /// <summary>A round's wind goes with its station; the next station's patches send it again.</summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "the wind the station's patches carried, which nothing takes back")]
        private static int ClearRound()
        {
            int found = Chunks.Count;
            Clear();
            return found;
        }

        private static bool TryGetTile(TileCoord tile, uint seenTick, out float flowX, out float flowZ, out byte mask)
        {
            (flowX, flowZ, mask) = (0f, 0f, 0);
            TileCoord key = tile.BlockOf(Size);
            if (!Chunks.TryGetValue(key, out Chunk chunk))
            {
                return false;
            }

            // The newest version the client had by its seen tick.
            for (int back = 0; back < chunk.Count; back++)
            {
                int slot = (chunk.Newest - back + Versions) % Versions;
                if (chunk.Ticks[slot] > seenTick)
                {
                    continue;
                }

                int local = (tile.Grid.y - key.Grid.y) * Size + tile.Grid.x - key.Grid.x;
                (flowX, flowZ, mask) = (chunk.Flow[slot][local * 2], chunk.Flow[slot][local * 2 + 1], chunk.Mask[slot][local]);
                return true;
            }

            return false;
        }
    }
}
