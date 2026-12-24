using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Builds a single-chunk <see cref="AtmosChunkPatch"/> straight from the authoritative
    /// simulation, mirroring the per-texel encoding <see cref="AtmosGpuUploader"/> uses so a
    /// network client's atlas matches the host's. Server-only.
    /// Reuses patch buffers across builds — FishNet serializes synchronously in
    /// <c>RpcApplyChunkPatch</c> before the next build overwrites them.
    /// </summary>
    public sealed class AtmosChunkPatchBuilder
    {
        // Below this a fading fire is out, so it stops being sent. The dirty tracker's fire threshold.
        private const float FireOutBelow = 0.02f;

        private float[] _visualFire = Array.Empty<float>();
        private readonly ulong[] _fading = new ulong[AtmosChunkPatch.ChangedWords];
        private readonly float[] _pressure = new float[AtmosChunkPatch.CellCount];
        private readonly float[] _temperature = new float[AtmosChunkPatch.CellCount];
        private readonly Color32[] _composition = new Color32[AtmosChunkPatch.CellCount];
        private readonly byte[] _vapour = new byte[AtmosChunkPatch.CellCount];
        private readonly float[] _flow = new float[AtmosChunkPatch.CellCount * 2];
        private readonly float[] _fireIntensity = new float[AtmosChunkPatch.CellCount];
        private readonly byte[] _mask = new byte[AtmosChunkPatch.CellCount];

        /// <summary>
        /// The cells of the last <see cref="Build"/> whose visual fire is fading out after the burn. The simulation doesn't
        /// move for them, so the dirty tracker won't see it; the sender marks them changed so each step of the fade goes out.
        /// </summary>
        public ulong[] FadingCells => _fading;

        /// <param name="chunkIndex">The chunk's index in <see cref="AtmosSimulation.Chunks"/>, which says which map it is on.</param>
        /// <param name="advanceFire">
        /// The broadcast decays each cell's visual fire once per patch it sends. A one-off copy for a single client (Room air's
        /// resync) passes false: it reads the fire as last broadcast and changes nothing, so it can't speed up everyone's decay.
        /// </param>
        public AtmosChunkPatch Build(AtmosSimulation simulation, int chunkIndex, bool advanceFire = true)
        {
            EnsureCapacity(simulation.CellCount);

            TileChunkRef chunk = simulation.Chunks[chunkIndex];
            var patch = new AtmosChunkPatch
            {
                MapId = chunk.MapId,
                ChunkKey = chunk.ChunkKey,
                Pressure = _pressure,
                Temperature = _temperature,
                Composition = _composition,
                Vapour = _vapour,
                Flow = _flow,
                FireIntensity = _fireIntensity,
                Mask = _mask,
            };

            int baseIndex = chunkIndex * AtmosConstants.CellsPerChunk;
            Array.Clear(_fading, 0, _fading.Length);

            for (int localZ = 0; localZ < AtmosConstants.ChunkSize; localZ++)
            {
                for (int localX = 0; localX < AtmosConstants.ChunkSize; localX++)
                {
                    int local = localZ * AtmosConstants.ChunkSize + localX;
                    int cellIndex = baseIndex + local;
                    BuildCell(simulation, patch, cellIndex, local, advanceFire);
                }
            }

            return patch;
        }

        private void BuildCell(AtmosSimulation simulation, AtmosChunkPatch patch, int cellIndex, int local, bool advanceFire)
        {
            AtmosCellMeta meta = simulation.CellMeta[cellIndex];
            float pressure = simulation.GetCellPressure(cellIndex);

            float simFire = simulation.BurnIntensity.IsCreated ? simulation.BurnIntensity[cellIndex] : 0f;
            float decayedFire = _visualFire[cellIndex] * (advanceFire ? AtmosVisualMetrics.VisualFireDecayPerTick : 1f);
            if (decayedFire < FireOutBelow)
                decayedFire = 0f;

            float visualFire = Mathf.Max(simFire, decayedFire);
            if (advanceFire)
                _visualFire[cellIndex] = visualFire;

            if (decayedFire > simFire)
                AtmosChunkPatch.Set(_fading, local);

            patch.Pressure[local] = pressure;
            patch.Temperature[local] = meta.Temperature;
            patch.FireIntensity[local] = visualFire;
            byte mask = AtmosCellVisualEncoding.EncodeMask(simulation, cellIndex);
            patch.Mask[local] = mask;
            patch.Composition[local] = AtmosCellVisualEncoding.EncodeComposition(simulation, cellIndex, mask);
            patch.Vapour[local] = AtmosCellVisualEncoding.EncodeVapour(simulation, cellIndex, mask);

            AtmosCellVisualEncoding.PackFlow(
                AtmosCellVisualEncoding.EncodeFlow(AtmosWind.SampleCell(simulation, cellIndex)), patch.Flow, local);
        }

        private void EnsureCapacity(int cellCount)
        {
            if (_visualFire.Length >= cellCount)
                return;

            var grown = new float[cellCount];
            Array.Copy(_visualFire, grown, _visualFire.Length);
            _visualFire = grown;
        }
    }
}
