using System;
using SS3D.Attributes;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Client: which tiles have been mopped since each of the bursts <see cref="GibSpatter"/> remembers, so the shader
    /// (<c>StationBlood.hlsl</c>) leaves that burst's spray off them: off the floor, what is fixed on it and the walls that
    /// face it. A later burst bloodies them again.
    /// </summary>
    internal static class GibSpatterWash
    {
        /// <summary>Tiles each way round a burst's own that it keeps track of (<c>SS3D_WASH_REACH</c>).</summary>
        internal const int Reach = 4;

        // A bit a tile, 24 to a float: as many as a float holds exactly.
        private const int BitsPerFloat = 24;

        private static readonly int WashedId = Shader.PropertyToID("_SS3DSpatterWashed");

        private static readonly Vector4[] Washed = new Vector4[GibSpatter.MostSpatters];
        private static readonly Vector2Int[] Tiles = new Vector2Int[GibSpatter.MostSpatters];

        /// <summary>A new burst takes this place in the shader's list: nothing has been washed of it yet.</summary>
        public static void Begin(int burst, Vector3 centre)
        {
            Tiles[burst] = new Vector2Int(Mathf.RoundToInt(centre.x), Mathf.RoundToInt(centre.z));
            Washed[burst] = Vector4.zero;
            Shader.SetGlobalVectorArray(WashedId, Washed);
        }

        /// <summary><paramref name="washed"/> with the tile this far from the burst's own marked; unchanged past <see cref="Reach"/>.</summary>
        internal static Vector4 With(Vector4 washed, Vector2Int offset)
        {
            if (Mathf.Abs(offset.x) > Reach || Mathf.Abs(offset.y) > Reach)
            {
                return washed;
            }

            int bit = ((offset.y + Reach) * ((Reach * 2) + 1)) + offset.x + Reach;
            washed[bit / BitsPerFloat] = (int)washed[bit / BitsPerFloat] | (1 << (bit % BitsPerFloat));
            return washed;
        }

        /// <summary>A tile was mopped (<see cref="BloodSplats"/> hears of it).</summary>
        internal static void Wash(TileCoord tile, float floorY)
        {
            Vector3 chart = TileMaps.OnChart(tile.MapId, tile.Centre);
            Vector2Int at = new(Mathf.RoundToInt(chart.x), Mathf.RoundToInt(chart.z));
            for (int burst = 0; burst < Washed.Length; burst++)
            {
                Washed[burst] = With(Washed[burst], at - Tiles[burst]);
            }

            Shader.SetGlobalVectorArray(WashedId, Washed);
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Array.Clear(Washed, 0, Washed.Length);
            Array.Clear(Tiles, 0, Tiles.Length);
            return 0;
        }
    }
}
