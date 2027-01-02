using System;
using SS3D.Systems.Furniture;

namespace SS3D.Systems.Director.Events
{
    /// <summary>The station AI gets a silly law, and keeps it until someone resets its laws at its core (/tg/'s <c>ion_storm.dm</c>).</summary>
    public sealed class IonStormEvent : StationAiEvent
    {
        public override string Id => "ion-storm";

        public override string DisplayName => "Ion storm";

        public override int MaxPerRound => 2;

        protected override StationNews Announcement => IonStorm;

        protected override string What => "gives the station AI an odd law";

        protected override string Hit(IAiCoreResident ai, Random random) => ai.GiveOddLaw(random);
    }
}
