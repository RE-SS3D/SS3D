using SS3D.Core;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The matter tick's stages, in the model's order (2026-12_matter-model.md, The matter tick): atmos shares, reacts and
    /// conducts; floor liquid spreads and dries; the exchange grants the ledger (phase 5); reactions run (phase 6). Each
    /// stage's system takes its channel here, never from <see cref="SimulationClock"/> by name: the clock fires these before
    /// every other channel, in this order, whichever system starts first, and throws if a stage is asked for under another.
    /// <c>MatterTickOrderTests</c> holds it.
    /// </summary>
    public static class MatterTick
    {
        /// <summary>Seconds between matter ticks: every stage fires at this rate.</summary>
        public const float Seconds = 0.2f;

        public const string AtmosName = "atmos";
        public const string LiquidsName = "liquids";

        private const int AtmosOrder = -40;
        private const int LiquidsOrder = -30;

        public static SimulationChannel Atmos => SimulationClock.GetOrCreate(AtmosName, Seconds, pausedByWorldSuspension: true, AtmosOrder);

        public static SimulationChannel Liquids => SimulationClock.GetOrCreate(LiquidsName, Seconds, pausedByWorldSuspension: true, LiquidsOrder);
    }
}
