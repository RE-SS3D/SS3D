using System.Text;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// A crystal's state as text, every headline number with its factors and the absorbed gas, for the
    /// <c>smstatus</c> console command until the monitor exists.
    /// </summary>
    public static class SupermatterReport
    {
        private static readonly string[] GasNames = { "O2", "N2", "CO2", "Plasma" };

        public static string Describe(SupermatterModel model)
        {
            var text = new StringBuilder();
            text.AppendLine($"Status {model.Status}, integrity {model.IntegrityPercent:F1}%");
            AppendNumber(text, "Internal energy", model.InternalEnergy, "MeV", model.InternalEnergyFactors);
            AppendNumber(text, "Zap transmission", model.ZapTransmissionRate, "W/MeV", model.ZapFactors);
            AppendNumber(text, "Temperature limit", model.TemperatureLimit, "K", model.TemperatureLimitFactors);
            AppendNumber(text, "Damage per step", model.DamageFactors.Sum(), string.Empty, model.DamageFactors);
            AppendNumber(text, "Waste multiplier", model.WasteMultiplier, "x", model.WasteMultiplierFactors);

            SupermatterGasMix gas = model.Gas;
            text.Append($"Absorbed {gas.TotalMoles:F1} mol at {gas.Temperature:F0} K:");
            for (int id = 0; id < gas.GasCount; id++)
            {
                float moles = gas.MolesOf(id);
                if (moles > 0f)
                    text.Append($" {(id < GasNames.Length ? GasNames[id] : $"gas {id}")} {100f * moles / gas.TotalMoles:F0}%");
            }

            if (model.Spaced)
                text.Append(" (open to space)");

            return text.ToString();
        }

        private static void AppendNumber(StringBuilder text, string name, float value, string unit, SupermatterFactorList factors)
        {
            text.Append($"{name}: {value:0.###} {unit}");
            string separator = " (";
            for (int i = 0; i < factors.Count; i++)
            {
                if (factors.ValueAt(i) == 0f)
                    continue;

                text.Append($"{separator}{factors.NameAt(i)} {factors.ValueAt(i):+0.###;-0.###}");
                separator = ", ";
            }

            text.AppendLine(separator == ", " ? ")" : string.Empty);
        }
    }
}
