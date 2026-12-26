using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: draws a region of floor liquid aboard a shuttle where the shuttle is. Its mesh is in the shuttle's coordinates
    /// and so is what <c>StationLiquid.shader</c> draws on it: <c>_LiquidDeck</c> tells it where the region lies on this peer's
    /// <see cref="TileChart"/>, so the ripples and the waves stay with the deck as it flies and turns.
    /// </summary>
    internal static class FloorLiquidDeck
    {
        private static readonly int DeckId = Shader.PropertyToID("_LiquidDeck");

        /// <summary>
        /// Takes a region's place and bounds from its map to the world. Null for one of the station's, which are the world's.
        /// </summary>
        /// <param name="block">The region's own properties, made here the first time.</param>
        public static MaterialPropertyBlock Place(TileCoord region, Matrix4x4 onMap, ref MaterialPropertyBlock block, ref Bounds bounds, out Matrix4x4 placed)
        {
            MapFrame frame = TileMaps.FrameOf(region.MapId);
            placed = onMap;
            if (frame.IsWorld)
            {
                return null;
            }

            placed = frame.Matrix * onMap;
            bounds = frame.ToWorld(bounds);
            Vector3 chart = TileMaps.OnChart(region.MapId, onMap.GetPosition());
            block ??= new MaterialPropertyBlock();
            block.SetVector(DeckId, new Vector4(chart.x, chart.z, 1f, 0f));
            return block;
        }
    }
}
