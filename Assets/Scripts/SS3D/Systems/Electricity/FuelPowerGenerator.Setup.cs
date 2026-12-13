using System;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A fuel generator's map setup (owner hand test, 2026-12-13: whether a PACMAN is on): it can start a round running.
    /// Turning it on through the Settings panel needs it bolted down, as the switch on the machine does
    /// (<see cref="MayTurnOn"/>); a map load doesn't ask, because the floor bolts may restore after it.
    /// </summary>
    public partial class FuelPowerGenerator : IEditableSetup
    {
        public string SetupKey => "generator";

        public string SetupTitle => "Generator";

        public object DescribeSetup() => new GeneratorSetup { on = _enabled.Value };

        public bool ShowsSetupField(string field) => true;

        public void ApplyEditedSetup(object setup)
        {
            if (setup is GeneratorSetup generator && (!generator.on || MayTurnOn))
                SetOn(generator.on);
        }

        public string CaptureSetup() => _enabled.Value ? JsonUtility.ToJson(new GeneratorSetup { on = true }) : null;

        public void RestoreSetup(string json)
        {
            GeneratorSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            SetOn(setup.on);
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
        }
    }
}
