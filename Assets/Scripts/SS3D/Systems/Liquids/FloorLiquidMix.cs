using Unity.Mathematics;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquids lying mixed on one floor tile: up to four kinds (<see cref="FloorLiquidKinds"/>) and the litres of each.
    /// Litres are never lost in it: one kind too many, or a trace of one, counts as more of whatever there is most of.
    /// </summary>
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
