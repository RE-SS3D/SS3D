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

        private MatterLedger _ledger;

        /// <summary>The cells it vents into, for the gas slots and specific heats the ledger moves its gas by.</summary>
        public AtmosLedgerSite Cells { get; set; }

        public int LedgerSlot { get; set; } = -1;

        /// <summary>Fastened to a connector port: its gas and heat belong to the line (<see cref="AtmosConnectorPort"/>).</summary>
        public bool Pooled { get; set; }

        public float TotalMoles => AtmosPipeThermo.GetTotalMoles(Moles, Moles.Length);

        public float PressureKpa => AtmosPipeThermo.GetPressure(Moles, Temperature, Volume, Moles.Length);

        /// <summary>
        /// Its site on the cells' ledger, joining it first (and leaving the one before when the ledger changed); false while
        /// there is none. Every move of its gas starts here.
        /// </summary>
        public bool TryJoin(AtmosLedgerSite cells, out MatterSite site)
        {
            site = default;
            MatterLedger ledger = cells?.Ledger;
            if (ledger == null)
                return false;

            if (!ReferenceEquals(ledger, _ledger))
            {
                Leave();
                _ledger = ledger;
            }

            Cells = cells;
            site = MatterSite.Canister(ledger.Holders(MatterSiteKind.Canister).Register(this));
            return true;
        }

        /// <summary>Takes it off its ledger: the canister is going away.</summary>
        public void Leave()
        {
            _ledger?.Holders(MatterSiteKind.Canister).Unregister(this);
            _ledger = null;
        }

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

        /// <summary>
        /// Brings the gas to <paramref name="kelvin"/> at once by heat to or from an External account, through the ledger;
        /// false while it holds none to heat.
        /// </summary>
        public bool SetKelvinNow(AtmosLedgerSite cells, float kelvin, MatterAccount account)
        {
            if (!TryJoin(cells, out MatterSite site) || !TryGetHeat(out float now, out float capacity))
                return false;

            MatterSite external = MatterSite.External(account);
            float joules = (kelvin - now) * capacity;
            if (joules > 0f)
                _ledger.HeatNow(external, site, joules);
            else if (joules < 0f)
                _ledger.HeatNow(site, external, -joules);

            return true;
        }

        /// <summary>
        /// Adds or takes gas at its own temperature and mix until it stands at <paramref name="kpa"/>, to or from an External
        /// account through the ledger; false while it holds none to scale.
        /// </summary>
        public bool SetPressureNow(AtmosLedgerSite cells, float kpa, MatterAccount account)
        {
            float now = PressureKpa;
            if (now <= 0f || !TryJoin(cells, out MatterSite site))
                return false;

            MatterSite external = MatterSite.External(account);
            float kelvin = Temperature;
            float change = (Mathf.Max(0f, kpa) / now) - 1f;
            for (int gas = 0; gas < Moles.Length; gas++)
            {
                ushort reagent = cells.ReagentOf(gas);
                float moles = Moles[gas] * change;
                if (reagent == ReagentRegistry.None || moles == 0f)
                    continue;

                if (moles > 0f)
                    _ledger.TransferNow(external, site, reagent, moles, kelvin);
                else
                    _ledger.TransferNow(site, external, reagent, -moles);
            }

            return true;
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
