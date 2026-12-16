using SS3D.Systems.Supermatter;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Turns a crystal's <see cref="SupermatterModel"/> into the monitor's snapshot (/tg/ <c>sm_ui_data</c>).
    /// Pure: the controller adds identity and power. Rates are per second, two steps (plan decision 66).
    /// </summary>
    public static class SupermatterMonitorSnapshotBuilder
    {
        public const string HighEnergyBonusFactor = "High Energy Bonus";

        private const float StepsPerSecond = 1f / SupermatterConstants.StepSeconds;

        public static void Fill(ref SupermatterMonitorSnapshot snapshot, SupermatterModel model, float countdownSeconds, GasPanelRow[] gases)
        {
            snapshot.HasCrystal = model != null;
            snapshot.CountdownSeconds = -1f;
            snapshot.Gases = gases ?? System.Array.Empty<GasPanelRow>();
            snapshot.Fractions = new float[snapshot.Gases.Length];
            if (model == null)
            {
                snapshot.IntegrityFactors = snapshot.EnergyFactors = snapshot.ArcFactors =
                    snapshot.LimitFactors = snapshot.WasteFactors = System.Array.Empty<SupermatterMonitorFactor>();
                return;
            }

            snapshot.Status = (byte)model.Status;
            snapshot.IntegrityPercent = model.IntegrityPercent;
            snapshot.InternalEnergy = model.InternalEnergy;
            snapshot.Moles = model.Gas.TotalMoles;
            snapshot.TemperatureKelvin = model.Gas.Temperature;
            snapshot.TemperatureLimitKelvin = model.TemperatureLimit;
            snapshot.WasteMultiplier = model.WasteMultiplier;
            if (model.CountingDown)
            {
                snapshot.CountdownSeconds = Mathf.Max(0f, countdownSeconds);
            }

            // Damage is integrity lost: /tg/ shows it negated.
            snapshot.IntegrityFactors = Copy(model.DamageFactors, -StepsPerSecond);
            snapshot.EnergyFactors = Copy(model.InternalEnergyFactors, StepsPerSecond);
            snapshot.LimitFactors = Copy(model.TemperatureLimitFactors, 1f);
            snapshot.WasteFactors = Copy(model.WasteMultiplierFactors, 1f);

            float energy = model.InternalEnergy;
            float bonus = HighEnergyBonus(energy, model.ZapTransmissionRate * energy);
            SupermatterMonitorFactor[] arc = Copy(model.ZapFactors, energy, bonus > 0f ? 1 : 0);
            if (bonus > 0f)
            {
                arc[arc.Length - 1] = new SupermatterMonitorFactor { Name = HighEnergyBonusFactor, Value = bonus };
            }

            snapshot.ArcFactors = arc;
            snapshot.ArcPowerWatts = model.ZapTransmissionRate * energy + bonus;

            float total = model.Gas.TotalMoles;
            for (int i = 0; i < snapshot.Gases.Length && total > 0f; i++)
            {
                snapshot.Fractions[i] = model.Gas.MolesOf(snapshot.Gases[i].Id) / total;
            }
        }

        /// <summary>
        /// /tg/'s monitor-only bonus above 5000 MeV (<c>sm_ui_data</c>): the extra high-energy arcs, and the
        /// doubling of every arc at 7 and 9 GeV, counted into arc power (W). 0 at or below the threshold.
        /// </summary>
        public static float HighEnergyBonus(float internalEnergy, float zapTransmission)
        {
            if (internalEnergy <= SupermatterConstants.HighPowerThreshold)
            {
                return 0f;
            }

            float multiplier = Mathf.Pow(2f, Mathf.Clamp(ByondRound((internalEnergy - SupermatterConstants.HighPowerThreshold) / 2000f), 0f, 2f));
            float extraArcs = Mathf.Clamp(internalEnergy * 3200f, 6.4e6f, 3.2e7f)
                * Mathf.Clamp(ByondRound((internalEnergy - 1000f) / 2000f), 1f, 4f);
            return (zapTransmission + extraArcs) * multiplier - zapTransmission;
        }

        private static SupermatterMonitorFactor[] Copy(SupermatterFactorList list, float scale, int extra = 0)
        {
            var factors = new SupermatterMonitorFactor[list.Count + extra];
            for (int i = 0; i < list.Count; i++)
            {
                factors[i] = new SupermatterMonitorFactor { Name = list.NameAt(i), Value = list.ValueAt(i) * scale };
            }

            return factors;
        }

        // BYOND's round() rounds halves up, not to even.
        private static float ByondRound(float value) => Mathf.Floor(value + 0.5f);
    }
}
