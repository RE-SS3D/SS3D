using SS3D.Attributes;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// A canister's gas: moles per simulated gas, one temperature, a fixed volume (2.5 is one tile). A ledger holder
    /// (2026-12_matter-model.md, Decision 73): gas leaves it only through the exchange ledger, by atmos's specific heats
    /// (<see cref="Cells"/>, set when it registers).
    /// </summary>
    [MatterReservoir]
    public sealed class CanisterContents : IMatterHolder
    {
        [SingleWriter()]
        public readonly float[] Moles = new float[AtmosConstants.DefaultGasCount];

        public CanisterContents(float volume, float temperature = AtmosConstants.StandardTemperature)
        {
            Volume = volume;
            Temperature = temperature;
        }

        public float Volume { get; }

        [SingleWriter()]
        public float Temperature { get; set; }

        /// <summary>The cells it vents into, for the gas slots and specific heats the ledger moves its gas by.</summary>
        public AtmosLedgerSite Cells { get; set; }

        public int LedgerSlot { get; set; } = -1;

        public float TotalMoles => AtmosPipeThermo.GetTotalMoles(Moles, Moles.Length);

        public float PressureKpa => AtmosPipeThermo.GetPressure(Moles, Temperature, Volume, Moles.Length);

        /// <summary>Fills to <paramref name="pressureKpa"/> in the given shares (normalised), replacing what was there.</summary>
        [SingleWriter("SS3D.Systems.Atmospherics.Canisters.GasCanister")]
        public void Fill(float pressureKpa, float[] shares)
        {
            float total = 0f;
            for (int i = 0; i < Moles.Length && i < shares.Length; i++)
                total += Mathf.Max(0f, shares[i]);

            float moles = AtmosPipeThermo.GetMolesForPressure(pressureKpa, Temperature, Volume);
            for (int i = 0; i < Moles.Length; i++)
                Moles[i] = total > 0f && i < shares.Length ? moles * Mathf.Max(0f, shares[i]) / total : 0f;
        }

        /// <summary>The gas with the most moles, or -1 when empty.</summary>
        public int DominantGas()
        {
            int best = -1;
            float most = 0f;
            for (int i = 0; i < Moles.Length; i++)
            {
                if (Moles[i] > most)
                {
                    most = Moles[i];
                    best = i;
                }
            }

            return best;
        }

        public float Available(ushort reagent) => TryGas(reagent, out int gas) ? Moles[gas] : 0f;

        public bool Accepts(ushort reagent) => TryGas(reagent, out _);

        public float Take(ushort reagent, float moles) =>
            TryGas(reagent, out int gas) ? GasSlotMixHeat.Take(Moles, Temperature, gas, moles, Cells) : 0f;

        public void Put(ushort reagent, float moles, float joules)
        {
            if (moles > 0f && TryGas(reagent, out int gas))
                Temperature = GasSlotMixHeat.Put(Moles, Temperature, gas, moles, joules, Cells);
        }

        public float HeatOf(ushort reagent, float moles, float kelvin) =>
            TryGas(reagent, out int gas) ? moles * Cells.SpecificHeat(gas) * kelvin : 0f;

        public bool TryGetHeat(out float kelvin, out float capacity)
        {
            kelvin = Temperature;
            capacity = Cells != null ? GasSlotMixHeat.Capacity(Moles, Cells) : 0f;
            return capacity > 0f;
        }

        public void AddHeat(float joules)
        {
            if (TryGetHeat(out float kelvin, out float capacity))
                Temperature = kelvin + joules / capacity;
        }

        private bool TryGas(ushort reagent, out int gas)
        {
            gas = Cells != null ? Cells.GasOf(reagent) : -1;
            return gas >= 0 && gas < Moles.Length;
        }
    }
}
