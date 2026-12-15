using SS3D.Attributes;
using Unity.Mathematics;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquids lying mixed on one floor tile: up to four kinds (<see cref="FloorLiquidKinds"/>) and the litres of each.
    /// Litres are never lost in it: one kind too many, or a trace of one, counts as more of whatever there is most of.
    /// </summary>
    [MatterState]
    public struct FloorLiquidMix
    {
        public const int Slots = 4;

        // Less of a kind than this is a trace, and gives its place up.
        private const float Trace = 0.0005f;

        /// <summary>The kind in each place, 0 for none.</summary>
        public int4 Kinds;

        public float4 Litres;

        public FloorLiquidMix(byte kind, float litres)
        {
            Kinds = new int4(kind, 0, 0, 0);
            Litres = new float4(litres, 0f, 0f, 0f);
        }

        public float Total => math.csum(Litres);

        /// <summary>The kind there is most of, 0 if it is empty.</summary>
        public byte Main => (byte)Kinds[MainSlot];

        private int MainSlot
        {
            get
            {
                int most = 0;
                for (int slot = 1; slot < Slots; slot++)
                {
                    if (Litres[slot] > Litres[most])
                    {
                        most = slot;
                    }
                }

                return most;
            }
        }

        public float LitresOf(byte kind)
        {
            float litres = 0f;
            for (int slot = 0; slot < Slots; slot++)
            {
                litres += Kinds[slot] == kind && kind != 0 ? Litres[slot] : 0f;
            }

            return litres;
        }

        public void Add(int kind, float litres)
        {
            if (kind == 0 || litres <= 0f)
            {
                return;
            }

            int free = -1;
            for (int slot = 0; slot < Slots; slot++)
            {
                if (Kinds[slot] == kind)
                {
                    Litres[slot] += litres;
                    return;
                }

                if (Kinds[slot] == 0 && free < 0)
                {
                    free = slot;
                }
            }

            if (free < 0)
            {
                Litres[MainSlot] += litres;
                return;
            }

            Kinds[free] = kind;
            Litres[free] = litres;
        }

        public void Add(in FloorLiquidMix other)
        {
            for (int slot = 0; slot < Slots; slot++)
            {
                Add(other.Kinds[slot], other.Litres[slot]);
            }
        }

        /// <summary>The same mix, <paramref name="litres"/> of it.</summary>
        public FloorLiquidMix Share(float litres)
        {
            float total = Total;
            FloorLiquidMix share = this;
            share.Litres = total > 0f ? Litres * (litres / total) : float4.zero;
            return share;
        }

        /// <summary>
        /// The kinds and, in the same order, the share of each in 255ths, for the wire: a byte each, the first lowest. The
        /// litres aren't in it.
        /// </summary>
        public readonly void Pack(out uint kinds, out uint shares)
        {
            kinds = 0;
            shares = 0;
            float total = math.csum(Litres);
            for (int slot = 0; slot < Slots; slot++)
            {
                if (Kinds[slot] == 0 || total <= 0f)
                {
                    continue;
                }

                uint share = (uint)math.clamp((int)math.round(Litres[slot] / total * 255f), 1, 255);
                kinds |= (uint)Kinds[slot] << (slot * 8);
                shares |= share << (slot * 8);
            }
        }

        /// <summary>The mix <see cref="Pack"/> packed, <paramref name="litres"/> of it.</summary>
        public static FloorLiquidMix Unpack(uint kinds, uint shares, float litres)
        {
            float4 parts = new(shares & 255u, (shares >> 8) & 255u, (shares >> 16) & 255u, shares >> 24);
            return new FloorLiquidMix
            {
                Kinds = new int4((int)(kinds & 255u), (int)((kinds >> 8) & 255u), (int)((kinds >> 16) & 255u), (int)(kinds >> 24)),
                Litres = parts * (litres / math.max(math.csum(parts), 1f)),
            };
        }

        /// <summary>Counts traces as more of the main kind, so they don't keep a place from another.</summary>
        public void Tidy()
        {
            int main = MainSlot;
            for (int slot = 0; slot < Slots; slot++)
            {
                if (slot == main || Kinds[slot] == 0 || Litres[slot] >= Trace)
                {
                    continue;
                }

                Litres[main] += Litres[slot];
                Litres[slot] = 0f;
                Kinds[slot] = 0;
            }
        }
    }
}
