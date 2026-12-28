using System;
using System.Collections.Generic;

namespace SS3D.Systems.Director.Events
{
    /// <summary>A speck of debris opens a wall or window with a room behind it (event-director.md §5).</summary>
    public sealed class SpaceDustEvent : StationEvent
    {
        public override string Id => "space-dust";

        public override string DisplayName => "Space dust";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer, Doctor };

        public override StationSystem Occupies => StationSystem.Hull;

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            if (StationHull.Read() is not { } hull || !hull.TryFind(random, out HullSpot spot))
            {
                return Refuse("no wall or window with space outside and a room behind it", out plan, out whyNot);
            }

            plan = new EventPlan(spot.Hull, StationRooms.NameAt(spot.Behind), $"breaks a {(spot.IsWindow ? "window" : "wall")} from outside");
            whyNot = null;
            return true;
        }
    }
}
