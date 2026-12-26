#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Client: the scorch set as a per-tile texture the station shaders read (<c>Station_Soot</c> in <c>StationScorch.hlsl</c>,
    /// called from <c>StationFlat.hlsl</c>): <c>_SS3DScorch</c> (R8, one texel per tile) and <c>_SS3DScorchBounds</c>
    /// (min x, min z, width, height in tiles of the
    /// <see cref="TileChart"/>; width 0 = nothing charred).
    /// </summary>
    public static class AtmosScorchView
    {
        private static readonly int ScorchId = Shader.PropertyToID("_SS3DScorch");
        private static readonly int BoundsId = Shader.PropertyToID("_SS3DScorchBounds");
        private static readonly int MaskId = Shader.PropertyToID("_SS3DScorchMask");

        /// <summary>The flamethrower's scorch blot; the shader stamps it to shape the char.</summary>
        private const string MaskResource = "Combat/NapalmScorch";

        /// <summary>Largest texture side; a set spread wider than this is cut at the far edge.</summary>
        private const int MaxSide = 1024;

        private static Texture2D ScorchTexture;
        private static Texture2D ScorchMask;

        /// <summary>Rebuilds the texture from every charred cell (<see cref="AtmosScorch.KeyOf"/> → byte level); none clears it.</summary>
        /// <param name="chart">Where a shuttle's cells go; without one only the station's are drawn.</param>
        public static void Apply(IEnumerable<KeyValuePair<long, byte>> cells, int count, TileChart chart = null)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;

            if (cells == null || count == 0)
            {
                Clear();
                return;
            }

            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            foreach (KeyValuePair<long, byte> cell in cells)
            {
                if (!TryPlace(cell.Key, chart, out Vector2Int tile))
                    continue;

                minX = Mathf.Min(minX, tile.x);
                minZ = Mathf.Min(minZ, tile.y);
                maxX = Mathf.Max(maxX, tile.x);
                maxZ = Mathf.Max(maxZ, tile.y);
            }

            if (minX > maxX)
            {
                Clear();
                return;
            }

            // One clear texel round the edge, so bilinear filtering fades the char out instead of clamping it outward.
            minX--;
            minZ--;
            int width = Mathf.Min(maxX - minX + 2, MaxSide);
            int height = Mathf.Min(maxZ - minZ + 2, MaxSide);

            if (ScorchTexture == null || ScorchTexture.width != width || ScorchTexture.height != height)
            {
                DestroyTexture();

                ScorchTexture = new Texture2D(width, height, TextureFormat.R8, false, true)
                {
                    name = "SS3D Scorch",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave,
                };
            }

            byte[] pixels = new byte[width * height];
            foreach (KeyValuePair<long, byte> cell in cells)
            {
                if (!TryPlace(cell.Key, chart, out Vector2Int tile))
                    continue;

                int x = tile.x - minX;
                int z = tile.y - minZ;
                if (x < width && z < height)
                    pixels[z * width + x] = cell.Value;
            }

            ScorchTexture.LoadRawTextureData(pixels);
            ScorchTexture.Apply(false, false);
            Shader.SetGlobalTexture(ScorchId, ScorchTexture);
            if (ScorchMask == null)
                ScorchMask = Resources.Load<Texture2D>(MaskResource);
            Shader.SetGlobalTexture(MaskId, ScorchMask);
            Shader.SetGlobalVector(BoundsId, new Vector4(minX, minZ, width, height));
        }

        public static void Clear()
        {
            Shader.SetGlobalVector(BoundsId, Vector4.zero);
            DestroyTexture();
        }

        private static bool TryPlace(long key, TileChart chart, out Vector2Int tile)
        {
            TileCoord coord = AtmosScorch.FromKey(key);
            Vector2Int offset = default;
            bool isPlaced = chart != null ? chart.TryGetOffset(coord.MapId, out offset) : coord.MapId == TileMapRegistry.StationId;
            tile = coord.Grid + offset;
            return isPlaced;
        }

        // Destroy is refused outside Play Mode (edit-mode tests, a cleared editor session).
        private static void DestroyTexture()
        {
            if (ScorchTexture == null)
                return;

            if (UnityEngine.Application.isPlaying)
                Object.Destroy(ScorchTexture);
            else
                Object.DestroyImmediate(ScorchTexture);
            ScorchTexture = null;
        }
    }
}
