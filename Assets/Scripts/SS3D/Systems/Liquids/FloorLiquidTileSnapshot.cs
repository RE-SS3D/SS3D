using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// One wet tile as the server sends it (<see cref="FloorLiquidSubSystem"/>). One with no litres has dried. Only fields go
    /// over the wire.
    /// </summary>
    public struct FloorLiquidTileSnapshot
    {
        public Vector2Int Tile;
        public float Litres;

        /// <summary>The kinds in the mix and, in the same order, the share of each in 255ths: a byte each, the first lowest.</summary>
        public uint Kinds;
        public uint Shares;

        /// <summary>How far what stains has dried, in 255ths.</summary>
        public byte Dryness;

        /// <summary>Metres: the floor the liquid lies on.</summary>
        public float FloorY;

        /// <summary>Where the liquid came into the tile, from its middle, in 127ths of half a metre.</summary>
        public sbyte EntryX;
        public sbyte EntryZ;

        /// <summary>Bit per side (0 +Z, 1 +X, 2 −Z, 3 −X): liquid here may reach the floor tile that way.</summary>
        public byte Open;

        /// <summary>How fast the wind drives the liquid here, in 127ths of <see cref="FloorLiquidTiles.MostRun"/>.</summary>
        public sbyte RunX;
        public sbyte RunZ;

        // What must change before the tile is sent again: less doesn't show. Litres, and as a share of the tile's; 255ths
        // of the mix; 255ths of drying; 127ths of half a metre and of the most run.
        private const float LeastLitres = 0.01f;
        private const float LeastShare = 0.05f;
        private const int LeastMix = 6;
        private const int LeastDrying = 16;
        private const int LeastPlace = 3;

        public void SetMix(in FloorLiquidMix mix)
        {
            Litres = mix.Total;
            Kinds = 0;
            Shares = 0;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (mix.Kinds[slot] == 0 || Litres <= 0f)
                {
                    continue;
                }

                uint share = (uint)math.clamp((int)math.round(mix.Litres[slot] / Litres * 255f), 1, 255);
                Kinds |= (uint)mix.Kinds[slot] << (slot * 8);
                Shares |= share << (slot * 8);
            }
        }

        public readonly FloorLiquidMix GetMix()
        {
            FloorLiquidMix mix = default;
            float4 shares = new(Shares & 255u, (Shares >> 8) & 255u, (Shares >> 16) & 255u, Shares >> 24);
            mix.Kinds = new int4((int)(Kinds & 255u), (int)((Kinds >> 8) & 255u), (int)((Kinds >> 16) & 255u), (int)(Kinds >> 24));
            mix.Litres = shares * (Litres / math.max(math.csum(shares), 1f));
            return mix;
        }

        /// <summary>Whether this differs from what was <paramref name="sent"/> of the tile before by enough to be seen.</summary>
        public readonly bool IsNews(in FloorLiquidTileSnapshot sent)
        {
            if (Open != sent.Open || Kinds != sent.Kinds || FloorY != sent.FloorY
                || math.abs(Litres - sent.Litres) >= math.max(LeastLitres, sent.Litres * LeastShare))
            {
                return true;
            }

            bool stillOrNot = (RunX == 0 && RunZ == 0) != (sent.RunX == 0 && sent.RunZ == 0);
            if (stillOrNot || math.abs(RunX - sent.RunX) >= LeastPlace || math.abs(RunZ - sent.RunZ) >= LeastPlace
                || math.abs(EntryX - sent.EntryX) >= LeastPlace || math.abs(EntryZ - sent.EntryZ) >= LeastPlace)
            {
                return true;
            }

            if (math.abs(Dryness - sent.Dryness) >= LeastDrying || (Dryness == 255 && sent.Dryness != 255))
            {
                return true;
            }

            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                int share = (int)((Shares >> (slot * 8)) & 255u);
                int before = (int)((sent.Shares >> (slot * 8)) & 255u);
                if (math.abs(share - before) >= LeastMix)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
