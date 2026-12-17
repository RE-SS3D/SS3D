using System.Collections.Generic;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Server containers as the exchange ledger sees them (2026-12_matter-model.md, Decision 63): a slot each registers, reused
    /// once it leaves. A container's matter is mL of reagents inside and moles at the ledger; its heat is its contents' and its
    /// vessel's.
    /// </summary>
    public sealed class ContainerReservoirs : IMatterReservoirs
    {
        private readonly List<SubstanceContainer> _slots = new();
        private readonly Stack<int> _free = new();

        /// <summary>Gives <paramref name="container"/> a slot, or returns the one it has.</summary>
        public int Register(SubstanceContainer container)
        {
            if (container.LedgerSlot >= 0)
            {
                return container.LedgerSlot;
            }

            int slot;
            if (_free.Count > 0)
            {
                slot = _free.Pop();
                _slots[slot] = container;
            }
            else
            {
                slot = _slots.Count;
                _slots.Add(container);
            }

            container.LedgerSlot = slot;
            MatterAudit.Joined(container.LedgerAvailable, 1);
            return slot;
        }

        public void Unregister(SubstanceContainer container)
        {
            int slot = container.LedgerSlot;
            if (slot >= 0 && slot < _slots.Count && ReferenceEquals(_slots[slot], container))
            {
                MatterAudit.Joined(container.LedgerAvailable, -1);
                _slots[slot] = null;
                _free.Push(slot);
            }

            container.LedgerSlot = -1;
        }

        public void Clear()
        {
            foreach (SubstanceContainer container in _slots)
            {
                if (container != null)
                {
                    container.LedgerSlot = -1;
                }
            }

            _slots.Clear();
            _free.Clear();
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

        public float Available(int site, ushort reagent) => TryGet(site, out SubstanceContainer container) ? container.LedgerAvailable(reagent) : 0f;

        public bool Accepts(int site, ushort reagent) => TryGet(site, out SubstanceContainer container) && container.LedgerAccepts(reagent);

        public float Take(int site, ushort reagent, float moles) => TryGet(site, out SubstanceContainer container) ? container.LedgerTake(reagent, moles) : 0f;

        public void Put(int site, ushort reagent, float moles, float joules)
        {
            if (TryGet(site, out SubstanceContainer container))
            {
                container.LedgerPut(reagent, moles, joules);
            }
        }

        public float HeatOf(int site, ushort reagent, float moles, float kelvin) =>
            TryGet(site, out SubstanceContainer container) ? container.LedgerHeatOf(reagent, moles, kelvin) : 0f;

        public bool TryGetHeat(int site, out float kelvin, out float capacity)
        {
            kelvin = 0f;
            capacity = 0f;
            if (!TryGet(site, out SubstanceContainer container) || container.HeatCapacity <= 0f)
            {
                return false;
            }

            kelvin = container.HeatJoules / container.HeatCapacity;
            capacity = container.HeatCapacity;
            return true;
        }

        public void AddHeat(int site, float joules)
        {
            if (TryGet(site, out SubstanceContainer container))
            {
                container.LedgerAddHeat(joules);
            }
        }

        private bool TryGet(int site, out SubstanceContainer container)
        {
            container = site >= 0 && site < _slots.Count ? _slots[site] : null;
            return container != null;
        }
    }
}
