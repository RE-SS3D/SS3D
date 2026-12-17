using SS3D.Attributes;
using Unity.Mathematics;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquids lying mixed on one floor tile: up to four kinds (<see cref="FloorLiquidKinds"/>) and the litres of each.
    /// It never renames a litre: a fifth kind has no place in it (<see cref="TryAdd"/>) and stays where it came from, or what
    /// there is least of makes way through the ledger (2026-12_matter-model.md Decision 85). Only a picture of a mix, such as a
    /// sole's print or what a client is shown, counts one kind too many as more of the main one (<see cref="Blend"/>).
    /// </summary>
    [MatterState]
    public struct FloorLiquidMix
    {
        public const int Slots = 4;

        /// <summary>Less of a kind than this is a trace: it gives its place up to another, and isn't shown.</summary>
        public const float Trace = 0.0005f;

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

        /// <summary>Adds litres of a kind. False, with nothing added, for a fifth kind.</summary>
        public bool TryAdd(int kind, float litres)
        {
            if (kind == 0 || litres <= 0f)
            {
                return true;
            }

            int free = -1;
            for (int slot = 0; slot < Slots; slot++)
            {
                if (Kinds[slot] == kind)
                {
                    Litres[slot] += litres;
                    return true;
                }

                if (Kinds[slot] == 0 && free < 0)
                {
                    free = slot;
                }
            }

            if (free < 0)
            {
                return false;
            }

            Kinds[free] = kind;
            Litres[free] = litres;
            return true;
        }

        /// <summary>Adds all of another mix that has a place in this one (<see cref="TryAdd"/>).</summary>
        public void Add(in FloorLiquidMix other)
        {
            for (int slot = 0; slot < Slots; slot++)
            {
                TryAdd(other.Kinds[slot], other.Litres[slot]);
            }
        }

        /// <summary>For a picture of a mix, not matter: as <see cref="TryAdd"/>, a fifth kind counted as more of the main one.</summary>
        public void Blend(int kind, float litres)
        {
            if (!TryAdd(kind, litres))
            {
                Litres[MainSlot] += litres;
            }
        }

        /// <inheritdoc cref="Blend(int, float)"/>
        public void Blend(in FloorLiquidMix other)
        {
            for (int slot = 0; slot < Slots; slot++)
            {
                Blend(other.Kinds[slot], other.Litres[slot]);
            }
        }

        public readonly bool Holds(int kind) => math.any(Kinds == kind);

        /// <summary>How many kinds this and <paramref name="other"/> hold between them.</summary>
        public readonly int KindsWith(in FloorLiquidMix other)
        {
            int kinds = math.csum(math.select(int4.zero, new int4(1), Kinds != 0));
            for (int slot = 0; slot < Slots; slot++)
            {
                kinds += other.Kinds[slot] != 0 && !Holds(other.Kinds[slot]) ? 1 : 0;
            }

            return kinds;
        }

        /// <summary>
        /// The slot of the kind that must make way for <paramref name="arriving"/> to fit in: what there is least of that isn't
        /// arriving too. False if it fits, or nothing can.
        /// </summary>
        public readonly bool TryFindCrowded(in FloorLiquidMix arriving, out int least)
        {
            least = -1;
            if (KindsWith(arriving) <= Slots)
            {
                return false;
            }

            for (int slot = 0; slot < Slots; slot++)
            {
                if (Kinds[slot] != 0 && !arriving.Holds(Kinds[slot]) && (least < 0 || Litres[slot] < Litres[least]))
                {
                    least = slot;
                }
            }

            return least >= 0;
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

        /// <summary>Gives up the places of kinds there is nothing left of.</summary>
        public void DropEmpty()
        {
            bool4 held = Litres > 0f;
            Kinds = math.select(int4.zero, Kinds, held);
            Litres = math.select(float4.zero, Litres, held);
        }

        /// <summary>For a picture of a mix, not matter: traces counted as more of the main kind.</summary>
        public void BlendTraces()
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
