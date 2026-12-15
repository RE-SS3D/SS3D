using System;

namespace SS3D.Systems.Health
{
    [Serializable]
    public struct SystemicPools
    {
        public float BloodVolumeRatio;
        public float OxyDebt;
        public float ToxinConcentration;

        /// <summary>The blood held something last tick that stops toxin recovery (<see cref="Substances.ReagentBodyEffect.StopsToxinRecovery"/>).</summary>
        public bool ToxinRecoveryStopped;

        public static SystemicPools Default => new()
        {
            BloodVolumeRatio = 1f,
            OxyDebt = 0f,
            ToxinConcentration = 0f,
        };
    }

    /// <summary>One of the <see cref="SystemicPools"/>, for setting it outright (<see cref="HealthSimulation.WithPool"/>).</summary>
    public enum SystemicPool : byte
    {
        Blood = 0,
        OxyDebt = 1,
        Toxin = 2,
    }
}
