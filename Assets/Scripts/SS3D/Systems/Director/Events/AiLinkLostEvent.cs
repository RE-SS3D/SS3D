using System;
using SS3D.Systems.Furniture;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// The station AI loses its connection for a few minutes, and lets go of every door it bolted. The AI's own system tells the
    /// station, in the words it uses when the real service fails.
    /// </summary>
    public sealed class AiLinkLostEvent : StationAiEvent
    {
        private const int ShortestSeconds = 120;
        private const int LongestSeconds = 240;

        public override string Id => "ai-link-lost";

        public override string DisplayName => "AI connection lost";

        public override float Weight => 5f;

        protected override bool NeedsStandardLaws => false;

        protected override string What => "cuts the station AI off for a few minutes";

        protected override string Hit(IAiCoreResident ai, Random random) => ai.CutOff(random.Next(ShortestSeconds, LongestSeconds + 1));

        protected override bool IsOver(IAiCoreResident ai) => ai.IsAnswering;
    }
}
