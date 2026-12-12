using SS3D.Systems.Atmospherics.Canisters;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A canister fastened to a connector port is part of the line, as /tg/'s <c>connect()</c> makes
    /// it part of the pipeline: the two hold one mixture, shared by volume at one temperature.
    /// </summary>
    public static class AtmosCanisterPooling
    {
        public static void Pool(GasPipeNetworkRecord network, CanisterContents canister, float[] specificHeats)
        {
            int gasCount = System.Math.Min(network.Moles.Length, canister.Moles.Length);
            float totalVolume = network.Volume + canister.Volume;
            if (totalVolume <= 0f)
                return;

            float networkCapacity = AtmosPipeThermo.GetHeatCapacity(network.Moles, specificHeats, gasCount);
            float canisterCapacity = AtmosPipeThermo.GetHeatCapacity(canister.Moles, specificHeats, gasCount);
            float temperature = AtmosPipeThermo.BlendTemperature(
                network.Temperature,
                networkCapacity,
                canister.Temperature,
                canisterCapacity);

            float networkShare = network.Volume / totalVolume;
            for (int gasId = 0; gasId < gasCount; gasId++)
            {
                float total = network.Moles[gasId] + canister.Moles[gasId];
                network.Moles[gasId] = total * networkShare;
                canister.Moles[gasId] = total - network.Moles[gasId];
            }

            network.Temperature = temperature;
            canister.Temperature = temperature;
        }
    }
}
