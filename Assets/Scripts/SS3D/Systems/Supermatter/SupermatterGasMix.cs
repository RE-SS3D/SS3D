using SS3D.Systems.Atmospherics;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The gas the crystal took in this step and what it adds up to, /tg/'s <c>calculate_gases</c>: each
    /// coefficient is the mole-weighted sum of <see cref="SupermatterGasTable"/>. Heat power generation and
    /// power-loss inhibition are clamped to [0, 1]; the others aren't.
    /// </summary>
    public sealed class SupermatterGasMix
    {
        private readonly float[] _moles = new float[AtmosConstants.MaxGasTypes];

        public int GasCount { get; private set; }

        public float TotalMoles { get; private set; }

        public float Temperature { get; private set; }

        public float HeatModifier { get; private set; }

        public float PowerTransmission { get; private set; }

        public float HeatResistance { get; private set; }

        public float HeatPowerGeneration { get; private set; }

        public float PowerlossInhibition { get; private set; }

        /// <summary>Moles of gas <paramref name="gasId"/> taken in this step.</summary>
        public float MolesOf(int gasId) => gasId >= 0 && gasId < GasCount ? _moles[gasId] : 0f;

        public void Read(float[] moles, int gasCount, float temperature)
        {
            GasCount = Mathf.Min(gasCount, Mathf.Min(moles.Length, _moles.Length));
            Temperature = temperature;
            TotalMoles = 0f;
            HeatModifier = PowerTransmission = HeatResistance = HeatPowerGeneration = PowerlossInhibition = 0f;

            for (int id = 0; id < GasCount; id++)
            {
                _moles[id] = Mathf.Max(0f, moles[id]);
                TotalMoles += _moles[id];
            }

            if (TotalMoles < SupermatterConstants.MinimumMoleCount)
                return;

            for (int id = 0; id < GasCount; id++)
            {
                if (_moles[id] < SupermatterConstants.MinimumMoleCount || !SupermatterGasTable.TryGet(id, out SupermatterGasEffect effect))
                    continue;

                float share = _moles[id] / TotalMoles;
                HeatModifier += share * effect.HeatModifier;
                PowerTransmission += share * effect.PowerTransmission;
                HeatResistance += share * effect.HeatResistance;
                HeatPowerGeneration += share * effect.HeatPowerGeneration;
                PowerlossInhibition += share * effect.PowerlossInhibition;
            }

            HeatPowerGeneration = Mathf.Clamp01(HeatPowerGeneration);
            PowerlossInhibition = Mathf.Clamp01(PowerlossInhibition);
        }
    }
}
