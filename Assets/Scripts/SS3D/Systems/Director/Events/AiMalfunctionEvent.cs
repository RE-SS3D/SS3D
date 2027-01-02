using System;
using System.Collections.Generic;
using SS3D.Systems.Furniture;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Director.Events
{
    /// <summary>
    /// The station AI wants one of the crew dead, and hides it, until someone resets its laws at its core. To the crew it is an
    /// ion storm like any other: the AI gets a silly law as well, which it may admit to.
    /// </summary>
    public sealed class AiMalfunctionEvent : StationAiEvent
    {
        public override string Id => "ai-malfunction";

        public override string DisplayName => "AI malfunction";

        public override StationEventSize Size => StationEventSize.Large;

        public override IReadOnlyList<string> Jobs { get; } = new[] { Security, Captain, Doctor };

        /// <summary>About one round in ten, at most: an AI that might turn in any round is one nobody talks to.</summary>
        public override float RoundChance => 0.1f;

        protected override StationNews Announcement => IonStorm;

        protected override string What => "turns the station AI against one of the crew";

        // The silly law first, so that it stands where a storm alone would have put it: the AI may read it out.
        protected override string Hit(IAiCoreResident ai, Random random)
        {
            string problem = ai.GiveOddLaw(random) ?? ai.Malfunction();
            if (problem != null)
            {
                ai.ResetLaws();
            }

            return problem;
        }
    }
}
