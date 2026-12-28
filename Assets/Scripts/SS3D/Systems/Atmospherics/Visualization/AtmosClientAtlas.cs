using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Client-side counterpart to <see cref="AtmosGpuUploader"/>. Instead of reading a local
    /// simulation, it caches the latest <see cref="AtmosChunkPatch"/> per chunk received over the
    /// network and rebuilds the same GPU atlas layout from that cache.
    /// <para>
    /// The cache holds its own copy of each chunk. A whole-chunk patch replaces it; a delta merges its cells into it, and a
    /// delta for a chunk not seen yet starts that chunk with every other cell unknown (<see cref="AtmosCellVisualEncoding.MaskEmpty"/>,
    /// which is not vacuum).
    /// </para>
    /// <para>
    /// A shuttle's chunks lie beside the station's, where the <see cref="TileChart"/> has them; they wait in the cache until
    /// their map is there, and go with it.
    /// </para>
    /// </summary>
    public sealed class AtmosClientAtlas : IDisposable
    {
        /// <summary>By the chunk's first tile.</summary>
        private readonly CellMap<AtmosChunkPatch> _chunks = new();
        private readonly HashSet<int> _placedMaps = new();
        private readonly List<TileCoord> _gone = new();
        private readonly TileChart _chart;

        private Texture2D _pressure;
        private Texture2D _temperature;
        private Texture2D _composition;
        private Texture2D _haze;
        private Texture2D _flow;
        private Texture2D _fireIntensity;
        private Texture2D _mask;

        private float[] _pressureScratch = Array.Empty<float>();
        private float[] _temperatureScratch = Array.Empty<float>();
        private Color32[] _compositionScratch = Array.Empty<Color32>();
        private ushort[] _hazeScratch = Array.Empty<ushort>();
        private float[] _flowScratch = Array.Empty<float>();
        private float[] _fireScratch = Array.Empty<float>();
        private byte[] _maskScratch = Array.Empty<byte>();

        private readonly AtmosVisualActivity _activity = new(AtmosCellVisualEncoding.VapourHazeByte, AtmosCellVisualEncoding.SmokeHazeByte);

        private int _atlasWidth;
        private int _atlasHeight;
        private int _minTileX;
        private int _minTileZ;
        private int _mapId = -1;
        private int _layout = -1;
        private bool _valid;

        /// <param name="chart">Without one every chunk lies where its own map has it.</param>
        public AtmosClientAtlas(TileChart chart = null)
        {
            _chart = chart;
        }

        public bool IsValid => _valid;

        public void ApplyChunkPatch(AtmosChunkPatch received)
        {
            var chunk = new TileCoord(received.MapId, received.ChunkKey * AtmosConstants.ChunkSize);
            if (!_chunks.TryGetValue(chunk, out AtmosChunkPatch patch))
                _chunks[chunk] = patch = UnknownChunk(received);

            Merge(received, patch);
            if (_chart == null || received.MapId == TileMapRegistry.StationId || _mapId < 0)
                _mapId = _chart == null ? received.MapId : TileMapRegistry.StationId;

            Rebuild(patch);
        }

        /// <summary>Writes every chunk again if the chart was laid out anew since; false when nothing changed.</summary>
        public bool TryFollowChart()
        {
            if (_chart == null || _chunks.Count == 0 || _chart.Version == _layout)
                return false;

            Rebuild(null);
            return true;
        }

        private void Rebuild(AtmosChunkPatch? changed)
        {
            bool isLaidAnew = _chart != null && _chart.Version != _layout;
            if (isLaidAnew)
            {
                _layout = _chart.Version;
                DropGoneMaps();
            }

            if (!TryComputeBounds(out int minX, out int minZ, out int atlasWidth, out int atlasHeight))
            {
                _valid = false;
                return;
            }

            bool boundsChanged = !_valid || isLaidAnew
                || minX != _minTileX || minZ != _minTileZ
                || atlasWidth != _atlasWidth || atlasHeight != _atlasHeight;

            if (boundsChanged)
            {
                _minTileX = minX;
                _minTileZ = minZ;
                _atlasWidth = atlasWidth;
                _atlasHeight = atlasHeight;

                EnsureAtlas(atlasWidth, atlasHeight);
                ClearScratch(atlasWidth * atlasHeight);

                foreach (AtmosChunkPatch cached in _chunks.Values)
                    WriteChunkIntoScratch(cached);
            }
            else if (changed.HasValue)
            {
                WriteChunkIntoScratch(changed.Value);
            }

            UploadTextures();
            _valid = true;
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
                Haze = _hazeScratch,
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
                Haze = _haze,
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
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _pressure);
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _temperature);
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _composition);
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _haze);
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _flow);
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _fireIntensity);
            AtmosGpuAtlasTextureUtility.DestroyTexture(ref _mask);
            _chunks.Clear();
            _placedMaps.Clear();
            _valid = false;
        }

        // An id is given out again, so a new shuttle would start with the air of the one that had it.
        private void DropGoneMaps()
        {
            _gone.Clear();
            foreach (TileCoord chunk in _chunks.Keys)
            {
                if (_chart.TryGetOffset(chunk.MapId, out _))
                    _placedMaps.Add(chunk.MapId);
                else if (_placedMaps.Contains(chunk.MapId))
                    _gone.Add(chunk);
            }

            foreach (TileCoord chunk in _gone)
            {
                _chunks.Remove(chunk);
                _placedMaps.Remove(chunk.MapId);
            }
        }

        private bool TryPlace(AtmosChunkPatch patch, out Vector2Int origin)
        {
            origin = patch.ChunkKey * AtmosConstants.ChunkSize;
            return _chart == null || _chart.TryPlaceChunk(patch.MapId, origin, out origin);
        }

        private static AtmosChunkPatch UnknownChunk(AtmosChunkPatch received)
        {
            var patch = new AtmosChunkPatch
            {
                MapId = received.MapId,
                ChunkKey = received.ChunkKey,
                Pressure = new float[AtmosChunkPatch.CellCount],
                Temperature = new float[AtmosChunkPatch.CellCount],
                Composition = new Color32[AtmosChunkPatch.CellCount],
                Haze = new ushort[AtmosChunkPatch.CellCount],
                Flow = new float[AtmosChunkPatch.CellCount * 2],
                FireIntensity = new float[AtmosChunkPatch.CellCount],
                Mask = new byte[AtmosChunkPatch.CellCount],
            };

            // Still air; the rest is zero, and the zero mask is MaskEmpty.
            for (int i = 0; i < patch.Flow.Length; i++)
                patch.Flow[i] = 0.5f;

            return patch;
        }

        // Copies the cells the received patch carries into the cached chunk.
        private static void Merge(AtmosChunkPatch received, AtmosChunkPatch cached)
        {
            for (int cell = 0; cell < AtmosChunkPatch.CellCount; cell++)
            {
                if (!received.Carries(cell))
                    continue;

                cached.Pressure[cell] = received.Pressure[cell];
                cached.Temperature[cell] = received.Temperature[cell];
                cached.Composition[cell] = received.Composition[cell];
                cached.Haze[cell] = received.Haze != null ? received.Haze[cell] : (ushort)0;
                cached.FireIntensity[cell] = received.FireIntensity[cell];
                cached.Mask[cell] = received.Mask[cell];
                cached.Flow[cell * 2] = received.Flow[cell * 2];
                cached.Flow[cell * 2 + 1] = received.Flow[cell * 2 + 1];
            }
        }

        private bool TryComputeBounds(out int minX, out int minZ, out int atlasWidth, out int atlasHeight)
        {
            int localMinX = int.MaxValue;
            int localMinZ = int.MaxValue;
            int localMaxX = int.MinValue;
            int localMaxZ = int.MinValue;

            foreach (AtmosChunkPatch chunk in _chunks.Values)
            {
                if (!TryPlace(chunk, out Vector2Int origin))
                    continue;

                localMinX = Mathf.Min(localMinX, origin.x);
                localMinZ = Mathf.Min(localMinZ, origin.y);
                localMaxX = Mathf.Max(localMaxX, origin.x + AtmosConstants.ChunkSize - 1);
                localMaxZ = Mathf.Max(localMaxZ, origin.y + AtmosConstants.ChunkSize - 1);
            }

            minX = minZ = atlasWidth = atlasHeight = 0;
            if (localMinX > localMaxX)
                return false;

            minX = localMinX;
            minZ = localMinZ;
            int dataWidth = localMaxX - localMinX + 1;
            int dataHeight = localMaxZ - localMinZ + 1;
            atlasWidth = AtmosGpuAtlasTextureUtility.NextPowerOfTwo(dataWidth);
            atlasHeight = AtmosGpuAtlasTextureUtility.NextPowerOfTwo(dataHeight);
            return true;
        }

        private void WriteChunkIntoScratch(AtmosChunkPatch patch)
        {
            if (!TryPlace(patch, out Vector2Int origin))
                return;

            for (int localZ = 0; localZ < AtmosConstants.ChunkSize; localZ++)
            {
                for (int localX = 0; localX < AtmosConstants.ChunkSize; localX++)
                {
                    int local = localZ * AtmosConstants.ChunkSize + localX;
                    int texel = GetTexelIndex(origin.x + localX - _minTileX, origin.y + localZ - _minTileZ);
                    if (texel < 0)
                        continue;

                    _pressureScratch[texel] = patch.Pressure[local];
                    _temperatureScratch[texel] = patch.Temperature[local];
                    _compositionScratch[texel] = patch.Composition[local];
                    _hazeScratch[texel] = patch.Haze[local];
                    _fireScratch[texel] = patch.FireIntensity[local];
                    _maskScratch[texel] = patch.Mask[local];

                    int flowIndex = texel * 2;
                    int patchFlowIndex = local * 2;
                    _flowScratch[flowIndex] = patch.Flow[patchFlowIndex];
                    _flowScratch[flowIndex + 1] = patch.Flow[patchFlowIndex + 1];
                }
            }
        }

        private int GetTexelIndex(int localX, int localZ)
        {
            if (localX < 0 || localZ < 0 || localX >= _atlasWidth || localZ >= _atlasHeight)
                return -1;

            return localZ * _atlasWidth + localX;
        }

        private void EnsureAtlas(int width, int height)
        {
            int pixelCount = width * height;
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _pressure, width, height, TextureFormat.RFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _temperature, width, height, TextureFormat.RFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _composition, width, height, TextureFormat.RGBA32, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _haze, width, height, TextureFormat.RG16, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _flow, width, height, TextureFormat.RGFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _fireIntensity, width, height, TextureFormat.RFloat, FilterMode.Bilinear);
            AtmosGpuAtlasTextureUtility.EnsureTexture(ref _mask, width, height, TextureFormat.R8, FilterMode.Point);

            EnsureScratch(ref _pressureScratch, pixelCount);
            EnsureScratch(ref _temperatureScratch, pixelCount);
            EnsureScratch(ref _compositionScratch, pixelCount);
            EnsureScratch(ref _hazeScratch, pixelCount);
            EnsureScratch(ref _flowScratch, pixelCount * 2);
            EnsureScratch(ref _fireScratch, pixelCount);
            EnsureScratch(ref _maskScratch, pixelCount);
        }

        private static void EnsureScratch<T>(ref T[] scratch, int length)
        {
            if (scratch == null || scratch.Length != length)
                scratch = new T[length];
        }

        private void ClearScratch(int pixelCount)
        {
            Array.Clear(_pressureScratch, 0, pixelCount);
            Array.Clear(_temperatureScratch, 0, pixelCount);
            Array.Clear(_fireScratch, 0, pixelCount);
            Array.Clear(_maskScratch, 0, pixelCount);
            Array.Clear(_hazeScratch, 0, pixelCount);

            var clearComposition = new Color32(0, 0, 0, 0);
            for (int i = 0; i < pixelCount; i++)
                _compositionScratch[i] = clearComposition;

            for (int i = 0; i < pixelCount * 2; i += 2)
            {
                _flowScratch[i] = 0.5f;
                _flowScratch[i + 1] = 0.5f;
            }
        }

        private void UploadTextures()
        {
            _pressure.SetPixelData(_pressureScratch, 0);
            _pressure.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _temperature.SetPixelData(_temperatureScratch, 0);
            _temperature.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _composition.SetPixelData(_compositionScratch, 0);
            _composition.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _haze.SetPixelData(_hazeScratch, 0);
            _haze.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _flow.SetPixelData(_flowScratch, 0);
            _flow.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _fireIntensity.SetPixelData(_fireScratch, 0);
            _fireIntensity.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            _mask.SetPixelData(_maskScratch, 0);
            _mask.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }
    }
}
