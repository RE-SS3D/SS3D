using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Builds GPU atlas textures from the authoritative turf gas simulation.
    /// </summary>
    public sealed class AtmosGpuUploader : IDisposable
    {
        // Sim burn intensity is cleared every tick; decay the uploaded fire texture slower so
        // flames read longer than a single 0.2s plasma reaction step.
        private const float VisualFireDecayPerTick = AtmosVisualMetrics.VisualFireDecayPerTick;

        // The last atlas's fire, which this one fades from. It keeps that atlas's origin and width: the window follows the player.
        private NativeArray<float> _lastFireTexels;

        private Texture2D _pressure;
        private Texture2D _temperature;
        private Texture2D _composition;
        private Texture2D _vapour;
        private Texture2D _flow;
        private Texture2D _fireIntensity;
        private Texture2D _mask;

        // What the job fills. The arrays beside them are the copies a snapshot's readers hold.
        private NativeArray<float> _pressureTexels;
        private NativeArray<float> _temperatureTexels;
        private NativeArray<Color32> _compositionTexels;
        private NativeArray<byte> _vapourTexels;
        private NativeArray<Vector2> _flowTexels;
        private NativeArray<float> _fireTexels;
        private NativeArray<byte> _maskTexels;
        private NativeList<Vector3Int> _chunks;

        private float[] _pressureScratch;
        private float[] _temperatureScratch;
        private Color32[] _compositionScratch;
        private byte[] _vapourScratch;
        private float[] _flowScratch;
        private float[] _fireScratch;
        private byte[] _maskScratch;

        private readonly AtmosVisualActivity _activity = new(AtmosCellVisualEncoding.VapourHazeByte);

        private int _atlasWidth;
        private int _atlasHeight;
        private int _minTileX;
        private int _minTileZ;
        private int _mapId = -1;
        private bool _valid;

        private readonly TileChart _chart;

        /// <param name="chart">Where shuttles' chunks go; without one only the simulation's own map is uploaded.</param>
        public AtmosGpuUploader(TileChart chart = null)
        {
            _chart = chart;
        }

        public bool IsValid => _valid;

        /// <summary>
        /// Rebuild atlas from simulation. When <paramref name="aoiMinX"/> is set, only that inclusive
        /// tile window is filled (host play AOI), widened to take in the shuttles; otherwise bounds cover all sim chunks.
        /// </summary>
        public void Refresh(
            AtmosSimulation simulation,
            int? aoiMinX = null,
            int? aoiMinZ = null,
            int? aoiMaxX = null,
            int? aoiMaxZ = null)
        {
            _valid = false;
            if (simulation == null || simulation.CellCount == 0)
                return;

            int minX;
            int minZ;
            int maxX;
            int maxZ;
            if (aoiMinX.HasValue && aoiMinZ.HasValue && aoiMaxX.HasValue && aoiMaxZ.HasValue)
            {
                minX = aoiMinX.Value;
                minZ = aoiMinZ.Value;
                maxX = aoiMaxX.Value;
                maxZ = aoiMaxZ.Value;
                if (maxX < minX || maxZ < minZ)
                    return;

                IncludeShuttles(ref minX, ref minZ, ref maxX, ref maxZ);
            }
            else if (!TryComputeBounds(simulation, out minX, out minZ, out maxX, out maxZ))
            {
                return;
            }

            int dataWidth = maxX - minX + 1;
            int dataHeight = maxZ - minZ + 1;
            int atlasWidth = NextPowerOfTwo(dataWidth);
            int atlasHeight = NextPowerOfTwo(dataHeight);

            EnsureAtlas(atlasWidth, atlasHeight);

            var lastOrigin = new Vector2Int(_minTileX, _minTileZ);
            int lastWidth = _mapId == simulation.MapId ? _atlasWidth : 0;
            (_lastFireTexels, _fireTexels) = (_fireTexels, _lastFireTexels);

            _minTileX = minX;
            _minTileZ = minZ;
            _atlasWidth = atlasWidth;
            _atlasHeight = atlasHeight;
            _mapId = simulation.MapId;
            Fill(simulation, maxX, maxZ, lastOrigin, lastWidth);
            UploadTextures();
            _valid = true;
        }

        private void Fill(AtmosSimulation simulation, int maxX, int maxZ, Vector2Int lastOrigin, int lastWidth)
        {
            if (!_chunks.IsCreated)
                _chunks = new NativeList<Vector3Int>(64, Allocator.Persistent);

            _chunks.Clear();
            for (int i = 0; i < simulation.Chunks.Count; i++)
            {
                if (!TryPlace(simulation, i, out Vector2Int origin))
                    continue;

                int x = origin.x;
                int z = origin.y;
                if (x <= maxX && z <= maxZ && x + AtmosConstants.ChunkSize > _minTileX && z + AtmosConstants.ChunkSize > _minTileZ)
                    _chunks.Add(new Vector3Int(x - _minTileX, z - _minTileZ, i * AtmosConstants.CellsPerChunk));
            }

            new FillJob
            {
                Chunks = _chunks.AsArray(),
                Meta = simulation.CellMeta,
                Links = simulation.Neighbours,
                Flows = simulation.EdgeFlow,
                Moles = simulation.MolesRead,
                Burn = simulation.BurnIntensity,
                GasTypes = simulation.GasTypeCount,
                Width = _atlasWidth,
                FilledWidth = maxX - _minTileX + 1,
                FilledHeight = maxZ - _minTileZ + 1,
                Pressure = _pressureTexels,
                Temperature = _temperatureTexels,
                Composition = _compositionTexels,
                Vapour = _vapourTexels,
                Flow = _flowTexels,
                LastFire = _lastFireTexels,
                LastOffset = new Vector2Int(_minTileX, _minTileZ) - lastOrigin,
                LastWidth = lastWidth,
                Fire = _fireTexels,
                Mask = _maskTexels,
            }.Run();

            _pressureTexels.CopyTo(_pressureScratch);
            _temperatureTexels.CopyTo(_temperatureScratch);
            _compositionTexels.CopyTo(_compositionScratch);
            _vapourTexels.CopyTo(_vapourScratch);
            _flowTexels.Reinterpret<float>(sizeof(float) * 2).CopyTo(_flowScratch);
            _fireTexels.CopyTo(_fireScratch);
            _maskTexels.CopyTo(_maskScratch);
        }

        public AtmosRenderContext.Snapshot BuildSnapshot(GasVisualProfileBuilder.GpuSet gasProfiles)
        {
            _activity.Changed(new AtmosAtlasCells
            {
                Origin = new Vector2Int(_minTileX, _minTileZ),
                Width = _atlasWidth,
                Height = _atlasHeight,
                Pressure = _pressureScratch,
                Temperature = _temperatureScratch,
                Composition = _compositionScratch,
                Fire = _fireScratch,
                Vapour = _vapourScratch,
                Scatter = gasProfiles.Scatter,
                Emission = gasProfiles.Emission,
                Misc = gasProfiles.Misc,
                IgnitionTemperature = AtmosFluxConstants.PlasmaIgnitionTemperature,
                ShuttlesFrom = _chart?.Edge ?? int.MaxValue,
            });

            return new AtmosRenderContext.Snapshot
            {
                Pressure = _pressure,
                Temperature = _temperature,
                Composition = _composition,
                Vapour = _vapour,
                Flow = _flow,
                FlowData = _flowScratch,
                FlowVisualGain = AtmosCellVisualEncoding.VisualFlowGain,
                PressureData = _pressureScratch,
                TemperatureData = _temperatureScratch,
                MaskData = _maskScratch,
                FireIntensity = _fireIntensity,
                FireData = _fireScratch,
                Mask = _mask,
                AtlasBounds = new Vector4(_minTileX, _minTileZ, _atlasWidth, _atlasHeight),
                MapId = _mapId,
                Valid = _valid,
                Activity = _activity,
                IgnitionTemperature = AtmosFluxConstants.PlasmaIgnitionTemperature,
                GasScatter = gasProfiles.Scatter,
                GasEmission = gasProfiles.Emission,
                GasMisc = gasProfiles.Misc,
            };
        }

        public void Dispose()
        {
            DestroyTexture(ref _pressure);
            DestroyTexture(ref _temperature);
            DestroyTexture(ref _composition);
            DestroyTexture(ref _vapour);
            DestroyTexture(ref _flow);
            DestroyTexture(ref _fireIntensity);
            DestroyTexture(ref _mask);
            Free(ref _pressureTexels);
            Free(ref _temperatureTexels);
            Free(ref _compositionTexels);
            Free(ref _vapourTexels);
            Free(ref _flowTexels);
            Free(ref _fireTexels);
            Free(ref _lastFireTexels);
            Free(ref _maskTexels);
            if (_chunks.IsCreated)
                _chunks.Dispose();
            _valid = false;
        }

        private bool TryPlace(AtmosSimulation simulation, int chunk, out Vector2Int origin)
        {
            TileChunkRef placed = simulation.Chunks[chunk];
            origin = placed.ChunkKey * AtmosConstants.ChunkSize;
            return _chart != null ? _chart.TryPlaceChunk(placed.MapId, origin, out origin) : placed.MapId == simulation.MapId;
        }

        private void IncludeShuttles(ref int minX, ref int minZ, ref int maxX, ref int maxZ)
        {
            if (_chart == null)
                return;

            for (int i = 0; i < _chart.Blocks.Count; i++)
            {
                TileChart.Block block = _chart.Blocks[i];
                minX = Mathf.Min(minX, block.Tiles.xMin);
                minZ = Mathf.Min(minZ, block.Tiles.yMin);
                maxX = Mathf.Max(maxX, block.Tiles.xMax - 1);
                maxZ = Mathf.Max(maxZ, block.Tiles.yMax - 1);
            }
        }

        private bool TryComputeBounds(AtmosSimulation simulation, out int minX, out int minZ, out int maxX, out int maxZ)
        {
            minX = int.MaxValue;
            minZ = int.MaxValue;
            maxX = int.MinValue;
            maxZ = int.MinValue;

            IReadOnlyList<TileChunkRef> chunks = simulation.Chunks;
            if (chunks == null || chunks.Count == 0)
                return false;

            for (int i = 0; i < chunks.Count; i++)
            {
                if (!TryPlace(simulation, i, out Vector2Int origin))
                    continue;

                int chunkMinX = origin.x;
                int chunkMinZ = origin.y;
                int chunkMaxX = chunkMinX + AtmosConstants.ChunkSize - 1;
                int chunkMaxZ = chunkMinZ + AtmosConstants.ChunkSize - 1;

                if (chunkMinX < minX) minX = chunkMinX;
                if (chunkMinZ < minZ) minZ = chunkMinZ;
                if (chunkMaxX > maxX) maxX = chunkMaxX;
                if (chunkMaxZ > maxZ) maxZ = chunkMaxZ;
            }

            return maxX >= minX;
        }

        private void EnsureAtlas(int width, int height)
        {
            int pixelCount = width * height;
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _pressure, width, height, TextureFormat.RFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _temperature, width, height, TextureFormat.RFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _composition, width, height, TextureFormat.RGBA32, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _vapour, width, height, TextureFormat.R8, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _flow, width, height, TextureFormat.RGFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _fireIntensity, width, height, TextureFormat.RFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _mask, width, height, TextureFormat.R8, FilterMode.Point);

            EnsureScratch(ref _pressureScratch, pixelCount);
            EnsureScratch(ref _temperatureScratch, pixelCount);
            EnsureScratch(ref _compositionScratch, pixelCount);
            EnsureScratch(ref _vapourScratch, pixelCount);
            EnsureScratch(ref _flowScratch, pixelCount * 2);
            EnsureScratch(ref _fireScratch, pixelCount);
            EnsureScratch(ref _maskScratch, pixelCount);

            EnsureTexels(ref _pressureTexels, pixelCount);
            EnsureTexels(ref _temperatureTexels, pixelCount);
            EnsureTexels(ref _compositionTexels, pixelCount);
            EnsureTexels(ref _vapourTexels, pixelCount);
            EnsureTexels(ref _flowTexels, pixelCount);
            EnsureTexels(ref _fireTexels, pixelCount);
            EnsureTexels(ref _lastFireTexels, pixelCount);
            EnsureTexels(ref _maskTexels, pixelCount);
        }

        private static void EnsureScratch<T>(ref T[] scratch, int length)
        {
            if (scratch == null || scratch.Length != length)
                scratch = new T[length];
        }

        private static void EnsureTexels<T>(ref NativeArray<T> texels, int length)
            where T : struct
        {
            if (texels.IsCreated && texels.Length == length)
                return;

            Free(ref texels);
            texels = new NativeArray<T>(length, Allocator.Persistent);
        }

        private static void Free<T>(ref NativeArray<T> texels)
            where T : struct
        {
            if (texels.IsCreated)
                texels.Dispose();

            texels = default;
        }

        private void UploadTextures()
        {
            _pressure.SetPixelData(_pressureScratch, 0);
            _pressure.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _temperature.SetPixelData(_temperatureScratch, 0);
            _temperature.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _composition.SetPixelData(_compositionScratch, 0);
            _composition.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _vapour.SetPixelData(_vapourScratch, 0);
            _vapour.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _flow.SetPixelData(_flowScratch, 0);
            _flow.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _fireIntensity.SetPixelData(_fireScratch, 0);
            _fireIntensity.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _mask.SetPixelData(_maskScratch, 0);
            _mask.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static int NextPowerOfTwo(int value) => AtmosGpuAtlasTextureUtility.NextPowerOfTwo(value);

        private static void DestroyTexture(ref Texture2D texture) => AtmosGpuAtlasTextureUtility.DestroyTexture(ref texture);

        // Empties the atlas and writes each texel of the window that has a cell. The window takes 6,400 tiles round a host, every tick.
        [BurstCompile]
        private struct FillJob : IJob
        {
            /// <summary>Each chunk touching the window: its first tile's texel, which may lie outside it, and its first cell.</summary>
            [ReadOnly] public NativeArray<Vector3Int> Chunks;
            public NativeArray<AtmosCellMeta>.ReadOnly Meta;
            public NativeArray<AtmosNeighbours>.ReadOnly Links;
            public NativeArray<AtmosEdgeFlow>.ReadOnly Flows;
            public NativeArray<float>.ReadOnly Moles;
            public NativeArray<float>.ReadOnly Burn;
            public int GasTypes;
            public int Width;
            public int FilledWidth;
            public int FilledHeight;
            public NativeArray<float> Pressure;
            public NativeArray<float> Temperature;
            public NativeArray<Color32> Composition;
            public NativeArray<byte> Vapour;
            public NativeArray<Vector2> Flow;
            [ReadOnly] public NativeArray<float> LastFire;

            /// <summary>From a texel of this atlas to the same tile's texel in the last one.</summary>
            public Vector2Int LastOffset;
            public int LastWidth;
            public NativeArray<float> Fire;
            public NativeArray<byte> Mask;

            public void Execute()
            {
                for (int i = 0; i < Pressure.Length; i++)
                {
                    Pressure[i] = 0f;
                    Temperature[i] = 0f;
                    Composition[i] = default;
                    Vapour[i] = 0;
                    Flow[i] = new Vector2(0.5f, 0.5f);
                    Fire[i] = 0f;
                    Mask[i] = 0;
                }

                foreach (Vector3Int chunk in Chunks)
                {
                    for (int local = 0; local < AtmosConstants.CellsPerChunk; local++)
                    {
                        int x = chunk.x + (local % AtmosConstants.ChunkSize);
                        int z = chunk.y + (local / AtmosConstants.ChunkSize);
                        if (x >= 0 && z >= 0 && x < FilledWidth && z < FilledHeight)
                            Write((z * Width) + x, chunk.z + local, FadingFire(x, z));
                    }
                }
            }

            private float FadingFire(int x, int z)
            {
                int lastX = x + LastOffset.x;
                int lastTexel = ((z + LastOffset.y) * LastWidth) + lastX;
                return lastX >= 0 && lastX < LastWidth && lastTexel >= 0 && lastTexel < LastFire.Length
                    ? LastFire[lastTexel] * VisualFireDecayPerTick
                    : 0f;
            }

            private void Write(int texel, int cell, float fadingFire)
            {
                AtmosCellMeta meta = Meta[cell];
                float moles = 0f;
                for (int gas = 0; gas < GasTypes; gas++)
                    moles += Moles[(cell * AtmosConstants.MaxGasTypes) + gas];

                Pressure[texel] = AtmosFluxConstants.PressureKpa(moles, meta.Temperature, meta.Volume);
                Temperature[texel] = meta.Temperature;
                Fire[texel] = Mathf.Max(Burn[cell], fadingFire);
                byte mask = AtmosCellVisualEncoding.EncodeMask(meta.State, Links[cell]);
                Mask[texel] = mask;
                if (mask != AtmosCellVisualEncoding.MaskBlocked)
                {
                    Composition[texel] = AtmosCellVisualEncoding.EncodeComposition(Moles, cell);
                    Vapour[texel] = GasTypes <= AtmosConstants.WaterVapour.Value
                        ? (byte)0
                        : AtmosCellVisualEncoding.EncodeVapour(Moles[GasMixture.GetMoleIndex(cell, AtmosConstants.WaterVapour)]);
                }

                Vector2 flow = AtmosCellVisualEncoding.EncodeFlow(AtmosWind.SampleCell(Meta, Flows, Links, Moles, GasTypes, cell));
                Flow[texel] = (flow * 0.5f) + new Vector2(0.5f, 0.5f);
            }
        }
    }
}
