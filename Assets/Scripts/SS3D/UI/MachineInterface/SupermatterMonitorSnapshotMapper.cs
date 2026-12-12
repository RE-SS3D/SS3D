using System.Globalization;
using SS3D.Systems.Supermatter;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The monitor's rows, tones and wording, as the UI bible's approved card draws them (`#gameplay/reactor`).
    /// Bar ranges and tones are /tg/'s (<c>Supermatter.tsx</c>); arc power stays neutral (plan decision 64).
    /// </summary>
    public static class SupermatterMonitorSnapshotMapper
    {
        public const string IntegrityKey = "integrity";
        public const string EnergyKey = "energy";
        public const string ArcKey = "arc";
        public const string MolesKey = "moles";
        public const string TemperatureKey = "temperature";
        public const string WasteKey = "waste";

        /// <summary>Full bars: /tg/'s monitor scales.</summary>
        private const float EnergyFullMeV = 5000f;
        private const float ArcFullWatts = 1e7f;
        private const float MolesFull = 2000f;
        private const float WasteFull = 20f;

        /// <summary>The temperature bar is log-scaled to 10 000 K.</summary>
        private const float TemperatureDecades = 4f;

        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public static SupermatterMonitorViewModel ToViewModel(SupermatterMonitorSnapshot snapshot)
        {
            var model = new SupermatterMonitorViewModel
            {
                ModelLabel = string.IsNullOrEmpty(snapshot.ModelLabel) ? "SM-1 · supermatter monitor" : snapshot.ModelLabel,
                Subtitle = string.IsNullOrEmpty(snapshot.Subtitle) ? SupermatterMonitorViewModel.DefaultDeviceKind : snapshot.Subtitle,
                Powered = snapshot.Powered,
                HasCrystal = snapshot.HasCrystal,
            };

            ApplyStatus(model, snapshot);
            if (!snapshot.Powered || !snapshot.HasCrystal)
            {
                return model;
            }

            MapMetrics(model, snapshot);
            MapGases(model, snapshot);
            return model;
        }

        private static void ApplyStatus(SupermatterMonitorViewModel model, in SupermatterMonitorSnapshot snapshot)
        {
            if (!snapshot.Powered)
            {
                Set(model, StatusTone.Danger, "No power", string.Empty, "OFF");
                return;
            }

            if (!snapshot.HasCrystal)
            {
                Set(model, StatusTone.Neutral, "No crystal", "None in range", "NONE");
                return;
            }

            string integrity = $"Integrity {snapshot.IntegrityPercent.ToString("F0", Invariant)} %";
            switch ((SupermatterStatus)snapshot.Status)
            {
                case SupermatterStatus.Inactive:
                    Set(model, StatusTone.Neutral, "Inactive", "No energy", "IDLE");
                    break;
                case SupermatterStatus.Notify:
                    Set(model, StatusTone.Warning, "Near limit", "Gas above 80 %", "HOT");
                    break;
                case SupermatterStatus.Warning:
                    Set(model, StatusTone.Warning, "Warning", "Integrity falling", "WARN");
                    break;
                case SupermatterStatus.Danger:
                    Set(model, StatusTone.Danger, "Danger", integrity, "DANGER");
                    break;
                case SupermatterStatus.Emergency:
                    Set(model, StatusTone.Danger, "Emergency", integrity, "EMERG");
                    break;
                case SupermatterStatus.Delaminating:
                    int seconds = Mathf.CeilToInt(Mathf.Max(0f, snapshot.CountdownSeconds));
                    Set(model, StatusTone.Danger, "Delaminating", $"{seconds} s", "DELAM");
                    model.CountdownVisible = snapshot.CountdownSeconds >= 0f;
                    model.CountdownTitle = $"Delamination in {seconds} s";
                    model.CountdownWords = "Stops if integrity climbs back above 0 %";
                    model.CountdownPercent = Mathf.Clamp01(snapshot.CountdownSeconds / SupermatterCountdown.DurationSeconds) * 100f;
                    break;
                default:
                    Set(model, StatusTone.Success, "Normal", string.Empty, "NOMINAL");
                    break;
            }
        }

        private static void Set(SupermatterMonitorViewModel model, StatusTone tone, string text, string detail, string badge)
        {
            model.StatusBadge = badge;
            model.StatusTone = tone;
            model.StatusText = text;
            model.StatusDetail = detail;
        }

        private static void MapMetrics(SupermatterMonitorViewModel model, in SupermatterMonitorSnapshot snapshot)
        {
            float integrity = snapshot.IntegrityPercent;
            SupermatterMetricView row = Add(model, IntegrityKey, "Integrity", $"{integrity.ToString("F1", Invariant)} %", integrity,
                integrity >= 90f ? StatusTone.Success : integrity >= 50f ? StatusTone.Warning : StatusTone.Danger);
            AddFactors(row, snapshot.IntegrityFactors, v => Signed(v, "F2") + " %/s", v => v < 0f ? StatusTone.Danger : StatusTone.Success, 0.005f);

            float energy = snapshot.InternalEnergy;
            row = Add(model, EnergyKey, "Internal energy", $"{Grouped(energy)} MeV", energy / EnergyFullMeV * 100f,
                Band(energy, 5000f, 7000f));
            AddFactors(row, snapshot.EnergyFactors, v => Signed(v, "F1") + " MeV/s", v => v < 0f ? StatusTone.Warning : StatusTone.Success, 0.05f);

            row = Add(model, ArcKey, "Arc power", Watts(snapshot.ArcPowerWatts), snapshot.ArcPowerWatts / ArcFullWatts * 100f, StatusTone.Info);
            for (int i = 0; snapshot.ArcFactors != null && i < snapshot.ArcFactors.Length; i++)
            {
                SupermatterMonitorFactor factor = snapshot.ArcFactors[i];
                if (Mathf.Abs(factor.Value) < 0.5f)
                {
                    continue;
                }

                bool bonus = factor.Name == SupermatterMonitorSnapshotBuilder.HighEnergyBonusFactor;
                row.Factors.Add(new SupermatterFactorView
                {
                    Name = SentenceCase(factor.Name),
                    ValueText = (i == 0 ? string.Empty : factor.Value < 0f ? "−" : "+") + Watts(Mathf.Abs(factor.Value)),
                    Tone = bonus ? StatusTone.Warning : StatusTone.Neutral,
                });
            }

            float moles = snapshot.Moles;
            Add(model, MolesKey, "Absorbed moles", $"{Grouped(moles)} mol", moles / MolesFull * 100f, Band(moles, 900f, 1800f));

            float temperature = snapshot.TemperatureKelvin;
            float limit = snapshot.TemperatureLimitKelvin;
            row = Add(model, TemperatureKey, "Temperature", $"{Grouped(temperature)} K", LogPercent(temperature),
                temperature > limit ? StatusTone.Danger : temperature > 0.8f * limit ? StatusTone.Warning : StatusTone.Success);
            row.Sub = $"limit {Grouped(limit)} K";
            row.LimitPercent = LogPercent(limit);
            AddFactors(row, snapshot.LimitFactors, v => $"{Grouped(v)} K", _ => StatusTone.Neutral, 0.5f);

            float waste = snapshot.WasteMultiplier;
            row = Add(model, WasteKey, "Waste multiplier", $"× {waste.ToString("F2", Invariant)}", waste / WasteFull * 100f, Band(waste, 0.8f, 2f));
            float sum = 0f;
            for (int i = 0; snapshot.WasteFactors != null && i < snapshot.WasteFactors.Length; i++)
            {
                SupermatterMonitorFactor factor = snapshot.WasteFactors[i];
                sum += factor.Value;
                if (Mathf.Abs(factor.Value) < 0.005f)
                {
                    continue;
                }

                row.Factors.Add(new SupermatterFactorView
                {
                    Name = SentenceCase(factor.Name),
                    ValueText = i == 0 ? factor.Value.ToString("F2", Invariant) : Signed(factor.Value, "F2"),
                    Tone = i == 0 ? StatusTone.Neutral : factor.Value < 0f ? StatusTone.Success : StatusTone.Danger,
                });
            }

            if (waste > sum + 0.005f)
            {
                row.Factors.Add(new SupermatterFactorView
                {
                    Name = "Floor",
                    ValueText = SupermatterConstants.WasteMultiplierFloor.ToString("F2", Invariant),
                });
            }
        }

        private static SupermatterMetricView Add(SupermatterMonitorViewModel model, string key, string name, string value, float barPercent, StatusTone tone)
        {
            var row = new SupermatterMetricView
            {
                Key = key,
                Name = name,
                ValueText = value,
                BarPercent = Mathf.Clamp(barPercent, 0f, 100f),
                Tone = tone,
            };
            model.Metrics.Add(row);
            return row;
        }

        private static void AddFactors(
            SupermatterMetricView row,
            SupermatterMonitorFactor[] factors,
            System.Func<float, string> format,
            System.Func<float, StatusTone> tone,
            float hideBelow)
        {
            for (int i = 0; factors != null && i < factors.Length; i++)
            {
                float value = factors[i].Value;
                if (Mathf.Abs(value) < hideBelow)
                {
                    continue;
                }

                row.Factors.Add(new SupermatterFactorView { Name = SentenceCase(factors[i].Name), ValueText = format(value), Tone = tone(value) });
            }
        }

        private static void MapGases(SupermatterMonitorViewModel model, in SupermatterMonitorSnapshot snapshot)
        {
            GasMixDescriber.Describe(snapshot.Gases, snapshot.Fractions, model.Segments);
            for (int i = 0; snapshot.Gases != null && i < snapshot.Gases.Length; i++)
            {
                float fraction = snapshot.Fractions != null && i < snapshot.Fractions.Length ? snapshot.Fractions[i] : 0f;
                if (fraction <= 0f)
                {
                    continue;
                }

                GasPanelRow gas = snapshot.Gases[i];
                var view = new SupermatterGasView
                {
                    Symbol = gas.Symbol,
                    Name = gas.Name,
                    Color = gas.Color,
                    Percent = fraction * 100f,
                    PercentText = $"{(fraction * 100f).ToString("F0", Invariant)} %",
                };
                DescribeGas(view, gas.Id);
                model.Gases.Add(view);
            }

            model.Gases.Sort((a, b) => b.Percent.CompareTo(a.Percent));
            model.GasSummary = snapshot.Moles > 0f
                ? $"{Grouped(snapshot.Moles)} mol at {Grouped(snapshot.TemperatureKelvin)} K"
                : "No gas absorbed";
        }

        /// <summary>What a gas does at 100 %, from <see cref="SupermatterGasTable"/>.</summary>
        public static void DescribeGas(SupermatterGasView view, int gasId)
        {
            if (!SupermatterGasTable.TryGet(gasId, out SupermatterGasEffect effect))
            {
                view.Words = "No effect on the crystal.";
                return;
            }

            view.Words = effect.HeatModifier < 0f ? "Cools the waste and damps the crystal."
                : effect.HeatModifier > 2f ? "Much hotter waste, more arc power."
                : effect.PowerlossInhibition > 0f ? "Holds energy in."
                : "A little more arc power.";

            AddEffect(view, "Waste", effect.HeatModifier, effect.HeatModifier < 0f ? StatusTone.Success : effect.HeatModifier > 2f ? StatusTone.Danger : StatusTone.Warning);
            AddEffect(view, "Arc power", effect.PowerTransmission, StatusTone.Neutral);
            AddEffect(view, "Heat resistance", effect.HeatResistance, StatusTone.Neutral);
            AddEffect(view, "Heat to energy", effect.HeatPowerGeneration, StatusTone.Neutral);
            AddEffect(view, "Decay negation", effect.PowerlossInhibition, StatusTone.Neutral);
        }

        private static void AddEffect(SupermatterGasView view, string name, float value, StatusTone tone)
        {
            if (value == 0f)
            {
                return;
            }

            view.Effects.Add(new SupermatterFactorView { Name = name, ValueText = Signed(value * 100f, "F0") + " %", Tone = tone });
        }

        private static StatusTone Band(float value, float warn, float danger) =>
            value < warn ? StatusTone.Success : value < danger ? StatusTone.Warning : StatusTone.Danger;

        private static float LogPercent(float kelvin) => Mathf.Log10(Mathf.Max(kelvin, 1f)) / TemperatureDecades * 100f;

        /// <summary>A sign always, and a real minus.</summary>
        public static string Signed(float value, string format) =>
            (value < 0f ? "−" : "+") + Group(Mathf.Abs(value).ToString(format, Invariant));

        /// <summary>A whole number with thin spaces between thousands, as the bible draws them.</summary>
        public static string Grouped(float value) => Group(Mathf.RoundToInt(value).ToString(Invariant));

        /// <summary>/tg/'s <c>siunit</c> for watts, two decimals: "1.44 MW", "0 W".</summary>
        public static string Watts(float watts)
        {
            if (watts < 1f)
            {
                return "0 W";
            }

            string[] prefixes = { " W", " kW", " MW", " GW", " TW" };
            int index = 0;
            while (watts >= 1000f && index < prefixes.Length - 1)
            {
                watts /= 1000f;
                index++;
            }

            // Three significant figures: 1.44 MW, 13.2 MW, 780 kW.
            string format = index == 0 || watts >= 100f ? "0" : watts >= 10f ? "0.#" : "0.##";
            return watts.ToString(format, Invariant) + prefixes[index];
        }

        public static string SentenceCase(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return string.Empty;
            }

            return char.ToUpperInvariant(name[0]) + name.Substring(1).ToLowerInvariant();
        }

        private static string Group(string number)
        {
            int dot = number.IndexOf('.');
            int end = dot < 0 ? number.Length : dot;
            if (end <= 3)
            {
                return number;
            }

            var text = new System.Text.StringBuilder(number.Length + 4);
            for (int i = 0; i < end; i++)
            {
                if (i > 0 && (end - i) % 3 == 0)
                {
                    text.Append(' ');
                }

                text.Append(number[i]);
            }

            return text.Append(number, end, number.Length - end).ToString();
        }
    }
}
