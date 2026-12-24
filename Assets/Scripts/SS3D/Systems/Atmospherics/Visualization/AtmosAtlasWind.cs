using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// <see cref="AtmosWind.SampleAt"/> read from a client's atlas instead of the simulation, so an owning client can predict
    /// the wind its body walks into (body-network.md, P4.4). The atlas holds each tile's <see cref="AtmosWind.SampleCell"/>,
    /// so this blends the same tiles with the same weights: only into tiles that aren't walls or closed doors, with vacuum as
    /// still air, up to the sim's top speed (<see cref="AtmosCellVisualEncoding.FlowFullScaleSpeed"/>). It differs from
    /// the server in two small ways: flow is 8 bits per axis on the wire, and an edge sealed between two open tiles still
    /// blends, since the mask is per tile.
    /// </summary>
    public static class AtmosAtlasWind
    {
        /// <summary>Wind at <paramref name="world"/> from what this client was sent; false with no data for that tile.</summary>
        public static bool TrySampleAt(Vector3 world, out Vector3 wind)
        {
            wind = Vector3.zero;
            if (AtmosRenderContext.IsDebugSnapshotOverrideEnabled())
                return false;

            MapPoint at = MapPoint.Under(world);
            if (at.Tile.MapId != TileMapRegistry.StationId)
                return SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.TrySampleGridWind(at, out wind);

            return AtmosRenderContext.TryGetSnapshot(out AtmosRenderContext.Snapshot snapshot)
                && TrySampleAt(snapshot.FlowData, snapshot.MaskData, snapshot.AtlasBounds, world, out wind);
        }

        /// <summary>Wind at <paramref name="world"/> from a packed flow atlas and its mask; false for a tile it holds no data for.</summary>
        public static bool TrySampleAt(float[] flow, byte[] mask, Vector4 atlasBounds, Vector3 world, out Vector3 wind)
        {
            wind = Vector3.zero;
            int width = (int)atlasBounds.z;
            int height = (int)atlasBounds.w;
            if (flow == null || mask == null || flow.Length < width * height * 2 || mask.Length < width * height)
                return false;

            float localX = world.x - atlasBounds.x;
            float localZ = world.z - atlasBounds.y;
            int x = Mathf.RoundToInt(localX);
            int z = Mathf.RoundToInt(localZ);
            int cell = Texel(x, z, width, height);
            if (cell < 0 || mask[cell] == AtmosCellVisualEncoding.MaskEmpty)
                return false;

            if (mask[cell] == AtmosCellVisualEncoding.MaskBlocked)
                return true;

            float offsetX = localX - x;
            float offsetZ = localZ - z;
            int stepX = offsetX >= 0f ? 1 : -1;
            int stepZ = offsetZ >= 0f ? 1 : -1;
            float weightX = Mathf.Abs(offsetX);
            float weightZ = Mathf.Abs(offsetZ);

            int neighbourX = Open(mask, x + stepX, z, width, height);
            int neighbourZ = Open(mask, x, z + stepZ, width, height);
            int diagonal = neighbourX >= 0 || neighbourZ >= 0 ? Open(mask, x + stepX, z + stepZ, width, height) : -1;

            float total = 0f;
            Blend(flow, mask, cell, (1f - weightX) * (1f - weightZ), ref wind, ref total);
            Blend(flow, mask, neighbourX, weightX * (1f - weightZ), ref wind, ref total);
            Blend(flow, mask, neighbourZ, (1f - weightX) * weightZ, ref wind, ref total);
            Blend(flow, mask, diagonal, weightX * weightZ, ref wind, ref total);
            wind = total > 0f ? wind / total : Vector3.zero;
            return true;
        }

        /// <summary>One tile's wind in m/s, the inverse of <see cref="AtmosCellVisualEncoding.EncodeFlow"/>.</summary>
        public static Vector3 DecodeCell(float[] flow, int texel)
        {
            var encoded = new Vector2(flow[texel * 2] * 2f - 1f, flow[texel * 2 + 1] * 2f - 1f);
            Vector2 wind = encoded * (Mathf.Min(encoded.magnitude, 1f) * AtmosCellVisualEncoding.FlowFullScaleSpeed);
            return new Vector3(wind.x, 0f, wind.y);
        }

        private static int Texel(int x, int z, int width, int height) =>
            x < 0 || z < 0 || x >= width || z >= height ? -1 : z * width + x;

        /// <summary>The texel at (x, z) when the wind can blend into it, as <c>AtmosWind.OpenNeighbour</c>; otherwise -1.</summary>
        private static int Open(byte[] mask, int x, int z, int width, int height)
        {
            int texel = Texel(x, z, width, height);
            return texel >= 0 && mask[texel] != AtmosCellVisualEncoding.MaskEmpty
                && mask[texel] != AtmosCellVisualEncoding.MaskBlocked ? texel : -1;
        }

        private static void Blend(float[] flow, byte[] mask, int texel, float weight, ref Vector3 wind, ref float total)
        {
            if (texel < 0) return;
            if (mask[texel] == AtmosCellVisualEncoding.MaskSimulated) wind += DecodeCell(flow, texel) * weight;
            total += weight;
        }
    }
}
