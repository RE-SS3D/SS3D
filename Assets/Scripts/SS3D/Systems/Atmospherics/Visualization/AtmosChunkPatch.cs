using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// One chunk's worth (<see cref="AtmosConstants.ChunkSize"/> x ChunkSize cells) of GPU
    /// visualization data, sent from the server to clients so pure clients can build the same
    /// atlas <see cref="AtmosGpuUploader"/> builds on the host. See
    /// Documents/architecture/2026-07_atmos-client-visualization-sync.md.
    /// <para>
    /// A patch is the whole chunk, or a delta: <see cref="Changed"/> lists the cells it carries, and only those cells'
    /// values mean anything. The channel arrays are chunk-sized either way, indexed by cell.
    /// </para>
    /// </summary>
    public struct AtmosChunkPatch
    {
        public const int CellCount = AtmosConstants.CellsPerChunk;

        /// <summary>Words in <see cref="Changed"/>: one bit per cell.</summary>
        public const int ChangedWords = CellCount / 64;

        /// <summary>
        /// Serialized size of a whole chunk before run-length encoding (map id, chunk key, then the per-cell channels):
        /// the most a patch costs, and the unit the per-tick byte budget is counted in.
        /// </summary>
        public const int WireBytes = 12 + CellCount * (2 + 2 + 4 + 2 + 2 + 1 + 1);

        public int MapId;

        /// <summary>Chunk grid key (tile coord / ChunkSize), matching <see cref="TileChunkRef.ChunkKey"/>.</summary>
        public Vector2Int ChunkKey;

        /// <summary>
        /// The cells this patch carries, one bit each (<see cref="ChangedWords"/> words, cell <c>i</c> at bit <c>i % 64</c>
        /// of word <c>i / 64</c>); null for the whole chunk.
        /// </summary>
        public ulong[] Changed;

        public float[] Pressure;
        public float[] Temperature;
        public Color32[] Composition;

        /// <summary>Water vapour and tobacco smoke per cell; see <see cref="AtmosCellVisualEncoding.EncodeHaze(AtmosSimulation, int, byte)"/>.</summary>
        public ushort[] Haze;

        /// <summary>Packed 0..1 wind, 2 floats (x, z) per cell; see <see cref="AtmosCellVisualEncoding.PackFlow"/>.</summary>
        public float[] Flow;
        public float[] FireIntensity;
        public byte[] Mask;

        public bool IsDelta => Changed != null;

        /// <summary>Whether this patch carries <paramref name="cell"/>.</summary>
        public bool Carries(int cell) => Changed == null || IsSet(Changed, cell);

        public static bool IsSet(ulong[] cells, int cell) => (cells[cell >> 6] & (1UL << (cell & 63))) != 0;

        public static void Set(ulong[] cells, int cell) => cells[cell >> 6] |= 1UL << (cell & 63);

        /// <summary>How many cells <paramref name="cells"/> lists.</summary>
        public static int Count(ulong[] cells)
        {
            int count = 0;
            for (int i = 0; i < ChangedWords; i++)
            {
                ulong word = cells[i];
                while (word != 0)
                {
                    word &= word - 1;
                    count++;
                }
            }

            return count;
        }
    }
}
