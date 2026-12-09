using SS3D.Systems.Atmospherics.Pipes;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>A canister's gas: moles per simulated gas, one temperature, a fixed volume (2.5 is one tile).</summary>
    public sealed class CanisterContents
    {
        public readonly float[] Moles = new float[AtmosConstants.DefaultGasCount];

        public CanisterContents(float volume, float temperature = AtmosConstants.StandardTemperature)
        {
            Volume = volume;
            Temperature = temperature;
        }

        public float Volume { get; }

        public float Temperature { get; set; }

        public float TotalMoles => AtmosPipeThermo.GetTotalMoles(Moles, Moles.Length);

        public float PressureKpa => AtmosPipeThermo.GetPressure(Moles, Temperature, Volume, Moles.Length);

        /// <summary>Fills to <paramref name="pressureKpa"/> in the given shares (normalised), replacing what was there.</summary>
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
        /// Takes up to <paramref name="moles"/> evenly across the gases into <paramref name="removed"/> (one entry per
        /// gas). Returns how many it took.
        /// </summary>
        public float Remove(float moles, float[] removed)
        {
            float total = TotalMoles;
            float taken = Mathf.Min(Mathf.Max(0f, moles), total);
            float share = total > 0f ? taken / total : 0f;
            for (int i = 0; i < Moles.Length; i++)
            {
                removed[i] = Moles[i] * share;
                Moles[i] -= removed[i];
            }

            return taken;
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
    }
}
