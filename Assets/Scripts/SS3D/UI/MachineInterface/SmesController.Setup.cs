using System;
using SS3D.Data.Persistence;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The SMES's map setup (owner hand test, 2026-12-13: the Settings panel had no SMES properties): its input and output
    /// switches and rates, as its own panel sets them, and how full it starts, as /tg/ maps set an SMES's charge. Saved
    /// with the map; a full SMES with the panel's defaults saves nothing.
    /// </summary>
    public sealed partial class SmesController : IEditableSetup
    {
        private const int FullPercent = 100;

        // A restore comes right after spawn, before the parts container has its cells (they arrive a frame later, or with
        // its own restore): their charge is set when they arrive. -1: nothing waiting.
        private int _chargePercentOnCells = -1;

        public string SetupKey => "smes";

        public string SetupTitle => "SMES";

        public object DescribeSetup() => Current();

        public bool ShowsSetupField(string field) => true;

        public void ApplyEditedSetup(object setup)
        {
            if (setup is SmesSetup smes)
                Apply(smes);
        }

        public string CaptureSetup()
        {
            SmesSetup current = Current();
            SmesSetup defaults = new();
            return current.inputOn == defaults.inputOn && Mathf.Approximately(current.inputKw, defaults.inputKw)
                && current.outputOn == defaults.outputOn && Mathf.Approximately(current.outputKw, defaults.outputKw)
                && current.chargePercent == defaults.chargePercent
                    ? null
                    : JsonUtility.ToJson(current);
        }

        public void RestoreSetup(string json)
        {
            SmesSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            Apply(setup);
        }

        private SmesSetup Current()
        {
            SmesBattery battery = Battery;
            return new SmesSetup
            {
                inputOn = _inputEnabled.Value,
                inputKw = _inputMaxKw.Value,
                outputOn = _outputEnabled.Value,
                outputKw = _outputMaxKw.Value,
                chargePercent = battery != null && battery.MaxCapacityKwh > 0f
                    ? Mathf.RoundToInt(FullPercent * battery.StoredEnergyKwh / battery.MaxCapacityKwh)
                    : FullPercent,
            };
        }

        // As the panel's own switches and steppers do (ApplyControl, ApplyNumericControl), with no access check: the editor
        // already checked who is editing.
        private void Apply(SmesSetup setup)
        {
            _inputEnabled.Value = setup.inputOn;
            _inputMaxKw.Value = Mathf.Clamp(setup.inputKw, MinRateKw, MaxRateKw);
            _outputEnabled.Value = setup.outputOn;
            _outputMaxKw.Value = Mathf.Clamp(setup.outputKw, MinRateKw, MaxRateKw);

            SmesBattery battery = Battery;
            if (battery == null)
                return;

            int chargePercent = Mathf.Clamp(setup.chargePercent, 0, FullPercent);
            if (battery.HasAllCells)
            {
                battery.StoredEnergyKwh = battery.MaxCapacityKwh * chargePercent / FullPercent;
                _chargePercentOnCells = -1;
            }
            else
            {
                _chargePercentOnCells = chargePercent;
            }

            ApplyOutputEnabled(_outputEnabled.Value);
            ApplyRates();
        }

        // A restore can come before OnStartServer has cached it.
        private SmesBattery Battery => _battery != null ? _battery : _battery = GetComponent<SmesBattery>();

        [Serializable]
        private sealed class SmesSetup
        {
            [SetupField("Input on")]
            public bool inputOn = true;

            [SetupField("Input rate", Min = MinRateKw, Max = MaxRateKw, Step = 5, Unit = "kW")]
            public float inputKw = DefaultRateKw;

            [SetupField("Output on")]
            public bool outputOn = true;

            [SetupField("Output rate", Min = MinRateKw, Max = MaxRateKw, Step = 5, Unit = "kW")]
            public float outputKw = DefaultRateKw;

            [SetupField("Charge", Min = 0, Max = FullPercent, Step = 5, Unit = "%")]
            public int chargePercent = FullPercent;
        }
    }
}
