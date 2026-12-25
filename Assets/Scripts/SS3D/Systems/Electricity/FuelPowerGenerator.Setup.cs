using System;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A fuel generator's map setup (owner hand test, 2026-12-13: whether a PACMAN is on): it can start a round running,
    /// at a power level and with its fuel. A map that says nothing about fuel gets /tg/'s 15 sheets.
    /// Turning it on through the Settings panel needs it bolted down, as the switch on the machine does
    /// (<see cref="MayTurnOn"/>); a map load doesn't ask, because the floor bolts may restore after it.
    /// </summary>
    public partial class FuelPowerGenerator : IEditableSetup
    {
        public string SetupKey => "generator";

        public string SetupTitle => "Generator";

        public object DescribeSetup() => Current();

        public bool ShowsSetupField(string field) => true;

        public void ApplyEditedSetup(object setup)
        {
            if (setup is not GeneratorSetup generator)
                return;

            ApplyFuel(generator);
            if (!generator.on || MayTurnOn)
                SetOn(generator.on);
        }

        public string CaptureSetup()
        {
            GeneratorSetup current = Current();
            GeneratorSetup defaults = new();
            return current.on == defaults.on && current.powerLevel == defaults.powerLevel && current.sheets == defaults.sheets
                ? null
                : JsonUtility.ToJson(current);
        }

        public void RestoreSetup(string json)
        {
            GeneratorSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            ApplyFuel(setup);
            SetOn(setup.on);
        }

        private GeneratorSetup Current() => new() { on = _enabled.Value, powerLevel = PowerLevel, sheets = Sheets };

        private void ApplyFuel(GeneratorSetup setup)
        {
            ServerSetLevel(setup.powerLevel);
            ServerSetSheets(setup.sheets);
        }

        // Through the machine's own switch, so its sound, lights and output follow as when someone flips it.
        private void SetOn(bool on)
        {
            if (TryGetComponent(out GenericToggleInteractionTarget toggle) && toggle.GetState() != on)
                toggle.Toggle();
        }

        [Serializable]
        private sealed class GeneratorSetup
        {
            [SetupField("On")]
            public bool on;

            [SetupField("Power level", Min = GeneratorRules.MinLevel, Max = GeneratorRules.MaxSafeLevel, Step = 1)]
            public int powerLevel = GeneratorRules.MinLevel;

            [SetupField("Fuel", Min = 0, Max = GeneratorRules.MaxSheets, Step = 5, Unit = "sheets")]
            public int sheets = GeneratorRules.MappedSheets;
        }
    }
}
