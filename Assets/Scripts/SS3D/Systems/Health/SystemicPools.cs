using System;

namespace SS3D.Systems.Health
{
    /// <summary>Sent to clients in <see cref="HealthSnapshot"/>: a new field changes the network protocol, so server-only state goes elsewhere.</summary>
    [Serializable]
    public struct SystemicPools
    {
        public float BloodVolumeRatio;
        public float OxyDebt;
        public float ToxinConcentration;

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
