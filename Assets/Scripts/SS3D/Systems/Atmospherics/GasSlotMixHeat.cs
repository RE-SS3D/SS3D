using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// The ledger's arithmetic for a mix held as moles per gas slot at one temperature (a pipe network, a canister): gas leaves
    /// at the mix's temperature and arrives blended by heat capacity, with atmos's specific heats (<see cref="AtmosLedgerSite"/>).
    /// </summary>
    public static class GasSlotMixHeat
    {
        public static float Capacity(float[] moles, AtmosLedgerSite cells)
        {
            float capacity = 0f;
            for (int gas = 0; gas < moles.Length; gas++)
            {
                capacity += moles[gas] * cells.SpecificHeat(gas);
            }

            return capacity;
        }

        /// <summary>Removes up to <paramref name="requested"/> of gas slot <paramref name="gas"/>; returns the joules it carried.</summary>
        public static float Take(float[] moles, float kelvin, int gas, float requested, AtmosLedgerSite cells)
        {
            float removed = Mathf.Min(Mathf.Max(0f, requested), moles[gas]);
            moles[gas] -= removed;
            return removed * cells.SpecificHeat(gas) * kelvin;
        }

        /// <summary>Adds <paramref name="added"/> of gas slot <paramref name="gas"/> carrying <paramref name="joules"/>; returns the blended temperature.</summary>
        public static float Put(float[] moles, float kelvin, int gas, float added, float joules, AtmosLedgerSite cells)
        {
            float capacity = Capacity(moles, cells);
            float total = capacity + added * cells.SpecificHeat(gas);
            moles[gas] += added;
            return total > 0f ? (capacity * kelvin + joules) / total : kelvin;
        }
    }
}
