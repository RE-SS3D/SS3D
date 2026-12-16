using System.Collections.Generic;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The reservoirs of one kind whose sites keep their own stock (<see cref="IMatterHolder"/>): a slot each registers, reused
    /// once it leaves. <see cref="MatterLedger.Holders"/> makes and binds one per kind on first use.
    /// </summary>
    public sealed class MatterHolderReservoirs : IReactiveReservoirs
    {
        private readonly List<IMatterHolder> _slots = new();
        private readonly Stack<int> _free = new();

        /// <summary>Gives <paramref name="holder"/> a slot, or returns the one it has.</summary>
        public int Register(IMatterHolder holder)
        {
            int slot = holder.LedgerSlot;
            if (slot >= 0 && slot < _slots.Count && ReferenceEquals(_slots[slot], holder))
            {
                return slot;
            }

            if (_free.Count > 0)
            {
                slot = _free.Pop();
                _slots[slot] = holder;
            }
            else
            {
                slot = _slots.Count;
                _slots.Add(holder);
            }

            holder.LedgerSlot = slot;
            MatterAudit.Joined(holder.Available, 1);
            return slot;
        }

        public void Unregister(IMatterHolder holder)
        {
            int slot = holder.LedgerSlot;
            if (slot >= 0 && slot < _slots.Count && ReferenceEquals(_slots[slot], holder))
            {
                MatterAudit.Joined(holder.Available, -1);
                _slots[slot] = null;
                _free.Push(slot);
            }

            holder.LedgerSlot = -1;
        }

        /// <inheritdoc/>
        public void CopySites(List<int> into)
        {
            for (int site = 0; site < _slots.Count; site++)
            {
                if (_slots[site] != null)
                {
                    into.Add(site);
                }
            }
        }

        /// <inheritdoc/>
        public double Total(ushort reagent)
        {
            double total = 0d;
            for (int site = 0; site < _slots.Count; site++)
            {
                total += Available(site, reagent);
            }

            return total;
        }

        public float Available(int site, ushort reagent) => TryGet(site, out IMatterHolder holder) ? holder.Available(reagent) : 0f;

        public bool Accepts(int site, ushort reagent) => TryGet(site, out IMatterHolder holder) && holder.Accepts(reagent);

        public float Take(int site, ushort reagent, float moles) => TryGet(site, out IMatterHolder holder) ? holder.Take(reagent, moles) : 0f;

        public void Put(int site, ushort reagent, float moles, float joules)
        {
            if (TryGet(site, out IMatterHolder holder))
            {
                holder.Put(reagent, moles, joules);
            }
        }

        public float HeatOf(int site, ushort reagent, float moles, float kelvin) =>
            TryGet(site, out IMatterHolder holder) ? holder.HeatOf(reagent, moles, kelvin) : 0f;

        public bool TryGetHeat(int site, out float kelvin, out float capacity)
        {
            kelvin = 0f;
            capacity = 0f;
            return TryGet(site, out IMatterHolder holder) && holder.TryGetHeat(out kelvin, out capacity);
        }

        public void AddHeat(int site, float joules)
        {
            if (TryGet(site, out IMatterHolder holder))
            {
                holder.AddHeat(joules);
            }
        }

        private bool TryGet(int site, out IMatterHolder holder)
        {
            holder = site >= 0 && site < _slots.Count ? _slots[site] : null;
            return holder != null;
        }
    }
}
