using System;
using Coimbra.Services.Events;

namespace SS3D.Systems.Rounds.Events
{
    /// <summary>Server: the round's outcome is made and about to go out; whoever has something to say in its summary adds it now.</summary>
    [Serializable]
    public partial struct RoundOutcomeBuilt : IEvent
    {
        public readonly RoundOutcome Outcome;

        public RoundOutcomeBuilt(RoundOutcome outcome)
        {
            Outcome = outcome;
        }
    }
}
