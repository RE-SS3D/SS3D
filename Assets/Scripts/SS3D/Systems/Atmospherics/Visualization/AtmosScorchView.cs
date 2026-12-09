using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Client: the scorch set as a per-tile texture the station shaders read (<c>Station_Soot</c> in <c>StationScorch.hlsl</c>,
    /// called from <c>StationFlat.hlsl</c>): <c>_SS3DScorch</c> (R8, one texel per tile) and <c>_SS3DScorchBounds</c>
    /// (min x, min z, width, height in tiles; width 0 = nothing charred).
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

        public static void Apply(int[] packedCoords, byte[] levels)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;

            if (packedCoords == null || levels == null || packedCoords.Length == 0)
            {
                Clear();
                return;
            }

            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            int count = Mathf.Min(packedCoords.Length, levels.Length);
            for (int i = 0; i < count; i++)
            {
                Vector2Int tile = AtmosScorch.Unpack(packedCoords[i]);
                minX = Mathf.Min(minX, tile.x);
                minZ = Mathf.Min(minZ, tile.y);
                maxX = Mathf.Max(maxX, tile.x);
                maxZ = Mathf.Max(maxZ, tile.y);
            }

            // One clear texel round the edge, so bilinear filtering fades the char out instead of clamping it outward.
            minX--;
            minZ--;
            int width = Mathf.Min(maxX - minX + 2, MaxSide);
            int height = Mathf.Min(maxZ - minZ + 2, MaxSide);

            if (ScorchTexture == null || ScorchTexture.width != width || ScorchTexture.height != height)
            {
                if (ScorchTexture != null)
                    Object.Destroy(ScorchTexture);

                ScorchTexture = new Texture2D(width, height, TextureFormat.R8, false, true)
                {
                    name = "SS3D Scorch",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave,
                };
            }

            byte[] pixels = new byte[width * height];
            for (int i = 0; i < count; i++)
            {
                Vector2Int tile = AtmosScorch.Unpack(packedCoords[i]);
                int x = tile.x - minX;
                int z = tile.y - minZ;
                if (x < width && z < height)
                    pixels[z * width + x] = levels[i];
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
            if (ScorchTexture != null)
            {
                Object.Destroy(ScorchTexture);
                ScorchTexture = null;
            }
        }
    }
}
