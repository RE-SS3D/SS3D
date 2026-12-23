using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// An SMES: its charge, which way power moved on the last tick, its input and output switches and rates as its own
    /// panel holds them, and its maintenance panel. The lamps on the model follow these.
    /// </summary>
    public sealed class SmesInspectorKind : IInspectorKind
    {
        public const string ChargeKey = "smes.charge";
        public const string InputKey = "smes.input";
        public const string InputRateKey = "smes.inputrate";
        public const string OutputKey = "smes.output";
        public const string OutputRateKey = "smes.outputrate";
        public const string PanelKey = "smes.panel";

        public int Order => 360;

        public bool Matches(InspectSubject subject) => subject.Root != null && subject.Root.GetComponent<SmesBattery>() != null;

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            SmesBattery battery = subject.Root.GetComponent<SmesBattery>();
            builder.Header(GenericInspectorKind.DisplayName(subject.Root), GenericInspectorKind.PrefabId(subject.Root), "bolt", "power");
            if (battery.MaxCapacityKwh <= 0f)
                builder.SetStatus("No cells", "danger", "warn");
            else if (battery.StoredEnergyKwh <= 0f)
                builder.SetStatus("Empty", "warn", "warn");

            ChargeSection(builder, battery);
            if (subject.Root.TryGetComponent(out ISmesControls controls))
                ControlSection(builder, controls);

            if (subject.Root.TryGetComponent(out MaintenancePanel panel))
                builder.Section("Maintenance", "wrench", "power").Toggle(PanelKey, "Panel open", panel.IsOpen, panel.ServerSetOpen);

            GenericInspectorKind.ObjectSection(subject, builder);
        }

        private static void ChargeSection(InspectBuilder builder, SmesBattery battery)
        {
            InspectSectionBuilder section = builder.Section("Charge", "bolt", "power");
            if (battery.MaxCapacityKwh <= 0f)
            {
                section.Text("Stored", "No cells");
                return;
            }

            float fraction = battery.StoredEnergyKwh / battery.MaxCapacityKwh;
            section.Meter("Stored", fraction, $"{battery.StoredEnergyKwh:0.#} of {battery.MaxCapacityKwh:0.#} kWh", fraction <= 0.2f ? "warn" : "ok");
            section.Number(ChargeKey, "Charge", Mathf.Round(fraction * 100f), 0f, 100f, "%",
                percent => battery.StoredEnergyKwh = battery.MaxCapacityKwh * percent / 100f);
            section.Text("Last tick", FlowWords(battery));
        }

        private static string FlowWords(SmesBattery battery)
        {
            if (battery.IsCharging)
                return battery.IsDischarging ? "Charging and discharging" : "Charging";

            return battery.IsDischarging ? "Discharging" : "Idle";
        }

        private static void ControlSection(InspectBuilder builder, ISmesControls controls)
        {
            InspectSectionBuilder section = builder.Section("Input and output", "bolt", "power");
            section.Toggle(InputKey, "Input on", controls.InputEnabled, controls.ServerSetInputEnabled);
            section.Number(InputRateKey, "Input rate", controls.InputMaxKw, 0f, controls.RateLimitKw, "kW", controls.ServerSetInputMaxKw);
            section.Toggle(OutputKey, "Output on", controls.OutputEnabled, controls.ServerSetOutputEnabled);
            section.Number(OutputRateKey, "Output rate", controls.OutputMaxKw, 0f, controls.RateLimitKw, "kW", controls.ServerSetOutputMaxKw);
        }
    }
}
