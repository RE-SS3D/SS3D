using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A canister fastened to a connector port is part of the line, as /tg/'s <c>connect()</c> makes it part of the pipeline:
    /// each tick the two level out by volume at one temperature, through the exchange ledger.
    /// </summary>
    public static class AtmosCanisterPooling
    {
        // Less than this of a gas (mol) is level already.
        private const float LevelMoles = 1e-4f;

        public static void Pool(AtmosPipeSimulation pipes, GasPipeNetworkRecord network, CanisterContents canister)
        {
            float totalVolume = network.Volume + canister.Volume;
            if (totalVolume <= 0f || pipes.Ledger == null || !canister.TryJoin(pipes.Cells, out MatterSite can))
                return;

            MatterLedger ledger = pipes.Ledger;
            MatterSite line = PipeReservoirs.Network(network.Id);
            float canisterShare = canister.Volume / totalVolume;
            int gasCount = System.Math.Min(network.Moles.Length, canister.Moles.Length);
            for (int gas = 0; gas < gasCount; gas++)
            {
                ushort reagent = pipes.Cells.ReagentOf(gas);
                float intoCanister = (network.Moles[gas] + canister.Moles[gas]) * canisterShare - canister.Moles[gas];
                if (intoCanister > LevelMoles)
                    ledger.TransferNow(line, can, reagent, intoCanister);
                else if (intoCanister < -LevelMoles)
                    ledger.TransferNow(can, line, reagent, -intoCanister);
            }

            if (!ledger.TryGetHeat(line, out float lineKelvin, out float lineCapacity)
                || !ledger.TryGetHeat(can, out float canKelvin, out float canCapacity))
            {
                return;
            }

            float joules = ContainerHeat.SettleJoules(lineKelvin, lineCapacity, canKelvin, canCapacity);
            if (joules > 0f)
                ledger.HeatNow(line, can, joules);
            else if (joules < 0f)
                ledger.HeatNow(can, line, -joules);
        }
    }
}
