using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.StructuralDamage;

namespace SS3D.Systems.Director.Events
{
    /// <summary>A speck of debris opens a wall or window with a room behind it (event-director.md §5).</summary>
    public sealed class SpaceDustEvent : StationEvent
    {
        /// <summary>Structural force: breaks whatever it hits.</summary>
        private const float Force = 1000f;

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

        // A window loses its glass and a wall comes down to its girder; both let the air out, and both can be built up again.
        public override string Start(EventPlan plan) =>
            StationHull.IsSealed(plan.Tile) && SubSystems.TryGet(out StructuralDamageSubSystem structures)
            && structures.TryApplyStructuralDamage(plan.Tile, Force, StructuralDamageSource.Other)
                ? null : "there is a hole already";

        public override bool IsOver(EventPlan plan) => StationHull.IsSealed(plan.Tile);
    }
}
