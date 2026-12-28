using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;

namespace SS3D.Systems.Director.Events
{
    /// <summary>One room people work in loses power until its APC is reset (event-director.md §5).</summary>
    public sealed class BreakerTripEvent : StationEvent
    {
        // Those whose card opens an APC's panel.
        private static readonly string[] Fixers = { Engineer, Captain };

        public override string Id => "breaker-trip";

        public override string DisplayName => "Breaker trip";

        public override IReadOnlyList<string> Jobs { get; } = new[] { Engineer };

        public override StationSystem Occupies => StationSystem.Power;

        public override string WhyNot(in StationReading reading) => reading.AnyStaffed(Fixers) ? null : "nobody alive can reset an APC";

        public override bool TryPlan(in StationReading reading, Random random, out EventPlan plan, out string whyNot)
        {
            List<AreaRecord> rooms = new();
            if (SubSystems.TryGet(out AreaSubSystem areas))
            {
                foreach (AreaRecord room in areas.GetAllAreas())
                {
                    if (room.Apc != null && !room.NeedsNoPower && StationRooms.IsWorkplace(room) && areas.IsAreaEquipmentPowered(room.Id)
                        && !StationRooms.IsCritical(room.Apc.OriginTile))
                    {
                        rooms.Add(room);
                    }
                }
            }

            if (rooms.Count == 0)
            {
                return Refuse("no powered room to darken", out plan, out whyNot);
            }

            AreaRecord picked = rooms[random.Next(rooms.Count)];
            plan = new EventPlan(picked.Apc.OriginTile, picked.DisplayName, "trips the main breaker of its APC");
            whyNot = null;
            return true;
        }
    }
}
