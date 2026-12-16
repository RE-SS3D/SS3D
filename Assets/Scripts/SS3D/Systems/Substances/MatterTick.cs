using SS3D.Core;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The matter tick's stages, in the model's order (2026-12_matter-model.md, The matter tick): atmos shares, reacts and
    /// conducts; floor liquid spreads and dries; the exchange grants the ledger; what burns on the floor and in pipes,
    /// canisters and tanks reacts. Each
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
        public const string ExchangeName = "exchange";
        public const string ReactionsName = "reactions";

        private const int AtmosOrder = -40;
        private const int LiquidsOrder = -30;
        private const int ExchangeOrder = -20;
        private const int ReactionsOrder = -10;

        public static SimulationChannel Atmos => SimulationClock.GetOrCreate(AtmosName, Seconds, pausedByWorldSuspension: true, AtmosOrder);

        public static SimulationChannel Liquids => SimulationClock.GetOrCreate(LiquidsName, Seconds, pausedByWorldSuspension: true, LiquidsOrder);

        /// <summary>The exchange stage (Decision 64): the ledger grants what the reservoirs posted, after atmos and floor liquid.</summary>
        public static SimulationChannel Exchange => SimulationClock.GetOrCreate(ExchangeName, Seconds, pausedByWorldSuspension: true, ExchangeOrder);

        /// <summary>The reactions stage (Decision 88): rate recipes everywhere but the gas cells, which react inside atmos's tick.</summary>
        public static SimulationChannel Reactions => SimulationClock.GetOrCreate(ReactionsName, Seconds, pausedByWorldSuspension: true, ReactionsOrder);

        /// <summary>
        /// The debug pause: holds atmos and the stages that follow from it, the exchange and the reactions, so no ticks build up
        /// while it's set. Floor liquid has its own.
        /// </summary>
        public static bool AirPaused
        {
            get => Atmos.Paused;
            set => Atmos.Paused = Exchange.Paused = Reactions.Paused = value;
        }

        /// <summary>One tick of the stages <see cref="AirPaused"/> holds, paused or not, in their order.</summary>
        public static void StepAir()
        {
            Atmos.Step();
            Exchange.Step();
            Reactions.Step();
        }
    }
}
