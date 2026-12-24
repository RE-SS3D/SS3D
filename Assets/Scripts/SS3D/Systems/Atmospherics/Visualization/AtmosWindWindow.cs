using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Blends wind kept per tile (<see cref="AtmosSentWind"/>, <see cref="AtmosGridWind"/>) as <see cref="AtmosAtlasWind"/>
    /// blends the atlas: over the tile a place lies on and those around it.
    /// </summary>
    internal sealed class AtmosWindWindow
    {
        /// <summary>One tile's packed flow and mask; false when it isn't known.</summary>
        internal interface ITiles
        {
            bool TryGetTile(TileCoord tile, out float flowX, out float flowZ, out byte mask);
        }

        private readonly float[] _flow = new float[9 * 2];
        private readonly byte[] _mask = new byte[9];

        /// <summary>The wind at a place on a map, in the world; false when the tile it lies on isn't known.</summary>
        public bool TrySample<TTiles>(TTiles tiles, MapPoint at, out Vector3 wind)
            where TTiles : struct, ITiles
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int texel = (dz + 1) * 3 + dx + 1;
                    if (!tiles.TryGetTile(at.Tile.Offset(dx, dz), out float flowX, out float flowZ, out byte mask))
                    {
                        (flowX, flowZ, mask) = (0.5f, 0.5f, AtmosCellVisualEncoding.MaskEmpty);
                    }

                    _flow[texel * 2] = flowX;
                    _flow[texel * 2 + 1] = flowZ;
                    _mask[texel] = mask;
                }
            }

            var bounds = new Vector4(at.Tile.Grid.x - 1, at.Tile.Grid.y - 1, 3, 3);
            bool known = AtmosAtlasWind.TrySampleAt(_flow, _mask, bounds, at.Position, out wind);
            wind = at.ToWorld(wind);
            return known;
        }
    }
}
