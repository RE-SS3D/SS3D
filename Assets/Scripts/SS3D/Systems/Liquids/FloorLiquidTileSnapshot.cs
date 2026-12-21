using SS3D.Systems.Tile;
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
        public TileCoord Tile;
        public float Litres;

        /// <summary>The kinds in the mix and the share of each (<see cref="FloorLiquidMix.Pack"/>).</summary>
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

        /// <summary>Bit per side, as <see cref="Open"/>: liquid here runs off into space that way.</summary>
        public byte Spill;

        /// <summary>
        /// Bit per side, as <see cref="Open"/>: shut by a whole tile, a wall or a shut door, which a deep pool is drawn on into,
        /// out of sight, rather than standing short of what is seen of it.
        /// </summary>
        public byte Solid;

        /// <summary>How fast the wind drives the liquid here, in 127ths of <see cref="FloorLiquidTiles.MostRun"/>.</summary>
        public sbyte RunX;
        public sbyte RunZ;

        /// <summary>How much of it is frozen, in 255ths (<see cref="FloorLiquidHeat"/>); any at all is 1 or more.</summary>
        public byte Frozen;

        /// <summary>How strongly it burns, in 255ths; 0 when it doesn't.</summary>
        public byte Burning;

        // What must change before the tile is sent again: less doesn't show. Litres, and as a share of the tile's; 255ths
        // of the mix; 255ths of drying and of frost, and an eighth of fire's; 127ths of half a metre and of the most run.
        private const float LeastLitres = 0.01f;
        private const float LeastShare = 0.05f;
        private const int LeastMix = 6;
        private const int LeastDrying = 16;
        private const int LeastFire = 32;
        private const int LeastPlace = 3;

        /// <summary>The mix as it looks: traces don't show, so one coming or going isn't news.</summary>
        public void SetMix(FloorLiquidMix mix)
        {
            mix.BlendTraces();
            Litres = mix.Total;
            mix.Pack(out Kinds, out Shares);
        }

        public readonly FloorLiquidMix GetMix() => FloorLiquidMix.Unpack(Kinds, Shares, Litres);

        /// <summary>Whether this differs from what was <paramref name="sent"/> of the tile before by enough to be seen.</summary>
        public readonly bool IsNews(in FloorLiquidTileSnapshot sent)
        {
            if (Open != sent.Open || Spill != sent.Spill || Solid != sent.Solid || Kinds != sent.Kinds || FloorY != sent.FloorY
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

            if ((Burning == 0) != (sent.Burning == 0) || math.abs(Burning - sent.Burning) >= LeastFire
                || (Frozen == 0) != (sent.Frozen == 0) || math.abs(Frozen - sent.Frozen) >= LeastDrying || (Frozen == 255 && sent.Frozen != 255))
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
