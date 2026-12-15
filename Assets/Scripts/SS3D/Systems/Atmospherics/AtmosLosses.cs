using System;
using Unity.Collections;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// What the cells gained or lost without the ledger, until <see cref="AtmosLedgerSite.BookOutstanding"/> books it
    /// (2026-12_matter-model.md Decision 99): gas the share job vents to space, and the air a wall or floor change empties out
    /// of a cell or fills it with. The cells' total counts it as still theirs, so the ledger's census holds at any moment.
    /// </summary>
    public sealed class AtmosLosses : IDisposable
    {
        private const int Slots = AtmosConstants.MaxGasTypes;

        private readonly double[] _built = new double[Slots + 1];

        private NativeArray<double> _vented = new(Slots + 1, Allocator.Persistent);

        /// <summary>Moles by gas slot, then joules, gone to space; the share job adds to it.</summary>
        public NativeArray<double> Vented => _vented;

        public double Unbooked(int gas) => _vented[gas] + _built[gas];

        /// <summary>
        /// Counts what a cell holds as lost to the build (<paramref name="sign"/> 1) or gained from it (−1): call it before and
        /// after a change.
        /// </summary>
        public void CellChanges(NativeArray<float> moles, NativeArray<float> specificHeats, int cell, float kelvin, int sign)
        {
            for (int gas = 0; gas < Slots; gas++)
            {
                double held = sign * (double)moles[cell * Slots + gas];
                _built[gas] += held;
                _built[Slots] += held * specificHeats[gas] * kelvin;
            }
        }

        /// <summary>Takes what is outstanding for one account: moles of <paramref name="gas"/>, or joules past the last slot.</summary>
        public double TakeVented(int gas)
        {
            double amount = _vented[gas];
            _vented[gas] = 0d;
            return amount;
        }

        /// <inheritdoc cref="TakeVented"/>
        public double TakeBuilt(int gas)
        {
            double amount = _built[gas];
            _built[gas] = 0d;
            return amount;
        }

        public void Dispose()
        {
            if (_vented.IsCreated)
                _vented.Dispose();
        }
    }
}
