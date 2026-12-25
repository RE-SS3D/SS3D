using System.Collections.Generic;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The gas analyzer's words. Air is judged by the limits air alarms and firelocks use (<see cref="AirHazard"/>), so the
    /// two never disagree; a container's gas is only named, since nobody stands in it.
    /// </summary>
    public static class GasAnalyzerInterfaceSnapshotMapper
    {
        private const float KelvinOffset = 273.15f;

        /// <summary>Below this there is nothing worth calling gas (kPa).</summary>
        private const float VacuumKpa = 1f;

        /// <summary>A gas with at least this share is the only one worth naming.</summary>
        private const float PureShare = 0.98f;

        private static readonly (AirAlarmState Flag, string Words)[] Hazards =
        {
            (AirAlarmState.HighPlasma, "plasma"),
            (AirAlarmState.LowOxygen, "low oxygen"),
            (AirAlarmState.HighCarbonDioxide, "carbon dioxide"),
            (AirAlarmState.LowPressure, "low pressure"),
            (AirAlarmState.HighPressure, "high pressure"),
            (AirAlarmState.HighTemperature, "too hot"),
            (AirAlarmState.LowTemperature, "too cold"),
        };

        public static GasAnalyzerInterfaceViewModel ToViewModel(GasAnalyzerInterfaceSnapshot snapshot)
        {
            float pressure = snapshot.Reading.PressureKpa;
            bool empty = snapshot.Moles <= 0f || pressure < VacuumKpa;
            string amount = snapshot.Moles >= 100f ? $"{snapshot.Moles:F0} mol" : $"{snapshot.Moles:F2} mol";
            var model = new GasAnalyzerInterfaceViewModel
            {
                Subtitle = snapshot.Subject,
                Live = snapshot.Live,
                PressureText = FormatPressure(pressure),
                TemperatureText = snapshot.Moles > 0f
                    ? $"{snapshot.TemperatureKelvin - KelvinOffset:F1} °C · {snapshot.TemperatureKelvin:F0} K"
                    : "No gas to measure",
                AmountText = snapshot.VolumeLitres > 0f ? $"{amount} in {snapshot.VolumeLitres:F0} L" : amount,
            };

            GasMixDescriber.Describe(snapshot.Gases, snapshot.Reading.Fractions, model.Segments);
            MapGases(model, snapshot);
            if (snapshot.Kind == GasAnalyzerSubjectKind.Air)
                JudgeAir(model, snapshot, empty);
            else if (empty)
                Chip(model, "EMPTY", "Empty", "Nothing in it to speak of", StatusTone.Neutral);
            else
                NameGas(model);

            return model;
        }

        private static void JudgeAir(GasAnalyzerInterfaceViewModel model, in GasAnalyzerInterfaceSnapshot snapshot, bool empty)
        {
            if (empty)
            {
                Chip(model, "VACUUM", "No air", "Suit and internals only", StatusTone.Danger);
                return;
            }

            AirAlarmState state = AirHazard.Evaluate(new AtmosAreaSample(
                1,
                snapshot.Reading.PressureKpa,
                Share(snapshot, AtmosConstants.Oxygen),
                Share(snapshot, AtmosConstants.Nitrogen),
                Share(snapshot, AtmosConstants.CarbonDioxide),
                Share(snapshot, AtmosConstants.Plasma),
                snapshot.TemperatureKelvin));
            if (state == AirAlarmState.None)
            {
                Chip(model, "SAFE", "Breathable", "Within station limits", StatusTone.Success);
                return;
            }

            var words = new List<string>();
            foreach ((AirAlarmState flag, string word) in Hazards)
            {
                if ((state & flag) != 0)
                    words.Add(word);
            }

            string found = string.Join(", ", words);
            Chip(model, "UNSAFE", "Unsafe air", char.ToUpperInvariant(found[0]) + found[1..], StatusTone.Danger);
        }

        private static void NameGas(GasAnalyzerInterfaceViewModel model)
        {
            GasCompositionRowView most = model.Gases[0];
            GasCompositionRowView toxic = model.Gases.Find(gas => gas.Hazard);
            string headline = most.Percent >= PureShare * 100f ? most.Name : "Mixed gas";
            string subline = toxic != null ? $"Toxic: holds {toxic.Name.ToLowerInvariant()}"
                : most.Percent >= PureShare * 100f ? "Nothing else in it"
                : $"Mostly {most.Name.ToLowerInvariant()}";
            Chip(model, toxic != null ? "TOXIC" : "GAS", headline, subline, toxic != null ? StatusTone.Warning : StatusTone.Success);
        }

        private static void MapGases(GasAnalyzerInterfaceViewModel model, in GasAnalyzerInterfaceSnapshot snapshot)
        {
            for (int i = 0; snapshot.Gases != null && i < snapshot.Gases.Length; i++)
            {
                float share = ShareAt(snapshot, i);
                if (share <= 0f)
                    continue;

                GasPanelRow gas = snapshot.Gases[i];
                model.Gases.Add(new GasCompositionRowView
                {
                    Symbol = gas.Symbol,
                    Name = gas.Name,
                    Color = gas.Color,
                    Percent = share * 100f,
                    PercentText = $"{share * 100f:F1}%",
                    PressureText = $"{FormatPressure(snapshot.Reading.PressureKpa * share)} kPa",
                    Present = true,
                    Hazard = gas.Toxic && share * 100f > MeterInterfaceSnapshotMapper.ContaminatedPercent,
                });
            }

            model.Gases.Sort((a, b) => b.Percent.CompareTo(a.Percent));
        }

        private static float Share(in GasAnalyzerInterfaceSnapshot snapshot, GasId gas)
        {
            for (int i = 0; snapshot.Gases != null && i < snapshot.Gases.Length; i++)
            {
                if (snapshot.Gases[i].Id == gas.Value)
                    return ShareAt(snapshot, i);
            }

            return 0f;
        }

        private static float ShareAt(in GasAnalyzerInterfaceSnapshot snapshot, int index) =>
            snapshot.Reading.Fractions != null && index < snapshot.Reading.Fractions.Length ? snapshot.Reading.Fractions[index] : 0f;

        private static string FormatPressure(float kpa) =>
            kpa >= 1000f ? kpa.ToString("F0") : kpa >= 10f ? kpa.ToString("F1") : kpa.ToString("F2");

        private static void Chip(GasAnalyzerInterfaceViewModel model, string badge, string headline, string subline, StatusTone tone)
        {
            model.StatusBadgeText = badge;
            model.StatusHeadline = headline;
            model.StatusSubline = subline;
            model.StatusTone = tone;
        }
    }
}
