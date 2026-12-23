using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    // The switches' and rates' OnChange applies them to the battery and refreshes viewers.
    public sealed partial class SmesController : ISmesControls
    {
        public bool InputEnabled => _inputEnabled.Value;

        public bool OutputEnabled => _outputEnabled.Value;

        public float InputMaxKw => _inputMaxKw.Value;

        public float OutputMaxKw => _outputMaxKw.Value;

        public float RateLimitKw => MaxRateKw;

        public void ServerSetInputEnabled(bool on)
        {
            if (this.RefuseOnClient()) return;
            _inputEnabled.Value = on;
        }

        public void ServerSetOutputEnabled(bool on)
        {
            if (this.RefuseOnClient()) return;
            _outputEnabled.Value = on;
        }

        public void ServerSetInputMaxKw(float kw)
        {
            if (this.RefuseOnClient()) return;
            _inputMaxKw.Value = Mathf.Clamp(kw, MinRateKw, MaxRateKw);
        }

        public void ServerSetOutputMaxKw(float kw)
        {
            if (this.RefuseOnClient()) return;
            _outputMaxKw.Value = Mathf.Clamp(kw, MinRateKw, MaxRateKw);
        }
    }
}
